using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Settings;
using Granary.Core.Playback;
using Granary.Core.Settings;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels;

// The Brightness section of the Subtitle appearance panel (the web's SubtitleAppearancePanelView; Silo's apps have it in
// their player too): a percentage each for SDR, HDR and Dolby Vision, there while the server has the setting
// (playback.subtitle_brightness). A change dims at once, for the range that plays. It is saved as the web saves it
// (useSubtitleBrightnessSetting): the setting is read again, the changed ranges go over what it holds now, and the
// whole goes back where it came from, this device's own value when it has one, else the profile's. So a range changed
// elsewhere meanwhile stays, and so do a device's other ranges. "Use fallback style" clears it with the look.
public sealed partial class PlayerViewModel
{
    // The brightness that shows here: set by the viewer or read by the panel; null until then, and for a new title, which
    // shows what its start read.
    private SubtitleBrightness? _brightness;

    // The ranges changed here that the server does not have yet: on their way to it, or refused. While there are any, a
    // read does not take the screen back, and the next change saves them with it.
    private sealed class BrightnessChanges
    {
        public Dictionary<SubtitleDynamicRange, int>? Pending { get; set; }
    }

    // A queued write keeps its title's changes. Only the current title can update the screen.
    private BrightnessChanges _brightnessChanges = new();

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

    private SubtitleBrightness? ShownBrightness => _brightness ?? _playback?.Preferences.SubtitleBrightness;

    partial void OnSdrBrightnessChanged(double value) => EditBrightness(SubtitleDynamicRange.Sdr, value);

    partial void OnHdrBrightnessChanged(double value) => EditBrightness(SubtitleDynamicRange.Hdr, value);

    partial void OnDolbyVisionBrightnessChanged(double value) => EditBrightness(SubtitleDynamicRange.DolbyVision, value);

    // The panel opens: the brightness that shows, until the read says what the server has now.
    private void OpenBrightness() => ShowBrightness(ShownBrightness);

    // The viewer changed a box: it dims at once; saved after the saves before it, the latest change with those before it
    // that are not saved yet.
    private void EditBrightness(SubtitleDynamicRange range, double value)
    {
        if (_showingBrightness || ShownBrightness is not { } current)
        {
            return;
        }
        // An emptied box holds no number: the value it had comes back, as does one from outside the limits, brought inside.
        var next = double.IsFinite(value) ? current.With(range, (int)Math.Round(value)) : current;
        _brightness = next;
        ShowBrightness(next);
        if (next == current)
        {
            return;
        }
        // A read on its way has the server's value from before this.
        _lookGeneration++;
        _engine.SetSubtitleBrightness(next);
        if (_settings is not { } settings)
        {
            return;
        }
        var owner = settings.Owner;
        var changes = _brightnessChanges;
        var edits = new Dictionary<SubtitleDynamicRange, int>(changes.Pending ?? []) { [range] = next.For(range) };
        changes.Pending = edits;
        SubtitleBrightness? stored = null;
        _ = LookSaves.RunAsync(async () =>
        {
            // A later change saves these with its own; a reset set them aside.
            if (ReferenceEquals(changes.Pending, edits) && settings.Owner == owner)
            {
                stored = await SaveBrightnessAsync(settings, edits);
            }
        }, saved =>
        {
            // A later change, a reset or another title took over.
            if (changes != _brightnessChanges || !ReferenceEquals(changes.Pending, edits))
            {
                return;
            }
            // Best effort, as the look: refused, the ranges stay on screen as unsaved, for the next change to save.
            if (saved && stored is not null)
            {
                _brightnessChanges.Pending = null;
                // With the ranges as they were changed elsewhere meanwhile.
                ApplyBrightness(stored);
                AppearanceStatus = AppearanceSavedText;
            }
            else
            {
                AppearanceStatus = AppText.Get("granary.player.appearance.saveFailed");
            }
        });
    }

