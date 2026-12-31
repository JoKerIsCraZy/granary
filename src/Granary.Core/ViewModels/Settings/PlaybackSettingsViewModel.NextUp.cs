using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Settings;
using Granary.Core.Settings;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Settings;

// Show Next Up, two settings as one choice, as the web's nextUpPicker.ts: Off, or how long before an episode's end the next
// one is offered. Off keeps the stored time; a time turns Next Up on again.
public sealed partial class PlaybackSettingsViewModel
{
    private const string NextUpOff = "off";
    private const int DefaultNextUpSeconds = 30;

    private static readonly int[] NextUpSeconds = [0, 10, 30, 60, 120];

    // The server knows playback.next_up_enabled (settings contract 33). Without it Off is not offered, nor the key written.
    private bool _offersNextUpOff;

    /// <summary>"Off" where the server knows it, "At end", "10 seconds before end" and so on to two minutes.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SettingChoice> NextUpChoices { get; private set; } = [];

    [ObservableProperty]
    public partial SettingChoice? SelectedNextUp { get; set; }

    // Another client can store a time that is none of the choices: it joins them, so it reads as itself.
    private void ApplyNextUp(EffectiveSetting? enabled, EffectiveSetting? seconds)
    {
        _offersNextUpOff = enabled is not null;
        int stored = SettingValues.Number(seconds) is { } value ? (int)value : DefaultNextUpSeconds;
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
        bool offersOff = _offersNextUpOff;
        Save(SettingKeys.NextUpEnabled, value, () => SelectedNextUp, v => SelectedNextUp = v, AppText.Get("web.settings.playback.saveFailed"), async () =>
        {
            if (value.Value == NextUpOff)
            {
                await SaveValueAsync(SettingKeys.NextUpEnabled, SettingValues.Json(false));
                return;
            }
            await SaveValueAsync(SettingKeys.NextUpPromptSeconds, SettingValues.Json(int.Parse(value.Value, CultureInfo.InvariantCulture)));
            if (offersOff)
            {
                await SaveValueAsync(SettingKeys.NextUpEnabled, SettingValues.Json(true));
            }
        });
    }
}
