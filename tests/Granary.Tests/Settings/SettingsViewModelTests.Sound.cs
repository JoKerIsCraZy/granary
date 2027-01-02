using Granary.Core.Playback;
using Granary.Tests.Fakes;

namespace Granary.Tests.Settings;

// Settings → Playback → Sound.
public sealed partial class SettingsViewModelTests
{
    private static readonly SoundDevice Desk = new("wasapi/{desk}", "Speakers (Realtek Audio)");
    private static readonly SoundDevice Receiver = new("wasapi/{receiver}", "Receiver (HDMI)");

    [Fact]
    public async Task Sound_StartsAsWithoutAnyChoice_AndShowingItSavesNothing()
    {
        var page = Playback(soundDevices: new FakeSoundDevices(Desk, Receiver));
        await page.LoadSoundDevicesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Windows default", "Speakers (Realtek Audio)", "Receiver (HDMI)"], page.SoundDeviceChoices.Select(c => c.Label));
        Assert.Equal("Windows default", page.SelectedSoundDevice?.Label);
        Assert.Equal(["Automatic", "Stereo", "5.1", "7.1"], page.SpeakerChoices.Select(c => c.Label));
        Assert.Equal("Automatic", page.SelectedSpeakers?.Label);
        Assert.Equal(["Automatic", "DTS Core Only", "Dolby Only", "Off"], page.PassthroughChoices.Select(c => c.Label));
        Assert.Equal("Off", page.SelectedPassthrough?.Label);
        Assert.False(page.IsSoundExclusive);
        Assert.Empty(_device.SavedSound);
    }

    [Fact]
    public async Task EachSoundChoice_IsThisPcs_AndKeepsTheOthers()
    {
        var page = Playback(soundDevices: new FakeSoundDevices(Desk, Receiver));
        await page.LoadSoundDevicesAsync(TestContext.Current.CancellationToken);

        page.SelectedSoundDevice = page.SoundDeviceChoices[2];
        page.SelectedSpeakers = page.SpeakerChoices[3];
        page.SelectedPassthrough = page.PassthroughChoices[2];
        page.IsSoundExclusive = true;

        Assert.Equal(new SoundOutput
        {
            Device = Receiver, Speakers = SpeakerLayout.Surround71, Passthrough = SurroundPassthrough.DolbyOnly, IsExclusive = true,
        }, _device.Sound);
        Assert.Equal(4, _device.SavedSound.Count);
        Assert.Empty(_settings.Writes);

        page.SelectedSoundDevice = page.SoundDeviceChoices[0];

        Assert.Null(_device.Sound.Device);
        Assert.Equal(SpeakerLayout.Surround71, _device.Sound.Speakers);
    }

    [Fact]
    public async Task TheSoundChosenBefore_ShowsAsSaved_WithADeviceThatIsNotConnected()
    {
        _device.Sound = new SoundOutput
        {
            Device = Receiver, Speakers = SpeakerLayout.Surround51, Passthrough = SurroundPassthrough.DtsCore, IsExclusive = true,
        };
        var page = Playback(soundDevices: new FakeSoundDevices(Desk));
        Assert.Equal(["Windows default", "Receiver (HDMI)"], page.SoundDeviceChoices.Select(c => c.Label));
        Assert.Equal("Receiver (HDMI)", page.SelectedSoundDevice?.Label);

        await page.LoadSoundDevicesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Windows default", "Speakers (Realtek Audio)", "Receiver (HDMI)"], page.SoundDeviceChoices.Select(c => c.Label));
        Assert.Equal("wasapi/{receiver}", page.SelectedSoundDevice?.Value);
        Assert.Equal("5.1", page.SelectedSpeakers?.Value);
        Assert.Equal("dts_core", page.SelectedPassthrough?.Value);
        Assert.True(page.IsSoundExclusive);
        Assert.Empty(_device.SavedSound);
    }

    // The select lets go of its choice as the list under it changes, and shows the same device again after.
    [Fact]
    public async Task ASelectThatLetsGoAsTheDevicesArrive_ChangesNothing()
    {
        _device.Sound = new SoundOutput { Device = Receiver };
        var page = Playback(soundDevices: new FakeSoundDevices(Desk, Receiver));
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(page.SoundDeviceChoices))
            {
                page.SelectedSoundDevice = null;
            }
        };

        await page.LoadSoundDevicesAsync(TestContext.Current.CancellationToken);

        Assert.Equal("wasapi/{receiver}", page.SelectedSoundDevice?.Value);
        Assert.Empty(_device.SavedSound);
    }

    // WinUI's select is empty after its list changed, and fills only when the choice is told again.
    [Fact]
    public async Task TheChosenDevice_IsToldAgain_OnceTheDevicesArrived()
    {
        _device.Sound = new SoundOutput { Device = Receiver };
        var page = Playback(soundDevices: new FakeSoundDevices(Desk, Receiver));
        var told = new List<string?>();
        page.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        await page.LoadSoundDevicesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(nameof(page.SelectedSoundDevice), told[^1]);
        Assert.True(told.IndexOf(nameof(page.SoundDeviceChoices)) < told.LastIndexOf(nameof(page.SelectedSoundDevice)));
    }

    [Fact]
    public async Task ADeviceWindowsRenamed_IsKeptByItsNewName()
    {
        _device.Sound = new SoundOutput { Device = Receiver with { Name = "Old name" }, Speakers = SpeakerLayout.Stereo };
        var page = Playback(soundDevices: new FakeSoundDevices(Desk, Receiver));

        await page.LoadSoundDevicesAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Receiver (HDMI)", page.SelectedSoundDevice?.Label);
        Assert.Equal(new SoundOutput { Device = Receiver, Speakers = SpeakerLayout.Stereo }, _device.Sound);
    }

    [Fact]
    public async Task WithoutTheListOfDevices_TheChoiceStands()
    {
        _device.Sound = new SoundOutput { Device = Receiver };
        var page = Playback(soundDevices: new FakeSoundDevices { FailWith = new InvalidOperationException("no answer") });

        await page.LoadSoundDevicesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Windows default", "Receiver (HDMI)"], page.SoundDeviceChoices.Select(c => c.Label));
        Assert.Equal("Receiver (HDMI)", page.SelectedSoundDevice?.Label);
    }

    [Fact]
    public void Passthrough_SaysWhatTheChosenOneDoes_AndWhereTheVolumeIsSetThen()
    {
        var page = Playback();
        Assert.Equal("Decodes surround sound on this device. Some TVs and soundbars then play it in stereo.", page.PassthroughDetail);
        Assert.Equal("", page.PassthroughVolumeText);

        var told = new List<string?>();
        page.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        string[] details =
        [
            .. page.PassthroughChoices.Take(3).Select(choice =>
            {
                page.SelectedPassthrough = choice;
                Assert.StartsWith("Set the volume on your soundbar or receiver", page.PassthroughVolumeText, StringComparison.Ordinal);
                return page.PassthroughDetail;
            }),
        ];

        Assert.Equal(
            [
                "Sends every surround format your sound system says it supports.",
                "Plays DTS-HD as standard DTS. Choose this if DTS-HD videos have no sound.",
                "Sends Dolby formats and converts DTS. Choose this if DTS videos have no sound.",
            ], details);
        Assert.Contains(nameof(page.PassthroughDetail), told);
        Assert.Contains(nameof(page.PassthroughVolumeText), told);
    }
}
