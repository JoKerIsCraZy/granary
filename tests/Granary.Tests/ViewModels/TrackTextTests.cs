using System.Globalization;
using Granary.Core.Api.Playback;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Player;

namespace Granary.Tests.ViewModels;

/// <summary>The audio menu's wording, as Silo's web player has it (web/src/lib/mediaFormat.ts, versionFormatUtils.ts).</summary>
public sealed class TrackTextTests
{
    [Theory]
    [InlineData("de", "German")]
    [InlineData("ger", "German")]
    [InlineData("deu", "German")]
    [InlineData("eng", "English")]
    [InlineData("fre", "French")]
    [InlineData("pt-BR", "Portuguese (Brazil)")]
    [InlineData("pt_BR", "Portuguese (Brazil)")]
    [InlineData("und", "Unknown language")]
    [InlineData("xx", "Unknown language (xx)")]
    [InlineData("english", "English")]
    [InlineData(" ", "")]
    [InlineData(null, "")]
    public void LanguageName_IsTheEnglishName(string? language, string expected) =>
        Assert.Equal(expected, TrackText.LanguageName(language));

    [Theory]
    [InlineData("eac3", null, null, "EAC3")]
    [InlineData("eac3", "Dolby Digital Plus + Dolby Atmos", null, "DD+ Atmos")]
    [InlineData("truehd", null, "TrueHD Atmos 7.1", "TrueHD Atmos")]
    [InlineData("ac3", null, "AC3 5.1 (from TrueHD Atmos)", "AC3")]
    [InlineData("dts", "DTS-HD MA", null, "DTS")]
    [InlineData("dts-hd ma", null, null, "DTS-HD")]
    [InlineData("aac", null, null, "AAC")]
    [InlineData("opus", null, null, "OPUS")]
    [InlineData("", null, null, "")]
    public void AudioCodec_IsTheFamily_WithAtmosOnlyWhereItCanBe(string codec, string? profile, string? title, string expected) =>
        Assert.Equal(expected, TrackText.AudioCodec(new WatchAudioTrack { Codec = codec, Profile = profile, Title = title }));

    [Theory]
    [InlineData(8, "7.1")]
    [InlineData(6, "5.1")]
    [InlineData(2, "stereo")]
    [InlineData(1, "1 ch")]
    [InlineData(0, "")]
    public void Channels_AreNamedAsOnTheWeb(int channels, string expected) => Assert.Equal(expected, TrackText.Channels(channels));

    [Fact]
    public void AnUntitledTrack_IsNamedByWhatTheFileSays()
    {
        Assert.Equal("Commentary", TrackText.AudioTitle(new WatchAudioTrack { Title = "Commentary", EmbeddedTitle = "Embedded" }, 1));
        Assert.Equal("Embedded", TrackText.AudioTitle(new WatchAudioTrack { Title = " ", EmbeddedTitle = "Embedded" }, 1));
        Assert.Equal("German", TrackText.AudioTitle(new WatchAudioTrack { Language = "ger", Codec = "eac3", Channels = 6 }, 1));
    }

    [Theory]
    [InlineData("ATSC A/52B (AC-3, E-AC-3)", true)]
    [InlineData("AAC (Advanced Audio Coding)", true)]
    [InlineData("DTS-HD MA 5.1", true)]
    [InlineData("MPEG audio layer 3", true)]
    [InlineData("PCM signed 16-bit little-endian", true)]
    [InlineData("Commentary 5.1", false)]
    [InlineData("1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ATitleOfFormatWordsAlone_OnlyNamesTheFormat(string? title, bool namesFormat) =>
        Assert.Equal(namesFormat, TrackText.OnlyNamesAudioFormat(title));

    [Fact]
    public void ATitleThatOnlyNamesTheFormat_GivesWayToTheLanguage_WhenThereIsOne()
    {
        Assert.Equal("English", TrackText.AudioTitle(new WatchAudioTrack { Title = "ATSC A/52B (AC-3, E-AC-3)", Language = "eng" }, 1));
        Assert.Equal("ATSC A/52B (AC-3, E-AC-3)", TrackText.AudioTitle(new WatchAudioTrack { Title = "ATSC A/52B (AC-3, E-AC-3)" }, 1));
    }

    [Fact]
    public void ATrackTheFileSaysNothingOf_IsNamedByItsPlace_AsOnTheWeb()
    {
        Assert.Equal("Track 3", TrackText.AudioTitle(new WatchAudioTrack(), 3));
        Assert.Equal(["German", "Track 2"],
            AudioTrackOption.For([new() { Language = "ger", Codec = "eac3", Channels = 6 }, new()], selected: null).Select(row => row.Title));

        using var german = AppText.Use(TextLanguage.Load("de"));
        Assert.Equal("Spur 3", TrackText.AudioTitle(new WatchAudioTrack(), 3));
    }

    [Fact]
    public void TheDetailLine_SaysCodecAndLayout_AndTheLanguageUnlessTheTitleDoes()
    {
        var track = new WatchAudioTrack { Language = "de", Codec = "ac3", Channels = 6, Layout = "5.1(side)", Bitrate = 640, SampleRate = 48000 };

        Assert.Equal("AC3 · 5.1 · German", TrackText.AudioMeta(track, "Deutsch"));
        Assert.Equal("AC3 · 5.1", TrackText.AudioMeta(track, "german"));
        Assert.Equal("5.1(side) · 640 kbps · 48,000 Hz", TrackText.CompactAudioMeta(track));
    }

    [Fact]
    public void TheMenu_HasARowPerTrack_TheOneThatPlaysChecked()
    {
        IReadOnlyList<WatchAudioTrack> tracks =
        [
            new() { Language = "eng", Codec = "eac3", Channels = 6, Default = true },
            new() { Language = "ger", Title = "Deutsch", Codec = "truehd", Profile = "Dolby TrueHD + Dolby Atmos", Channels = 8 },
        ];

        var rows = AudioTrackOption.For(tracks, selected: 1);

        Assert.Equal(
            [
                new AudioTrackOption(0, "English", "EAC3 · 5.1", IsDefault: true, IsSelected: false),
                new AudioTrackOption(1, "Deutsch", "TrueHD Atmos · 7.1 · German", IsDefault: false, IsSelected: true),
            ],
            rows);
        Assert.Equal("English, EAC3 · 5.1, Default", rows[0].AccessibleName);
    }

    [Fact]
    public void TheAudioButton_SaysTheLanguageAndLayoutOfTheTrackThatPlays()
    {
        IReadOnlyList<WatchAudioTrack> tracks = [new() { Language = "eng", Channels = 6 }, new() { Channels = 2 }, new()];

        Assert.Equal(["English 5.1", "stereo", "", "", ""],
            new int?[] { 0, 1, 2, null, 3 }.Select(selected => AudioTrackOption.ButtonLabel(tracks, selected)));
    }

    [Fact]
    public void WithoutASelection_NoRowIsChecked() =>
        Assert.DoesNotContain(AudioTrackOption.For([new WatchAudioTrack(), new WatchAudioTrack()], selected: null), row => row.IsSelected);
}
