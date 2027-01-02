using Granary.Core.Api.Catalog;
using Granary.Core.Api.Playback;
using Granary.Core.ViewModels.Detail;
using static Granary.Tests.Browse.ItemDetailPayloads;

namespace Granary.Tests.Browse;

/// <summary>Media Info lists a file as the web's mediaSpecSections.ts and MediaInfoDialog.tsx do.</summary>
public sealed class DetailMediaInfoTests
{
    private static readonly FileVersion Remux = new()
    {
        FileId = "1",
        FileName = "Night.Harbor.2025.2160p.REMUX.mkv",
        FilePath = "/media/movies/Night Harbor (2025)/Night.Harbor.2025.2160p.REMUX.mkv",
        Resolution = "2160p",
        CodecVideo = "hevc",
        CodecAudio = "truehd",
        Container = "mkv",
        FileSize = 41_768_556_954,
        Duration = 10_152,
        Bitrate = 54_000,
        EditionRaw = "Director's Cut",
        VideoTracks =
        [
            new WatchVideoTrack
            {
                Codec = "hevc", Profile = "Main 10", Level = 153, Width = 3840, Height = 1600, AspectRatio = "12:5", FrameRate = "23.976",
                Bitrate = 48_000, BitDepth = 10, PixelFormat = "yuv420p10le", VideoRangeType = "DOVIWithHDR10", DvProfile = 8, DvBlCompatId = 1,
                ColorPrimaries = "bt2020", ColorTransfer = "smpte2084", ColorSpace = "bt2020nc", ReferenceFrames = 1,
            },
        ],
        AudioTracks =
        [
            new WatchAudioTrack { Title = "TrueHD Atmos 7.1", Language = "eng", Codec = "truehd", Layout = "7.1", Channels = 8, SampleRate = 48_000, BitDepth = 24, Default = true },
            new WatchAudioTrack { Language = "ger", Codec = "ac3", Channels = 6, Bitrate = 640 },
        ],
        SubtitleTracks =
        [
            new WatchSubtitleTrack { Language = "eng", Codec = "subrip", FileName = "Night.Harbor.eng.srt", External = true, HearingImpaired = true },
        ],
    };

    private static string[] Reads(DetailInfoSection section) => [.. section.Rows.Select(r => $"{r.Label}: {r.Value}")];

    [Fact]
    public void AFile_ListsItself_ThenEveryTrack()
    {
        var sections = DetailMediaInfo.Sections(Remux);

        Assert.Equal(["General", "Video", "Audio 1", "Audio 2", "Subtitle"], sections.Select(s => s.Title));
        Assert.Equal(
            ["Container: MKV", "File Size: 38.9 GB", "Duration: 2h 49m 12s", "Overall Bitrate: 54,000 kbps", "Edition: Director's Cut",
             "File Path: /media/movies/Night Harbor (2025)/Night.Harbor.2025.2160p.REMUX.mkv"], Reads(sections[0]));
        Assert.Equal(
            ["Codec: HEVC", "Profile: Main 10", "Level: 5.1", "Resolution: 3840x1600", "Aspect Ratio: 12:5", "Frame Rate: 23.976 fps",
             "Bitrate: 48,000 kbps", "Bit Depth: 10-bit", "Pixel Format: yuv420p10le", "Chroma Subsampling: 4:2:0",
             "Dynamic Range: Dolby Vision Profile 8 (HDR10 compatible)", "Color Primaries: bt2020", "Color Transfer: smpte2084",
             "Color Space: bt2020nc", "Reference Frames: 1", "Scan: Progressive"], Reads(sections[1]));
        // The track's codec is only its codec; that its title names Atmos shows in the title.
        Assert.Equal(
            ["Title: TrueHD Atmos 7.1", "Language: English", "Codec: TrueHD", "Layout: 7.1", "Channels: 7.1", "Sample Rate: 48,000 Hz",
             "Bit Depth: 24-bit", "Default: Yes"], Reads(sections[2]));
        Assert.Equal(["Language: German", "Codec: AC3", "Channels: 5.1", "Bitrate: 640 kbps"], Reads(sections[3]));
        Assert.Equal(
            ["Language: English", "Format: SUBRIP", "Source: External", "File: Night.Harbor.eng.srt", "Hearing Impaired: Yes"], Reads(sections[4]));
    }

    [Fact]
    public void WhatTheScanDidNotFind_IsLeftOut()
    {
        Assert.Empty(DetailMediaInfo.Sections(new FileVersion()));
        // A viewer who may not see paths gets a file without one, and an embedded track's file name is not a file of its own.
        var sections = DetailMediaInfo.Sections(new FileVersion { Container = "mp4", SubtitleTracks = [new WatchSubtitleTrack { Codec = "ass", FileName = "x.ass" }] });
        Assert.Equal(["Container: MP4"], Reads(sections[0]));
        Assert.Equal(["Format: ASS", "Source: Embedded"], Reads(sections[1]));
    }

    [Fact]
    public void WhenAFileWasAdded_IsToldByTheClockOfThePc()
    {
        var added = new DateTimeOffset(new DateTime(2026, 11, 5, 15, 4, 9, DateTimeKind.Local));

        var general = Assert.Single(DetailMediaInfo.Sections(new FileVersion { AddedAt = added }));

        Assert.Equal(["Added: Nov 5, 2026, 3:04 PM"], Reads(general));
    }

