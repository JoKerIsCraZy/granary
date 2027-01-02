using System.Globalization;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Playback;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Player;

namespace Granary.Core.ViewModels.Detail;

/// <summary>A file in Media Info: "2160p · HEVC · HDR10 · DTS" over "38.9 GB · Remux", and its facts.</summary>
/// <param name="IsOpen">Its facts show as the dialog opens: the file the page has picked, else the best one.</param>
public sealed record MediaInfoVersion(string Name, string Detail, IReadOnlyList<DetailInfoSection> Sections, bool IsOpen)
{
    public bool HasDetail => Detail.Length > 0;

    /// <summary>Both lines for a screen reader: two files of the same quality differ only in the second.</summary>
    public string AccessibleName => HasDetail ? $"{Name}, {Detail}" : Name;
}

/// <summary>What "Media Info" in a movie's or an episode's More menu shows: each file's facts, the best resolution first.</summary>
public sealed record MediaInfoSheet(string Title, IReadOnlyList<MediaInfoVersion> Versions)
{
    /// <summary>One file shows its facts alone, without a heading to fold them under.</summary>
    public bool IsSingle => Versions.Count == 1;
}

/// <summary>
/// The facts of a file as the web's Media Info lists them (<c>MediaInfoDialog.tsx</c>, <c>mediaSpecSections.ts</c>): the file
/// itself, then every video, audio and subtitle track. A fact the scan did not find is left out. The file's path is among them
/// only when the server sent it, which it does for a viewer allowed to see paths.
/// </summary>
public static class DetailMediaInfo
{
    // HEVC's level is its general_level_idc, thirty times the level; H.264's is ten times the level.
    private const double HevcLevelScale = 30;
    private const double AvcLevelScale = 10;

    // The rows worth copying from.
    private const string FilePathLabel = "web.detail.mediaInfo.row.filePath";
    private const string FileNameLabel = "web.detail.mediaInfo.row.file";

    /// <summary>The dialog for <paramref name="item"/>, with the facts of <paramref name="selectedFileId"/> open.</summary>
    public static MediaInfoSheet Sheet(CatalogItemDetail item, string? selectedFileId)
    {
        ArgumentNullException.ThrowIfNull(item);
        var sorted = PrePlayText.SortByResolution(item.Versions);
        var open = sorted.FirstOrDefault(v => v.FileId.Length > 0 && v.FileId == selectedFileId) ?? sorted.FirstOrDefault();
        return new MediaInfoSheet(DetailFacts.DisplayTitle(item),
            [.. sorted.Select((v, i) => new MediaInfoVersion(NameOf(v, i), PrePlayText.DetailLine(v), Sections(v), ReferenceEquals(v, open)))]);
    }

    /// <summary>A file's facts in the web's order; a section without any is left out.</summary>
    public static IReadOnlyList<DetailInfoSection> Sections(FileVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        IEnumerable<DetailInfoSection> sections =
        [
            General(version),
            .. version.VideoTracks.Select((t, i) => Video(t, i, version.VideoTracks.Count)),
            .. version.AudioTracks.Select((t, i) => Audio(t, i, version.AudioTracks.Count)),
            .. version.SubtitleTracks.Select((t, i) => Subtitle(t, i, version.SubtitleTracks.Count)),
        ];
        return [.. sections.Where(s => s.Rows.Count > 0)];
    }

    /// <summary>"4:2:0" from a pixel format such as <c>yuv420p10le</c> or <c>p010</c>; empty for one that does not say.</summary>
    public static string ChromaSubsampling(string? pixelFormat)
    {
        string format = pixelFormat?.Trim().ToLowerInvariant() ?? "";
        return Has("444") ? "4:4:4"
            : Has("440") ? "4:4:0"
            : Has("422") ? "4:2:2"
            : Has("420") || Starts("nv12") || Starts("nv21") || Starts("p010") || Starts("p016") ? "4:2:0"
            : Has("411") ? "4:1:1"
            : Has("410") ? "4:1:0"
            : "";

        bool Has(string part) => format.Contains(part, StringComparison.Ordinal);

        bool Starts(string part) => format.StartsWith(part, StringComparison.Ordinal);
    }

