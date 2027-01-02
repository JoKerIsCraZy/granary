using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Settings;
using Granary.Core.Playback;
using Granary.Core.Settings;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Settings;

// Show Next Up, three settings as one choice, after the web's nextUpPicker.ts: Off, as the credits start (Granary's own, for the
// contract's playback.auto_play_next_preview), or how long before an episode's end the next one is offered. Off and the credits
// keep the stored time; everything but Off turns Next Up on again.
public sealed partial class PlaybackSettingsViewModel
{
    private const string NextUpOff = "off";
    private const string NextUpAtCredits = "credits";

    private static readonly string[] NextUpKeys = [SettingKeys.NextUpEnabled, SettingKeys.NextUpAtCredits, SettingKeys.NextUpPromptSeconds];

    private static readonly int[] NextUpSeconds = [0, 10, 30, 60, 120];

    // The server knows playback.next_up_enabled (settings contract 33). Without it Off is not offered, nor the key written.
    private bool _offersNextUpOff;

    // The same for playback.auto_play_next_preview and the credits' start.
    private bool _offersNextUpAtCredits;

    // Counts the viewer's choices: what is read after a failed one does not put a later one back.
    private int _nextUpPicks;

    /// <summary>"Off" and "When credits start" where the server knows them, "At end", "10 seconds before end" and so on to two minutes.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SettingChoice> NextUpChoices { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OffersCreditsCountdown))]
    public partial SettingChoice? SelectedNextUp { get; set; }

    /// <summary>The countdown at the credits is only for a next episode offered there.</summary>
    public bool OffersCreditsCountdown => SelectedNextUp?.Value == NextUpAtCredits;

    /// <summary>The countdown runs from the credits' start (<see cref="IPlaybackDevicePreferences.CountsDownAtCredits"/>).</summary>
    [ObservableProperty]
    public partial bool CountsDownAtCredits { get; set; }

    partial void OnCountsDownAtCreditsChanged(bool value)
    {
        if (value != _devicePreferences.CountsDownAtCredits)
        {
            // Never fails, as this PC's other choices; it counts from the next title.
            _ = _devicePreferences.SetCountsDownAtCreditsAsync(value);
        }
    }

    /// <summary>"5 seconds" to "30 seconds", for the countdown to the next episode.</summary>
    public IReadOnlyList<SettingChoice> CountdownLengthChoices { get; } =
        [.. NextUpFlow.CountdownChoices.Select(s => new SettingChoice(SettingValues.Invariant(s), SecondsText(s)))];

    /// <summary>How long the countdown runs (<see cref="IPlaybackDevicePreferences.NextUpCountdownSeconds"/>).</summary>
    [ObservableProperty]
    public partial SettingChoice? SelectedCountdownLength { get; set; }

