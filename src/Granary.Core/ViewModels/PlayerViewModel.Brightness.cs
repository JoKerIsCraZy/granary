using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Settings;
using Granary.Core.Playback;
using Granary.Core.Settings;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels;

// The Brightness section of the Subtitle appearance panel (the web's SubtitleAppearancePanelView; Silo's apps have it in
// their player too): a percentage each for SDR, HDR and Dolby Vision, there while the server has the setting
// (playback.subtitle_brightness). A change dims at once, for the range that plays, and is saved where the value came
// from: this device's own row when it has one, so the device's other ranges stay, else the profile's (the web's
// useSubtitleBrightnessSetting). "Use fallback style" clears it with the look.
public sealed partial class PlayerViewModel
{
    // The brightness the viewer set here, or the panel read, until a new title reads the profile's; the latest one
    // waiting to be saved; whether it is this device's own value, where a change is then saved too.
    private SubtitleBrightness? _brightness;
    private SubtitleBrightness? _brightnessToSave;
    private bool _brightnessOnDevice;

    // The brightness on screen is one the server does not have: its save failed. A read does not take it back.
    private bool _brightnessUnsaved;

    // The boxes are being filled, not edited.
    private bool _showingBrightness;

    /// <summary>The server has the setting: the panel shows the Brightness section.</summary>
    [ObservableProperty]
    public partial bool HasBrightness { get; private set; }

    /// <summary>The three boxes, in percent; a number box holds a double.</summary>
    [ObservableProperty]
    public partial double SdrBrightness { get; set; } = SubtitleBrightness.Max;

    [ObservableProperty]
    public partial double HdrBrightness { get; set; } = SubtitleBrightness.Max;

    [ObservableProperty]
    public partial double DolbyVisionBrightness { get; set; } = SubtitleBrightness.Max;

    /// <summary>"Playing in HDR": the range whose brightness applies now.</summary>
    [ObservableProperty]
    public partial string PlayingRangeText { get; private set; } = "";

    /// <summary>The brightness of the range that plays, in percent, which the panel's preview is dimmed to.</summary>
    [ObservableProperty]
    public partial double PlayingBrightness { get; private set; } = SubtitleBrightness.Max;

    public static string SdrText => AppText.Get("web.settings.subtitlePanel.brightnessSdr");

    public static string HdrText => AppText.Get("web.settings.subtitlePanel.brightnessHdr");

    public static string DolbyVisionText => AppText.Get("web.settings.subtitlePanel.brightnessDolbyVision");

    private SubtitleBrightness? ShownBrightness => _brightness ?? _playback?.Preferences.SubtitleBrightness;

    partial void OnSdrBrightnessChanged(double value) => EditBrightness(SubtitleDynamicRange.Sdr, value);

    partial void OnHdrBrightnessChanged(double value) => EditBrightness(SubtitleDynamicRange.Hdr, value);

    partial void OnDolbyVisionBrightnessChanged(double value) => EditBrightness(SubtitleDynamicRange.DolbyVision, value);

    // The panel opens: the brightness that shows, until the read says what the server has now.
    private void OpenBrightness()
    {
        if (_brightness is null)
        {
            _brightnessOnDevice = _playback?.Preferences.SubtitleBrightnessOnDevice ?? false;
        }
        ShowBrightness(ShownBrightness);
    }

    // The viewer changed a box: it dims at once; saved after the saves before it, the latest change only.
    private void EditBrightness(SubtitleDynamicRange range, double value)
    {
        if (_showingBrightness || ShownBrightness is not { } current)
        {
            return;
        }
        // An emptied box holds no number: the value it had comes back, as does one from outside the limits, clamped.
        var next = double.IsFinite(value) ? current.With(range, (int)Math.Round(value)) : current;
        ShowBrightness(next);
        if (next == current)
        {
            return;
        }
        _lookGeneration++;
        _brightness = next;
        _engine.SetSubtitleBrightness(next);
        if (_settings is not { } settings)
        {
            return;
        }
        _brightnessToSave = next;
        _ = LookSaves.RunAsync(() =>
        {
            if (!ReferenceEquals(_brightnessToSave, next))
            {
                return Task.CompletedTask;
            }
            return _brightnessOnDevice
                ? settings.SaveOnDeviceAsync(SettingKeys.SubtitleBrightness, next.ToJson(), CancellationToken.None)
                : settings.SaveAsync(SettingKeys.SubtitleBrightness, next.ToJson(), clearDevice: false, CancellationToken.None);
        }, saved =>
        {
            if (ReferenceEquals(_brightnessToSave, next))
            {
                _brightnessToSave = null;
                // Best effort, as the look: it stays on screen, and the next change saves it.
                _brightnessUnsaved = !saved;
                AppearanceStatus = saved ? AppearanceSavedText : AppText.Get("granary.player.appearance.saveFailed");
            }
        });
    }

    // What the server has now, read with the look: a brightness still on its way to the server, or one it did not take,
    // is newer than what it answers.
    private void TakeBrightness(IReadOnlyDictionary<string, EffectiveSetting> values)
    {
        if (_brightnessToSave is not null || _brightnessUnsaved || !values.TryGetValue(SettingKeys.SubtitleBrightness, out var value))
        {
            return;
        }
        _brightnessOnDevice = value.Source == SettingScopes.ProfileDevice;
        ApplyBrightness(SubtitleBrightness.From(value.Value));
    }

    private void ApplyBrightness(SubtitleBrightness brightness)
    {
        if (brightness != ShownBrightness)
        {
            _engine.SetSubtitleBrightness(brightness);
        }
        _brightness = brightness;
        ShowBrightness(brightness);
    }

    private void ShowBrightness(SubtitleBrightness? brightness)
    {
        _showingBrightness = true;
        try
        {
            HasBrightness = brightness is not null;
            var shown = brightness ?? SubtitleBrightness.Default;
            SdrBrightness = shown.Sdr;
            HdrBrightness = shown.Hdr;
            DolbyVisionBrightness = shown.DolbyVision;
        }
        finally
        {
            _showingBrightness = false;
        }
        ShowPlayingRange();
    }

    // The range the picture goes out in, which can change while the panel is open (HDR output takes a moment to start).
    private void ShowPlayingRange()
    {
        var range = _engine.SubtitleRange;
        PlayingRangeText = AppText.Get("web.settings.subtitlePanel.brightnessActiveRange", ("range", range switch
        {
            SubtitleDynamicRange.Hdr => HdrText,
            SubtitleDynamicRange.DolbyVision => DolbyVisionText,
            _ => SdrText,
        }));
        PlayingBrightness = (ShownBrightness ?? SubtitleBrightness.Default).For(range);
    }

    // A new title shows the profile's brightness as it reads it.
    private void ResetBrightness()
    {
        _brightness = null;
        _brightnessOnDevice = false;
        _brightnessUnsaved = false;
    }
}