    /// <summary>A codec's level as people write it: HEVC's 153 is "5.1", H.264's 41 is "4.1", AV1's 13 is "5.1".</summary>
    public static string VideoLevel(string? codec, int level)
    {
        if (level <= 0)
        {
            return "";
        }
        string name = codec?.ToLowerInvariant() ?? "";
        return name.Contains("hevc", StringComparison.Ordinal) || name.Contains("265", StringComparison.Ordinal) ? Level(level / HevcLevelScale)
            : name.Contains("avc", StringComparison.Ordinal) || name.Contains("264", StringComparison.Ordinal) ? Level(level / AvcLevelScale)
            : name.Contains("av1", StringComparison.Ordinal) ? string.Create(CultureInfo.InvariantCulture, $"{2 + (level >> 2)}.{level & 3}")
            : level.ToString(CultureInfo.InvariantCulture);

        static string Level(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture);
    }

    /// <summary>"Dolby Vision Profile 8.1 (HDR10 compatible) · HDR10+", "HDR10", "SDR": a video track's dynamic range.</summary>
    public static string VideoRange(WatchVideoTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        string range = DolbyVision(track) is { Length: > 0 } dolbyVision ? dolbyVision
            : track.VideoRangeType?.Trim() is { Length: > 0 } type ? RangeType(type)
            : track.Hdr10Plus ? "" : track.VideoRange?.Trim() ?? "";
        return !track.Hdr10Plus || range.Contains("HDR10+", StringComparison.Ordinal) ? range
            : range.Length > 0 ? $"{range} · HDR10+" : "HDR10+";
    }

    private static string DolbyVision(WatchVideoTrack track)
    {
        string raw = track.DolbyVision?.Trim() ?? "";
        if (raw.Length == 0 && track.DvProfile <= 0)
        {
            return "";
        }
        string name = raw.Length == 0 ? AppText.Get("web.detail.mediaInfo.dolbyVisionProfile", ("profile", track.DvProfile.ToString(CultureInfo.InvariantCulture)))
            : raw.StartsWith("dolby vision", StringComparison.OrdinalIgnoreCase) ? raw : $"Dolby Vision {raw}";
        List<string> details = [];
        if (CompatibleBase(track.DvBlCompatId) is { } range)
        {
            details.Add(CompatibleWith(range));
        }
        if (track.DvElPresent)
        {
            details.Add("EL");
        }
        // What the scan worked out itself when the file's own Dolby Vision data was missing.
        if (details.Count == 0 && RangeTypeDetail(track.VideoRangeType) is { } detail)
        {
            details.Add(detail);
        }
        return details.Count > 0 ? $"{name} ({string.Join(", ", details)})" : name;
    }

    private static string? CompatibleBase(int compatId) => compatId switch
    {
        1 or 6 => "HDR10",
        2 => "SDR",
        4 => "HLG",
        _ => null,
    };

    private static string? RangeTypeDetail(string? rangeType) => rangeType?.Trim() switch
    {
        "DOVIWithEL" or "DOVIWithELHDR10Plus" => "EL",
        "DOVIWithHDR10" or "DOVIWithHDR10Plus" => CompatibleWith("HDR10"),
        "DOVIWithSDR" => CompatibleWith("SDR"),
        "DOVIWithHLG" => CompatibleWith("HLG"),
        _ => null,
    };

    private static string CompatibleWith(string range) => AppText.Get("web.detail.mediaInfo.rangeCompatible", ("range", range));