    [Theory]
    [InlineData("hevc", 153, "5.1")]
    [InlineData("hevc", 120, "4")]
    [InlineData("h264", 41, "4.1")]
    [InlineData("av1", 13, "5.1")]
    [InlineData("vc1", 3, "3")]
    [InlineData("hevc", 0, "")]
    [InlineData("h264", -99, "")]
    public void ALevel_IsWrittenAsPeopleSayIt(string codec, int level, string expected) => Assert.Equal(expected, DetailMediaInfo.VideoLevel(codec, level));

    [Theory]
    [InlineData("yuv420p10le", "4:2:0")]
    [InlineData("p010le", "4:2:0")]
    [InlineData("yuv422p", "4:2:2")]
    [InlineData("yuv444p12le", "4:4:4")]
    [InlineData("gbrp", "")]
    [InlineData(null, "")]
    public void ChromaSubsampling_ComesFromThePixelFormat(string? format, string expected) => Assert.Equal(expected, DetailMediaInfo.ChromaSubsampling(format));

    [Fact]
    public void ADynamicRange_NamesDolbyVision_WhatElsePlaysIt_AndHdr10Plus()
    {
        Assert.Equal("Dolby Vision Profile 7.6 (HDR10 compatible, EL)",
            DetailMediaInfo.VideoRange(new WatchVideoTrack { DolbyVision = "Profile 7.6", DvProfile = 7, DvBlCompatId = 6, DvElPresent = true }));
        Assert.Equal("Dolby Vision Profile 8 (HLG compatible)", DetailMediaInfo.VideoRange(new WatchVideoTrack { DvProfile = 8, VideoRangeType = "DOVIWithHLG" }));
        Assert.Equal("Dolby Vision · HDR10+", DetailMediaInfo.VideoRange(new WatchVideoTrack { VideoRangeType = "DOVIWithHDR10Plus", Hdr10Plus = true }));
        Assert.Equal("HDR10+", DetailMediaInfo.VideoRange(new WatchVideoTrack { VideoRange = "HDR", Hdr10Plus = true }));
        Assert.Equal("HDR10 · HDR10+", DetailMediaInfo.VideoRange(new WatchVideoTrack { VideoRangeType = "HDR10", Hdr10Plus = true }));
        Assert.Equal("SDR", DetailMediaInfo.VideoRange(new WatchVideoTrack { VideoRange = "SDR" }));
        Assert.Equal("", DetailMediaInfo.VideoRange(new WatchVideoTrack()));
    }

    [Fact]
    public void Files_GoFromTheBest_AndThePickedOneIsOpen()
    {
        var movie = new CatalogItemDetail
        {
            Type = CatalogItemTypes.Movie,
            Title = "Night Harbor",
            Versions = [new FileVersion { FileId = "2", FileName = "night.harbor.mp4" }, new FileVersion { FileId = "3" }, Remux],
        };

        var sheet = DetailMediaInfo.Sheet(movie, "2");

        Assert.Equal("Night Harbor", sheet.Title);
        Assert.False(sheet.IsSingle);
        Assert.Equal([("2160p · HEVC · DV HDR10 · TrueHD Atmos", "38.9 GB · Remux", false), ("night.harbor.mp4", "", true), ("Version 3", "", false)],
            sheet.Versions.Select(v => (v.Name, v.Detail, v.IsOpen)));
        // One the page no longer lists: the best opens.
        Assert.Equal([true, false, false], DetailMediaInfo.Sheet(movie, "9").Versions.Select(v => v.IsOpen));
    }

    [Fact]
    public async Task AMovieAndAnEpisodeWithFiles_HaveMediaInfo_ASeriesHasNone()
    {
        var fixture = new ItemDetailFixture().Movie().Series();

        var movie = await fixture.LoadAsync(MovieId);
        Assert.True(movie.HasMediaInfo);
        var sheet = movie.MediaInfo();
        Assert.NotNull(sheet);
        Assert.Equal(movie.DisplayTitle, sheet.Title);
        Assert.Contains(sheet.Versions, v => v.IsOpen);

        var series = await fixture.LoadAsync(SeriesId);
        Assert.False(series.HasMediaInfo);
        Assert.Null(series.MediaInfo());
    }

    [Fact]
    public void OnlyWhereAFileIs_CanBeCopied()
    {
        var rows = DetailMediaInfo.Sections(Remux).SelectMany(s => s.Rows).Where(r => r.IsSelectable);

        Assert.Equal([Remux.FilePath, "Night.Harbor.eng.srt"], rows.Select(r => r.Value));
    }

    [Fact]
    public void AFilesName_TellsBothItsLines()
    {
        Assert.Equal("2160p · HEVC, 38.9 GB · Remux", new MediaInfoVersion("2160p · HEVC", "38.9 GB · Remux", [], IsOpen: false).AccessibleName);
        Assert.Equal("2160p · HEVC", new MediaInfoVersion("2160p · HEVC", "", [], IsOpen: false).AccessibleName);
    }
}
