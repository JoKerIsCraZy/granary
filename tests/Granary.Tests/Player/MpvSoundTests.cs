using Granary.Core.Playback;
using Granary.Player;

namespace Granary.Tests.Player;

/// <summary>This PC's sound output as mpv's options.</summary>
public sealed class MpvSoundTests
{
    private static readonly SoundDevice Receiver = new("wasapi/{receiver}", "Receiver (HDMI)");
    private static readonly HashSet<string> NoFile = [];

    private static string Options(SoundOutput sound, bool decodes = false, IReadOnlySet<string>? file = null) =>
        string.Join(" ", MpvSound.Options(sound, decodes, file ?? NoFile).Select(o => $"{o.Key}={o.Value}"));

    [Fact]
    public void WithoutAnyChoice_EveryOptionIsMpvsOwn()
    {
        Assert.Equal("audio-device=auto audio-exclusive=no audio-channels=auto-safe audio-spdif=", Options(SoundOutput.Default));
        Assert.All(MpvSound.Options(SoundOutput.Default, decodes: false, NoFile), option => Assert.Equal(MpvSound.Default(option.Key), option.Value));
        Assert.Equal(MpvSound.Names.Order(), MpvSound.Options(SoundOutput.Default, decodes: false, NoFile).Select(o => o.Key).Order());
    }

    [Fact]
    public void AChosenDevice_IsNamedAsMpvNamesIt_AndCanBeHadAlone() =>
        Assert.Equal("audio-device=wasapi/{receiver} audio-exclusive=yes audio-channels=auto-safe audio-spdif=",
            Options(new SoundOutput { Device = Receiver, IsExclusive = true }));

    // mpv takes the layout of the list nearest the title's, so a stereo title is not mixed up.
    [Theory]
    [InlineData(SpeakerLayout.Automatic, "auto-safe")]
    [InlineData(SpeakerLayout.Stereo, "stereo")]
    [InlineData(SpeakerLayout.Surround51, "5.1,stereo")]
    [InlineData(SpeakerLayout.Surround71, "7.1,5.1,stereo")]
    public void Speakers_AreTheMostTheTitleIsPlayedOn(SpeakerLayout speakers, string channels) =>
        Assert.Contains($" audio-channels={channels} ", Options(new SoundOutput { Speakers = speakers }), StringComparison.Ordinal);

    [Theory]
    [InlineData(SurroundPassthrough.Off, "")]
    [InlineData(SurroundPassthrough.Automatic, "ac3,eac3,truehd,dts-hd")]
    [InlineData(SurroundPassthrough.DtsCore, "ac3,eac3,truehd,dts")]
    [InlineData(SurroundPassthrough.DolbyOnly, "ac3,eac3,truehd")]
    public void Passthrough_NamesTheFormatsThatGoOutUndecoded(SurroundPassthrough passthrough, string codecs) =>
        Assert.EndsWith($" audio-spdif={codecs}", Options(new SoundOutput { Passthrough = passthrough }), StringComparison.Ordinal);

    [Fact]
    public void AtAnotherSpeed_EverythingIsDecoded_OnTheSameDevice() =>
        Assert.Equal("audio-device=wasapi/{receiver} audio-exclusive=no audio-channels=auto-safe audio-spdif=",
            Options(new SoundOutput { Device = Receiver, Passthrough = SurroundPassthrough.Automatic }, decodes: true));

    [Fact]
    public void WhatTheViewersMpvConfNames_IsLeftToIt() =>
        Assert.Equal("audio-exclusive=yes audio-channels=5.1,stereo",
            Options(new SoundOutput { Device = Receiver, IsExclusive = true, Speakers = SpeakerLayout.Surround51, Passthrough = SurroundPassthrough.Automatic },
                file: new HashSet<string> { "audio-device", "audio-spdif" }));

    [Fact]
    public void MpvsDeviceList_GivesTheDevices_WithoutItsEntriesForTheDefault()
    {
        const string List = """
            [ { "name": "auto", "description": "Autoselect device" }, { "name": "wasapi/{speakers}", "description": "Speakers (Realtek Audio)" },
              { "name": "wasapi/{receiver}", "description": "Receiver (HDMI)" }, { "name": "wasapi/{nameless}" },
              { "name": "wasapi", "description": "Default (wasapi)" }, { "name": "openal", "description": "Default (openal)" }, { "name": 7 }, "wasapi/{text}" ]
            """;

        Assert.Equal([new SoundDevice("wasapi/{speakers}", "Speakers (Realtek Audio)"), Receiver, new SoundDevice("wasapi/{nameless}", "wasapi/{nameless}")],
            MpvSound.Devices(List));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[ { \"name\": ")]
    public void AnythingElse_IsNoList(string? json) => Assert.Null(MpvSound.Devices(json));

    [Theory]
    [InlineData("cplayer", "Could not open/initialize audio device -> no sound.", true)]
    [InlineData("cplayer", "Audio: no audio", false)]
    [InlineData("ao/wasapi", "Could not open/initialize audio device -> no sound.", false)]
    public void MpvsLog_SaysWhenTheDeviceDidNotOpen(string prefix, string text, bool silence) =>
        Assert.Equal(silence, MpvSound.IsSilence(prefix, text));
}
