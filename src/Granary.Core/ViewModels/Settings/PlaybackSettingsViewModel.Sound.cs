using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Settings;

// Settings → Playback → Sound: how this PC plays a title's sound (SoundOutput). Surround Passthrough is the Android TV app's,
// in its order and words; the device, the speakers and the exclusive mode are Granary's own, as no Silo client chooses them.
// Kept on the PC, like the choices of This PC, and a title that plays follows each at once.
public sealed partial class PlaybackSettingsViewModel
{
    // Windows' default, which is no device of its own.
    private static readonly SettingChoice DefaultSoundDevice = new("", AppText.Get("granary.settings.sound.deviceDefault"));

    private readonly ISoundDevices? _soundDevices;

    /// <summary>Windows' default, then the devices that are connected; the chosen one stays listed while it is not.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SettingChoice> SoundDeviceChoices { get; private set; } = [DefaultSoundDevice];

    [ObservableProperty]
    public partial SettingChoice? SelectedSoundDevice { get; set; }

    public IReadOnlyList<SettingChoice> SpeakerChoices { get; } = [.. SoundChoices.Speakers.Select(speakers =>
        new SettingChoice(SoundChoices.Name(speakers), speakers switch
        {
            SpeakerLayout.Stereo => AppText.Get("web.admin.insights.devices.audio.channels.stereo"),
            SpeakerLayout.Surround51 => "5.1",
            SpeakerLayout.Surround71 => "7.1",
            _ => AppText.Get("settings.liveBuffer.automatic"),
        }))];

    [ObservableProperty]
    public partial SettingChoice? SelectedSpeakers { get; set; }

    public IReadOnlyList<SettingChoice> PassthroughChoices { get; } = [.. SoundChoices.Passthrough.Select(passthrough =>
        new SettingChoice(SoundChoices.Name(passthrough), passthrough switch
        {
            SurroundPassthrough.Automatic => AppText.Get("settings.liveBuffer.automatic"),
            SurroundPassthrough.DtsCore => AppText.Get("granary.settings.sound.passthroughDtsCore"),
            SurroundPassthrough.DolbyOnly => AppText.Get("granary.settings.sound.passthroughDolby"),
            _ => AppText.Get("settings.off"),
        }))];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PassthroughDetail))]
    [NotifyPropertyChangedFor(nameof(PassthroughVolumeText))]
    public partial SettingChoice? SelectedPassthrough { get; set; }

    /// <summary>What the chosen passthrough does, as the Android TV app says it under each.</summary>
    public string PassthroughDetail => SoundChoices.PassthroughFrom(SelectedPassthrough?.Value) switch
    {
        SurroundPassthrough.Automatic => AppText.Get("granary.settings.sound.passthroughAutomaticDetail"),
        SurroundPassthrough.DtsCore => AppText.Get("granary.settings.sound.passthroughDtsCoreDetail"),
        SurroundPassthrough.DolbyOnly => AppText.Get("granary.settings.sound.passthroughDolbyDetail"),
        _ => AppText.Get("granary.settings.sound.passthroughOffDetail"),
    };

    /// <summary>Where the volume is set then, and that another speed decodes; empty while it is Off.</summary>
    public string PassthroughVolumeText => SoundChoices.PassthroughFrom(SelectedPassthrough?.Value) == SurroundPassthrough.Off
        ? ""
        : AppText.Get("granary.settings.sound.passthroughVolume");

    /// <summary>The player has the device to itself (<see cref="SoundOutput.IsExclusive"/>).</summary>
    [ObservableProperty]
    public partial bool IsSoundExclusive { get; set; }

    // What the page opens with; showing it saves nothing.
    private void ShowSound(SoundOutput sound)
    {
        ListSoundDevices([]);
        SelectedSpeakers = SpeakerChoices.First(c => c.Value == SoundChoices.Name(sound.Speakers));
        SelectedPassthrough = PassthroughChoices.First(c => c.Value == SoundChoices.Name(sound.Passthrough));
        IsSoundExclusive = sound.IsExclusive;
    }

    /// <summary>Asks for the devices, as the page opens; until they come, the choice stands alone under Windows' default.</summary>
    public async Task LoadSoundDevicesAsync(CancellationToken cancellationToken = default)
    {
        if (_soundDevices is null)
        {
            return;
        }
        try
        {
            ListSoundDevices(await _soundDevices.ReadAsync(cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Without the list, the page and the choice stand as they were.
            _logger.LogWarning(ex, "The sound devices could not be read");
        }
    }

    private void ListSoundDevices(IReadOnlyList<SoundDevice> connected)
    {
        var chosen = _devicePreferences.Sound.Device;
        var choices = new List<SettingChoice> { DefaultSoundDevice };
        choices.AddRange(connected.Select(device => new SettingChoice(device.Id, device.Name)));
        if (chosen is not null && choices.All(c => c.Value != chosen.Id))
        {
            choices.Add(new SettingChoice(chosen.Id, chosen.Name));
        }
        // Let go first: the same choice put back must still be told, or the select stays empty after its list changed.
        SelectedSoundDevice = null;
        SoundDeviceChoices = choices;
        SelectedSoundDevice = choices.First(c => c.Value == (chosen?.Id ?? ""));
    }

    // The select lets its choice go while its list changes, which is not the viewer's. A device Windows renamed is kept by
    // its new name.
    partial void OnSelectedSoundDeviceChanged(SettingChoice? value)
    {
        if (value is not null)
        {
            SaveSound(_devicePreferences.Sound with { Device = value.Value.Length == 0 ? null : new SoundDevice(value.Value, value.Label) });
        }
    }

    partial void OnSelectedSpeakersChanged(SettingChoice? value)
    {
        if (value is not null)
        {
            SaveSound(_devicePreferences.Sound with { Speakers = SoundChoices.SpeakersFrom(value.Value) });
        }
    }

    partial void OnSelectedPassthroughChanged(SettingChoice? value)
    {
        if (value is not null)
        {
            SaveSound(_devicePreferences.Sound with { Passthrough = SoundChoices.PassthroughFrom(value.Value) });
        }
    }

    partial void OnIsSoundExclusiveChanged(bool value) => SaveSound(_devicePreferences.Sound with { IsExclusive = value });

    private void SaveSound(SoundOutput sound)
    {
        if (sound != _devicePreferences.Sound)
        {
            // Never fails, as the switches of This PC.
            _ = _devicePreferences.SetSoundAsync(sound);
        }
    }
}