    // The scan's names for a range in words; one it does not know stays as the server sent it.
    private static string RangeType(string type) => type switch
    {
        "HDR10Plus" => "HDR10+",
        "DOVI" => "Dolby Vision",
        "DOVIWithEL" => AppText.Get("web.detail.mediaInfo.dolbyVisionWithEl"),
        "DOVIWithELHDR10Plus" => $"{AppText.Get("web.detail.mediaInfo.dolbyVisionWithEl")} · HDR10+",
        "DOVIWithHDR10" => DolbyVisionCompatible("HDR10"),
        "DOVIWithHDR10Plus" => "Dolby Vision · HDR10+",
        "DOVIWithHLG" => DolbyVisionCompatible("HLG"),
        "DOVIWithSDR" => DolbyVisionCompatible("SDR"),
        _ => type,
    };

    private static string DolbyVisionCompatible(string range) => AppText.Get("web.detail.mediaInfo.dolbyVisionCompatible", ("range", range));

    private static string NameOf(FileVersion version, int index) =>
        PrePlayText.QualitySummary(version) is { Length: > 0 } quality ? quality
        : !string.IsNullOrWhiteSpace(version.FileName) ? version.FileName.Trim()
        : AppText.Get("web.detail.versions.numbered", ("number", index + 1));

    private static DetailInfoSection General(FileVersion version) => Section(AppText.Get("web.detail.mediaInfo.section.general"),
        ("web.detail.mediaInfo.row.container", version.Container.ToUpperInvariant()),
        ("web.detail.mediaInfo.row.fileSize", MediaText.FileSize(version.FileSize)),
        ("web.detail.mediaInfo.row.duration", Duration(version.Duration)),
        ("web.detail.mediaInfo.row.overallBitrate", MediaText.Bitrate(version.Bitrate)),
        ("web.detail.mediaInfo.row.edition", version.EditionRaw),
        ("web.detail.mediaInfo.row.added", version.AddedAt is { } added ? DateText.DateTime(added.LocalDateTime, seconds: false, medium: true) : null),
        (FilePathLabel, version.FilePath));

    private static DetailInfoSection Video(WatchVideoTrack track, int index, int count) => Section(
        count > 1 ? AppText.Get("web.detail.mediaInfo.section.videoNumbered", ("number", index + 1)) : AppText.Get("web.detail.mediaInfo.video"),
        ("web.detail.mediaInfo.row.codec", track.Codec?.ToUpperInvariant()),
        ("web.detail.mediaInfo.row.profile", track.Profile),
        ("web.detail.mediaInfo.row.level", VideoLevel(track.Codec, track.Level)),
        ("web.detail.mediaInfo.row.resolution", track is { Width: > 0, Height: > 0 }
            ? string.Create(CultureInfo.InvariantCulture, $"{track.Width}x{track.Height}") : null),
        ("web.detail.mediaInfo.row.aspectRatio", track.AspectRatio),
        ("web.detail.mediaInfo.row.frameRateLabel", string.IsNullOrWhiteSpace(track.FrameRate) ? null
            : AppText.Get("web.detail.mediaInfo.frameRate", ("rate", NumberText.Digits(track.FrameRate.Trim())))),
        ("web.detail.mediaInfo.row.bitrate", MediaText.Bitrate(track.Bitrate)),
        ("web.detail.mediaInfo.row.bitDepthLabel", BitDepth(track.BitDepth)),
        ("web.detail.mediaInfo.row.pixelFormat", track.PixelFormat),
        ("web.detail.mediaInfo.row.chromaSubsampling", ChromaSubsampling(track.PixelFormat)),
        ("web.detail.mediaInfo.row.dynamicRange", VideoRange(track)),
        ("web.detail.mediaInfo.row.colorPrimaries", track.ColorPrimaries),
        ("web.detail.mediaInfo.row.colorTransfer", track.ColorTransfer),
        ("web.detail.mediaInfo.row.colorSpace", track.ColorSpace),
        ("web.detail.mediaInfo.row.referenceFrames", track.ReferenceFrames > 0 ? track.ReferenceFrames.ToString(CultureInfo.InvariantCulture) : null),
        ("web.detail.mediaInfo.row.scan", AppText.Get(track.Interlaced ? "web.detail.mediaInfo.interlaced" : "web.detail.mediaInfo.progressive")));