    partial void OnSelectedCountdownLengthChanged(SettingChoice? value)
    {
        if (int.TryParse(value?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
            && seconds != _devicePreferences.NextUpCountdownSeconds)
        {
            // Never fails, as this PC's other choices; it counts from the next title.
            _ = _devicePreferences.SetNextUpCountdownSecondsAsync(seconds);
        }
    }

    // Another client can store a time that is none of the choices: it joins them, so it reads as itself.
    private void ApplyNextUp(IReadOnlyDictionary<string, EffectiveSetting> values)
    {
        var enabled = values.GetValueOrDefault(SettingKeys.NextUpEnabled);
        var atCredits = values.GetValueOrDefault(SettingKeys.NextUpAtCredits);
        _offersNextUpOff = enabled is not null;
        _offersNextUpAtCredits = atCredits is not null;
        // As playback reads it, so the choice shown is the time that applies.
        int stored = MarkerSettings.PromptSeconds(SettingValues.Number(values.GetValueOrDefault(SettingKeys.NextUpPromptSeconds)));
        SettingChoice[] off = _offersNextUpOff ? [new(NextUpOff, AppText.Get("settings.off"))] : [];
        SettingChoice[] credits = _offersNextUpAtCredits ? [new(NextUpAtCredits, AppText.Get("granary.settings.playback.nextUpAtCredits"))] : [];
        NextUpChoices =
        [
            .. off, .. credits,
            .. NextUpSeconds.Append(stored).Distinct().Order().Select(s => new SettingChoice(SettingValues.Invariant(s), NextUpText(s))),
        ];
        string selected = SettingValues.Bool(enabled) == false ? NextUpOff
            : SettingValues.Bool(atCredits) == true ? NextUpAtCredits
            : SettingValues.Invariant(stored);
        SelectedNextUp = NextUpChoices.First(c => c.Value == selected);
    }

    private static string NextUpText(int seconds) => seconds <= 0 ? AppText.Get("settings.nextUp.atEnd")
        : seconds % 60 == 0 ? AppText.Get("settings.nextUp.minutesBeforeEnd", ("count", seconds / 60))
        : AppText.Get("settings.nextUp.secondsBeforeEnd", ("count", seconds));

    partial void OnSelectedNextUpChanged(SettingChoice? value)
    {
        if (value is null || _applying)
        {
            return;
        }
        _ = SaveNextUpAsync(value, ++_nextUpPicks);
    }

    // What a choice stores, in the order it is saved: turning Next Up on comes last, once what it shows is saved.
    private List<(string Key, JsonElement Value)> NextUpWrites(SettingChoice choice)
    {
        if (choice.Value == NextUpOff)
        {
            return [(SettingKeys.NextUpEnabled, SettingValues.Json(false))];
        }
        bool atCredits = choice.Value == NextUpAtCredits;
        List<(string Key, JsonElement Value)> writes = [];
        if (!atCredits)
        {
            writes.Add((SettingKeys.NextUpPromptSeconds, SettingValues.Json(int.Parse(choice.Value, CultureInfo.InvariantCulture))));
        }
        if (_offersNextUpAtCredits)
        {
            writes.Add((SettingKeys.NextUpAtCredits, SettingValues.Json(atCredits)));
        }
        if (_offersNextUpOff)
        {
            writes.Add((SettingKeys.NextUpEnabled, SettingValues.Json(true)));
        }
        return writes;
    }

    private async Task SaveNextUpAsync(SettingChoice choice, int pick)
    {
        var writes = NextUpWrites(choice);
        var owner = _settings.Owner;
        bool failed = false;
        await Save(SettingKeys.NextUpEnabled, choice, () => SelectedNextUp, v => SelectedNextUp = v, AppText.Get("web.settings.playback.saveFailed"), async () =>
        {
            try
            {
                foreach (var (key, value) in writes)
                {
                    // Another profile can act by now: what is left is not its choice.
                    if (_settings.Owner != owner)
                    {
                        return;
                    }
                    await SaveValueAsync(key, value);
                }
            }
            catch
            {
                failed = true;
                throw;
            }
        });
        if (failed)
        {
            await ReadNextUpAgainAsync(owner, pick);
        }
    }

    // Of the settings some may be saved: the choice shows what the server has now, not what it had before.
    private async Task ReadNextUpAgainAsync((string? Server, string? Account, string? Profile) owner, int pick)
    {
        if (pick != _nextUpPicks || owner != _settings.Owner)
        {
            return;
        }
        IReadOnlyDictionary<string, EffectiveSetting> values;
        try
        {
            values = await _settings.ReadAsync(NextUpKeys, CancellationToken.None);
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex) || ex is ProfileChangedException or InvalidOperationException)
        {
            // Signed out, or out of reach: the choice before this one stays shown.
            _logger.LogInformation("Show Next Up could not be read again after a failed save: {Failure}", ApiFailureText.Describe(ex));
            return;
        }
        if (pick != _nextUpPicks || owner != _settings.Owner)
        {
            return;
        }
        _applying = true;
        try
        {
            foreach (var (key, value) in values)
            {
                _sources[key] = value.Source;
            }
            ApplyNextUp(values);
            _confirmed[SettingKeys.NextUpEnabled] = SelectedNextUp;
        }
        finally
        {
            _applying = false;
        }
    }
}
