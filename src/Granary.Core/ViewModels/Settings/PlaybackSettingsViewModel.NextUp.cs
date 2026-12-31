using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Settings;
using Granary.Core.Playback;
using Granary.Core.Settings;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Settings;

// Show Next Up, two settings as one choice, as the web's nextUpPicker.ts: Off, or how long before an episode's end the next
// one is offered. Off keeps the stored time; a time turns Next Up on again.
public sealed partial class PlaybackSettingsViewModel
{
    private const string NextUpOff = "off";

    private static readonly int[] NextUpSeconds = [0, 10, 30, 60, 120];

    // The server knows playback.next_up_enabled (settings contract 33). Without it Off is not offered, nor the key written.
    private bool _offersNextUpOff;

    // Counts the viewer's choices: what is read after a failed one does not put a later one back.
    private int _nextUpPicks;

    /// <summary>"Off" where the server knows it, "At end", "10 seconds before end" and so on to two minutes.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SettingChoice> NextUpChoices { get; private set; } = [];

    [ObservableProperty]
    public partial SettingChoice? SelectedNextUp { get; set; }

    // Another client can store a time that is none of the choices: it joins them, so it reads as itself.
    private void ApplyNextUp(EffectiveSetting? enabled, EffectiveSetting? seconds)
    {
        _offersNextUpOff = enabled is not null;
        // As playback reads it, so the choice shown is the time that applies.
        int stored = MarkerSettings.PromptSeconds(SettingValues.Number(seconds));
        SettingChoice[] off = _offersNextUpOff ? [new(NextUpOff, AppText.Get("settings.off"))] : [];
        NextUpChoices = [.. off, .. NextUpSeconds.Append(stored).Distinct().Order().Select(s => new SettingChoice(SettingValues.Invariant(s), NextUpText(s)))];
        string selected = SettingValues.Bool(enabled) == false ? NextUpOff : SettingValues.Invariant(stored);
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
        _ = SaveNextUpAsync(value, ++_nextUpPicks, _offersNextUpOff);
    }

    private async Task SaveNextUpAsync(SettingChoice choice, int pick, bool offersOff)
    {
        var owner = _settings.Owner;
        bool failed = false;
        await Save(SettingKeys.NextUpEnabled, choice, () => SelectedNextUp, v => SelectedNextUp = v, AppText.Get("web.settings.playback.saveFailed"), async () =>
        {
            try
            {
                if (choice.Value == NextUpOff)
                {
                    await SaveValueAsync(SettingKeys.NextUpEnabled, SettingValues.Json(false));
                    return;
                }
                await SaveValueAsync(SettingKeys.NextUpPromptSeconds, SettingValues.Json(int.Parse(choice.Value, CultureInfo.InvariantCulture)));
                // Another profile can act by now: the second half is not its choice.
                if (offersOff && _settings.Owner == owner)
                {
                    await SaveValueAsync(SettingKeys.NextUpEnabled, SettingValues.Json(true));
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

    // Of the two settings one may be saved: the choice shows what the server has now, not what it had before.
    private async Task ReadNextUpAgainAsync((string? Server, string? Account, string? Profile) owner, int pick)
    {
        if (pick != _nextUpPicks || owner != _settings.Owner)
        {
            return;
        }
        IReadOnlyDictionary<string, EffectiveSetting> values;
        try
        {
            values = await _settings.ReadAsync([SettingKeys.NextUpEnabled, SettingKeys.NextUpPromptSeconds], CancellationToken.None);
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
            ApplyNextUp(values.GetValueOrDefault(SettingKeys.NextUpEnabled), values.GetValueOrDefault(SettingKeys.NextUpPromptSeconds));
            _confirmed[SettingKeys.NextUpEnabled] = SelectedNextUp;
        }
        finally
        {
            _applying = false;
        }
    }
}