    private static DetailInfoSection Audio(WatchAudioTrack track, int index, int count) => Section(
        count > 1 ? AppText.Get("web.detail.mediaInfo.section.audioNumbered", ("number", index + 1)) : AppText.Get("web.detail.mediaInfo.audio"),
        ("web.detail.mediaInfo.row.titleLabel", track.Title ?? track.EmbeddedTitle),
        ("web.detail.mediaInfo.row.language", TrackText.LanguageName(track.Language)),
        // The codec alone: whether a title names Atmos is the badge's concern, not the track's facts'.
        ("web.detail.mediaInfo.row.codec", TrackText.AudioCodec(new WatchAudioTrack { Codec = track.Codec })),
        ("web.detail.mediaInfo.row.profile", track.Profile),
        ("web.detail.mediaInfo.row.layout", track.Layout),
        ("web.detail.mediaInfo.row.channels", MediaText.Channels(track.Channels)),
        ("web.detail.mediaInfo.row.bitrate", MediaText.Bitrate(track.Bitrate)),
        ("web.detail.mediaInfo.row.sampleRate", MediaText.SampleRate(track.SampleRate)),
        ("web.detail.mediaInfo.row.bitDepthLabel", BitDepth(track.BitDepth)),
        ("web.detail.mediaInfo.row.defaultLabel", YesIf(track.Default)));

    private static DetailInfoSection Subtitle(WatchSubtitleTrack track, int index, int count) => Section(
        count > 1 ? AppText.Get("web.detail.mediaInfo.section.subtitleNumbered", ("number", index + 1)) : AppText.Get("web.detail.mediaInfo.subtitle"),
        ("web.detail.mediaInfo.row.titleLabel", track.Title ?? track.EmbeddedTitle),
        ("web.detail.mediaInfo.row.language", TrackText.LanguageName(track.Language)),
        ("web.detail.mediaInfo.row.format", track.Codec?.ToUpperInvariant()),
        ("web.detail.mediaInfo.row.source", AppText.Get(track.External ? "web.detail.mediaInfo.external" : "web.detail.mediaInfo.embedded")),
        (FileNameLabel, track.External ? track.FileName : null),
        ("web.detail.mediaInfo.row.resolution", track.Resolution),
        ("web.detail.mediaInfo.row.forcedLabel", YesIf(track.Forced)),
        ("web.detail.mediaInfo.row.defaultLabel", YesIf(track.Default)),
        ("web.detail.mediaInfo.row.hearingImpaired", YesIf(track.HearingImpaired)));

    private static DetailInfoSection Section(string title, params (string Label, string? Value)[] rows) => new(title,
        [.. rows.Where(r => !string.IsNullOrWhiteSpace(r.Value)).Select(r => new DetailInfoRow(AppText.Get(r.Label), r.Value!.Trim(), IsSelectable: r.Label is FilePathLabel or FileNameLabel))]);

    private static string? YesIf(bool flag) => flag ? AppText.Get("web.detail.mediaInfo.yes") : null;

    private static string? BitDepth(int depth) => depth > 0 ? AppText.Get("web.detail.mediaInfo.bitDepth", ("depth", depth)) : null;

    // "2h 49m 12s", "42m 5s", "31s".
    private static string? Duration(long seconds)
    {
        if (seconds <= 0)
        {
            return null;
        }
        var (hours, minutes, rest) = (seconds / 3600, seconds % 3600 / 60, seconds % 60);
        return hours > 0 ? AppText.Get("web.detail.mediaInfo.durationHms", ("hours", hours), ("minutes", minutes), ("seconds", rest))
            : minutes > 0 ? AppText.Get("web.detail.mediaInfo.durationMs", ("minutes", minutes), ("seconds", rest))
            : AppText.Get("web.detail.mediaInfo.durationS", ("seconds", rest));
    }
}