    // The whole value as the server has it now with the changed ranges over it, to the scope it came from; null when the
    // server no longer has the setting.
    private static async Task<SubtitleBrightness?> SaveBrightnessAsync(IProfileSettings settings, IReadOnlyDictionary<SubtitleDynamicRange, int> edits)
    {
        var owner = settings.Owner;
        var values = await settings.ReadAsync([SettingKeys.SubtitleBrightness], CancellationToken.None);
        if (settings.Owner != owner || !values.TryGetValue(SettingKeys.SubtitleBrightness, out var held))
        {
            return null;
        }
        var next = edits.Aggregate(SubtitleBrightness.From(held.Value), (brightness, edit) => brightness.With(edit.Key, edit.Value));
        if (held.Source == SettingScopes.ProfileDevice)
        {
            await settings.SaveOnDeviceAsync(SettingKeys.SubtitleBrightness, next.ToJson(), CancellationToken.None);
        }
        else
        {
            await settings.SaveAsync(SettingKeys.SubtitleBrightness, next.ToJson(), clearDevice: false, CancellationToken.None);
        }
        return next;
    }

    // "Use fallback style", after the look's reset: the stored brightness is cleared, and what the server has then shows.
    private Task ResetBrightnessAsync(IProfileSettings settings, int generation)
    {
        var changes = _brightnessChanges;
        var aside = changes.Pending;
        changes.Pending = null;
        var fallback = SubtitleBrightness.Default;
        return LookSaves.RunAsync(async () =>
        {
            await settings.ResetAsync(SettingKeys.SubtitleBrightness, CancellationToken.None);
            var values = await settings.ReadAsync([SettingKeys.SubtitleBrightness], CancellationToken.None);
            fallback = values.TryGetValue(SettingKeys.SubtitleBrightness, out var held) ? SubtitleBrightness.From(held.Value) : fallback;
        }, reset =>
        {
            if (!reset)
            {
                // Changes it set aside go with a change made meanwhile, whose save is still to come and whose ranges are the
                // newer ones, also once another title plays. Without one they are still on screen, unsaved, and wait for the
                // next change.
                foreach (var (range, percent) in aside ?? [])
                {
                    (changes.Pending ??= []).TryAdd(range, percent);
                }
            }
            if (changes != _brightnessChanges)
            {
                return;
            }
            if (!reset)
            {
                AppearanceStatus = AppText.Get("granary.player.appearance.resetFailed");
                return;
            }
            // A change made meanwhile stays, and is saved after this.
            if (generation == _lookGeneration)
            {
                ApplyBrightness(fallback);
            }
        });
    }

    // What the server has now, read with the look: ranges still on their way to it, or that it did not take, are newer
    // than what it answers.
    private void TakeBrightness(IReadOnlyDictionary<string, EffectiveSetting> values)
    {
        if (_brightnessChanges.Pending is null && values.TryGetValue(SettingKeys.SubtitleBrightness, out var held))
        {
            ApplyBrightness(SubtitleBrightness.From(held.Value));
        }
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

    // The range the picture goes out in, as the engine's snapshot has it: it changes while the panel is open (HDR output
    // takes a moment to start, a monitor leaves HDR), also while the title is paused.
    private void ShowPlayingRange()
    {
        var range = _engineState.SubtitleRange;
        PlayingRangeText = AppText.Get("web.settings.subtitlePanel.brightnessActiveRange", ("range", AppText.Get(range switch
        {
            SubtitleDynamicRange.Hdr => "web.settings.subtitlePanel.brightnessHdr",
            SubtitleDynamicRange.DolbyVision => "web.settings.subtitlePanel.brightnessDolbyVision",
            _ => "web.settings.subtitlePanel.brightnessSdr",
        })));
        PlayingBrightness = (ShownBrightness ?? SubtitleBrightness.Default).For(range);
    }

    // A new title shows the profile's brightness as its start reads it; until then, and for a file or address played
    // without a server, nothing is dimmed.
    private void ResetBrightness()
    {
        _brightness = null;
        _brightnessChanges = new();
        _engine.SetSubtitleBrightness(SubtitleBrightness.Default);
    }
}
