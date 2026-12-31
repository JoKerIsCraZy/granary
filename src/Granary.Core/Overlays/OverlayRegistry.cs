using System.Globalization;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;

namespace Granary.Core.Overlays;

/// <summary>
/// Where badges stand on a poster: three corners, and a rail in the middle of each side. The top right corner is the
/// watch status's (<c>WatchStatusLook</c>).
/// </summary>
public enum OverlayPosition
{
    TopLeft,
    BottomLeft,
    BottomRight,
    LeftEdge,
    RightEdge,
}

/// <summary>The settings' groups of badges.</summary>
public enum OverlayCategory
{
    /// <summary>"Media Info".</summary>
    Tech,

    /// <summary>"Ratings &amp; Certifications".</summary>
    Ratings,

    /// <summary>"Content Metadata".</summary>
    Metadata,

    /// <summary>"Status &amp; Awards".</summary>
    Ribbons,
}

/// <summary>
/// What a card knows for its badges, as the web's <c>OverlayData</c> (<c>lib/overlays/types.ts</c>): the best file's
/// technical summary, the title's ratings and metadata, and for a watchlist title outside the library its request state.
/// </summary>
public sealed record OverlayData
{
    public string? Resolution { get; init; }

    public string? Hdr { get; init; }

    public string? Audio { get; init; }

    public string? AudioChannels { get; init; }

    public string? VideoCodec { get; init; }

    public string? Container { get; init; }

    public string? AspectRatio { get; init; }

    public string? ReleaseType { get; init; }

    public string? Edition { get; init; }

    public bool MultiAudio { get; init; }

    public bool MultiSub { get; init; }

    public double? RatingImdb { get; init; }

    public double? RatingTmdb { get; init; }

    public double? RatingRtCritic { get; init; }

    public double? RatingRtAudience { get; init; }

    public string? ContentRating { get; init; }

    public int? AdvisoryAge { get; init; }

    public int? Year { get; init; }

    /// <summary>Minutes.</summary>
    public int? Runtime { get; init; }

    public string? OriginalLanguage { get; init; }

    public string? Studio { get; init; }

    public string? Network { get; init; }

    public string? ShowStatus { get; init; }

    /// <summary>What the library has of the title: a series' complete seasons, a season's episodes.</summary>
    public int? AvailabilityHave { get; init; }

    /// <summary>What there is of it: the seasons that have aired, the episodes the season lists.</summary>
    public int? AvailabilityTotal { get; init; }

    /// <summary>The badges administrators made that are on the title (<see cref="CustomBadge"/>).</summary>
    public IReadOnlyList<CatalogItemCustomOverlay> CustomOverlays { get => _customOverlays.Items; init => _customOverlays = new(value); }

    private readonly CustomOverlayList _customOverlays = new([]);

    /// <summary>A watchlist title's request state: "Downloading 43%", "Out Dec 18".</summary>
    public string? RequestStatus { get; init; }

    public string? RequestStatusIcon { get; init; }

    /// <summary>TMDB lost the title as saved: the badge is amber.</summary>
    public bool RequestStatusAttention { get; init; }

    // Compared by what it lists: a title read again unchanged is the same card, which a row keeps as it is.
    private sealed class CustomOverlayList(IReadOnlyList<CatalogItemCustomOverlay> items) : IEquatable<CustomOverlayList>
    {
        public IReadOnlyList<CatalogItemCustomOverlay> Items { get; } = items;

        public bool Equals(CustomOverlayList? other) => other is not null && Items.SequenceEqual(other.Items);

        public override bool Equals(object? obj) => Equals(obj as CustomOverlayList);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            foreach (var item in Items)
            {
                hash.Add(item);
            }
            return hash.ToHashCode();
        }
    }
}

/// <summary>One kind of badge, as the web's registry describes it (<c>lib/overlays/registry</c>).</summary>
/// <param name="IconId">The badge's fixed icon, when it has one (the web's icon ids: <c>monitor</c>, <c>volume</c>, …).</param>
/// <param name="DefaultAccent">The colour a badge starts in, "#f5c518" for IMDb.</param>
/// <param name="IconCapable">Whether the settings offer an icon for it.</param>
/// <param name="IntroducedInManifest">The settings manifest revision that first accepts the id; null for any.</param>
/// <param name="AvailabilityNote">Why the badge may show on few titles yet, under it in the settings.</param>
/// <param name="RatingSource">A rating an administrator can hide: offered only while the server shows it.</param>
/// <param name="GetValueKey">
/// The value as the server names it ("2160p", "DV HDR10"), which a profile's image for that value goes by; null for a badge
/// that takes none.
/// </param>
/// <param name="SourceMark">A rating's source as its badge names it, "IMDb".</param>
/// <param name="GetScore">A rating's score without its source, "7.8".</param>
/// <param name="GetLines">A combined badge's parts, each its own line where one is too long beside the watch status.</param>
/// <param name="ValueSuggestions">The usual values of <see cref="GetValueKey"/>, offered when an image for one is added.</param>
public sealed record OverlayDef(
    string Id,
    OverlayCategory Category,
    string Label,
    string Description,
    OverlayPosition DefaultPosition,
    bool DefaultEnabled,
    Func<OverlayData, string?> GetValue,
    string? IconId = null,
    string? DefaultAccent = null,
    bool IconCapable = false,
    int? IntroducedInManifest = null,
    string? AvailabilityNote = null,
    string? RatingSource = null,
    Func<OverlayData, string?>? GetIcon = null,
    Func<OverlayData, string?>? GetAccent = null,
    Func<OverlayData, string?>? GetValueKey = null,
    Func<string>? SourceMark = null,
    Func<OverlayData, string?>? GetScore = null,
    Func<OverlayData, IReadOnlyList<string>>? GetLines = null,
    IReadOnlyList<string>? ValueSuggestions = null);

/// <summary>Every badge Granary knows, in the web's order; the settings list them so and the corners stack them so.</summary>
public static class OverlayRegistry
{
    /// <summary>The amber of a watchlist title TMDB lost, and of a series or season only partly in the library.</summary>
    public const string AttentionAccent = "#f59e0b";

    /// <summary>The green of a series or season the library has whole.</summary>
    public const string CompleteAccent = "#21c452";

    private static readonly CultureInfo English = CultureInfo.InvariantCulture;

    public static IReadOnlyList<OverlayDef> All { get; } =
    [
        // Media Info
        new("resolution", OverlayCategory.Tech, "Resolution", "Video resolution (4K, 1080p, 720p, etc.)", OverlayPosition.TopLeft, true,
            d => PrettyResolution(d.Resolution), IconId: "monitor", IconCapable: true, GetValueKey: d => Blank(d.Resolution),
            ValueSuggestions: ["2160p", "1080p", "720p", "480p"]),
        new("hdr", OverlayCategory.Tech, "HDR / Dolby Vision", "Dynamic range format (HDR10, DV, HLG)", OverlayPosition.TopLeft, true,
            d => Blank(d.Hdr), IconCapable: true, GetIcon: d => HdrIcon(d.Hdr), GetValueKey: d => Blank(d.Hdr),
            ValueSuggestions: ["DV", "DV HDR10", "DV HDR10+", "HDR10", "HDR10+", "HLG", "HDR"]),
        new("resolution_hdr", OverlayCategory.Tech, "Resolution + HDR (combined)",
            "Single badge combining resolution and dynamic range (e.g. \"4K DV\", \"1080p HDR\")", OverlayPosition.TopLeft, false,
            d => Joined(ResolutionHdrLines(d)), IconCapable: true, GetIcon: DolbyVisionIcon,
            GetValueKey: d => string.IsNullOrEmpty(d.Resolution) ? null : Joined([d.Resolution, d.Hdr]), GetLines: ResolutionHdrLines),
        new("resolution_hdr_audio", OverlayCategory.Tech, "Resolution + HDR + Audio (combined)",
            "Single badge combining resolution, dynamic range and audio codec (e.g. \"4K DV Atmos\", \"1080p TrueHD\")", OverlayPosition.TopLeft, false,
            d => Joined(ResolutionHdrAudioLines(d)), IconCapable: true, IntroducedInManifest: 26, GetIcon: DolbyVisionIcon,
            GetValueKey: d => Joined([d.Resolution, d.Hdr, d.Audio]), GetLines: ResolutionHdrAudioLines),
        new("audio", OverlayCategory.Tech, "Audio Codec", "Audio codec (Atmos, DTS-HD, TrueHD, etc.)", OverlayPosition.TopLeft, true,
            d => Blank(d.Audio), IconCapable: true, GetIcon: d => AudioIcon(d.Audio), GetValueKey: d => Blank(d.Audio),
            ValueSuggestions: ["Atmos", "TrueHD", "DTS-HD", "DTS", "EAC3", "AC3", "AAC", "FLAC"]),
        new("audio_channels", OverlayCategory.Tech, "Audio Channels", "Channel layout (Stereo, 5.1, 7.1)", OverlayPosition.TopLeft, false,
            d => Blank(d.AudioChannels), IconId: "volume", IconCapable: true, GetValueKey: d => Blank(d.AudioChannels)),
        new("video_codec", OverlayCategory.Tech, "Video Codec", "Video codec (H.264, H.265, AV1)", OverlayPosition.TopLeft, false,
            d => Blank(d.VideoCodec), IconId: "film", IconCapable: true, GetIcon: d => VideoCodecIcon(d.VideoCodec),
            GetValueKey: d => Blank(d.VideoCodec), ValueSuggestions: ["H.265", "H.264", "AV1", "VP9"]),
        new("container", OverlayCategory.Tech, "Container", "File container (MKV, MP4, etc.)", OverlayPosition.BottomLeft, false,
            d => Blank(d.Container), GetValueKey: d => Blank(d.Container)),
        new("aspect_ratio", OverlayCategory.Tech, "Aspect Ratio", "Display aspect ratio (16:9, 2.39:1, etc.)", OverlayPosition.BottomRight, false,
            d => Blank(d.AspectRatio), IconId: "layout", IconCapable: true, GetValueKey: d => Blank(d.AspectRatio)),
        new("release_type", OverlayCategory.Tech, "Release Type", "Source format (REMUX, BluRay, WEB-DL, etc.)", OverlayPosition.BottomLeft, true,
            d => Blank(d.ReleaseType), GetValueKey: d => Blank(d.ReleaseType),
            ValueSuggestions: ["REMUX", "BluRay", "WEB-DL", "WEBRip", "HDTV", "DVD"]),
        new("edition", OverlayCategory.Tech, "Edition", "Edition label from the best available media version", OverlayPosition.BottomLeft, false,
            d => Blank(d.Edition), GetValueKey: d => Blank(d.Edition)),
        new("multi_audio", OverlayCategory.Tech, "Multi-Audio", "Shown when the file has audio in 2+ languages", OverlayPosition.BottomRight, false,
            d => d.MultiAudio ? AppText.Get("web.settings.overlays.badge.multiAudio.value") : null, IconId: "languages", IconCapable: true),
        new("multi_sub", OverlayCategory.Tech, "Subtitles Available", "Shown when the file has any subtitle track", OverlayPosition.BottomRight, false,
            d => d.MultiSub ? AppText.Get("web.settings.overlays.badge.multiSub.value") : null, IconId: "subtitles", IconCapable: true),

        // Ratings & Certifications
        Rating("rating_imdb", "IMDb Rating", "IMDb score out of 10", "#f5c518", () => "IMDb", d => OutOfTen(d.RatingImdb)),
        Rating("rating_tmdb", "TMDB Rating", "TMDB score out of 10", "#01b4e4", () => "TMDB", d => OutOfTen(d.RatingTmdb)),
        Rating("rating_rt", "RT Critics", "Rotten Tomatoes critic score, when an administrator shows it", "#fa320a", () => "RT",
            d => Percent(d.RatingRtCritic), "rt_critic"),
        Rating("rating_rt_audience", "RT Audience", "Rotten Tomatoes audience score, when an administrator shows it", "#fa6400",
            () => AppText.Get("web.item.card.rtAudience"), d => Percent(d.RatingRtAudience), "rt_audience"),
        new("content_rating", OverlayCategory.Ratings, "Age Rating", "Content rating (PG-13, TV-MA, R, etc.)", OverlayPosition.BottomRight, false,
            d => Blank(d.ContentRating), IconId: "shield", IconCapable: true, GetValueKey: d => Blank(d.ContentRating)),
        new("advisory_age", OverlayCategory.Ratings, "Advisory Age", "Recommended minimum viewer age, such as Common Sense Media's 13+",
            OverlayPosition.BottomRight, false, d => d.AdvisoryAge is int age and > 0 ? AppText.Get("web.detail.badges.advisory", ("age", age)) : null,
            IconId: "users", IconCapable: true, IntroducedInManifest: 13),

        // Content Metadata
        new("year", OverlayCategory.Metadata, "Year", "Release year", OverlayPosition.BottomLeft, false,
            d => d.Year is int year and > 0 ? year.ToString(English) : null),
        new("runtime", OverlayCategory.Metadata, "Runtime", "Item runtime in hours and minutes", OverlayPosition.BottomLeft, false,
            d => Runtime(d.Runtime), IconId: "clock", IconCapable: true),
        new("original_language", OverlayCategory.Metadata, "Language", "Original language of the content", OverlayPosition.BottomLeft, false,
            d => LanguageName(d.OriginalLanguage), IconId: "globe", IconCapable: true, GetValueKey: d => Blank(d.OriginalLanguage)),
        new("studio", OverlayCategory.Metadata, "Studio", "Primary production studio (movies)", OverlayPosition.BottomRight, false,
            d => Blank(d.Studio), IconId: "building", IconCapable: true, GetValueKey: d => Blank(d.Studio)),
        new("network", OverlayCategory.Metadata, "Network", "Primary network (series)", OverlayPosition.BottomRight, false,
            d => Blank(d.Network), IconId: "tv", IconCapable: true, GetValueKey: d => Blank(d.Network)),

        // Status & Awards
        new("show_status", OverlayCategory.Ribbons, "Show Status", "Series lifecycle: Returning, Ended, Cancelled", OverlayPosition.RightEdge, false,
            d => ShowStatus(d.ShowStatus), IconId: "tv", IconCapable: true,
            AvailabilityNote: "Populated by metadata plugins (TMDB/TVDB updates pending)", GetValueKey: d => ShowStatusKey(d.ShowStatus),
            ValueSuggestions: ["Returning", "Ended", "Cancelled", "Upcoming"]),
        new("request_status", OverlayCategory.Ribbons, "Request Status",
            "Where a watchlist title the library doesn't have yet stands: downloading, release date, awaiting approval",
            OverlayPosition.TopLeft, true, d => Blank(d.RequestStatus), IconCapable: true, IntroducedInManifest: 15,
            GetIcon: d => d.RequestStatusIcon, GetAccent: d => d.RequestStatusAttention ? AttentionAccent : null),
        new("availability", OverlayCategory.Ribbons, "Availability", "Complete seasons on a series, or episodes in the library on a season",
            OverlayPosition.TopLeft, false, Availability, IconCapable: true, IntroducedInManifest: 29,
            GetIcon: d => IsComplete(d) == true ? "check" : null,
            GetAccent: d => IsComplete(d) is { } complete ? complete ? CompleteAccent : AttentionAccent : null),
    ];

    /// <summary>
    /// Ids the settings contract accepts that no field backs yet: neither shown nor edited, but kept through a save, so
    /// another client's choice for them survives (the web's passthrough ids).
    /// </summary>
    public static IReadOnlyList<string> PassthroughIds { get; } = ["imdb_top_250", "rt_certified_fresh"];

    private static readonly Dictionary<string, OverlayDef> ById = All.ToDictionary(def => def.Id, StringComparer.Ordinal);

    public static OverlayDef? Find(string id) => ById.GetValueOrDefault(id);

    public static bool IsKnown(string id) => ById.ContainsKey(id) || PassthroughIds.Contains(id);

    /// <summary>"4K" for 2160p, UHD and 4K; "8K"; "1080p" as it is; anything else upper-cased. The badge upper-cases it all.</summary>
    public static string? PrettyResolution(string? value)
    {
        string v = value?.Trim().ToLowerInvariant() ?? "";
        return v switch
        {
            "" => null,
            "2160p" or "4k" or "uhd" => "4K",
            "4320p" or "8k" => "8K",
            _ when v.Length > 1 && v[^1] == 'p' && v[..^1].All(char.IsAsciiDigit) => v,
            _ => value!.ToUpperInvariant(),
        };
    }

    /// <summary>Any Dolby Vision is "DV", any other HDR "HDR".</summary>
    public static string? CompactHdrSuffix(string? value) =>
        string.IsNullOrEmpty(value) ? null : value.Contains("DV", StringComparison.Ordinal) ? "DV" : "HDR";

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    // The parts there are, one space between them; null for none.
    private static string? Joined(IEnumerable<string?> parts) =>
        string.Join(" ", parts.Where(part => !string.IsNullOrEmpty(part))) is { Length: > 0 } text ? text : null;

    // "4K" and "DV", "1080p" alone; nothing without a resolution.
    private static IReadOnlyList<string> ResolutionHdrLines(OverlayData data) =>
        PrettyResolution(data.Resolution) is { } resolution ? CompactHdrSuffix(data.Hdr) is { } hdr ? [resolution, hdr] : [resolution] : [];

    // "4K DV" and "Atmos", with what the file has of them; without audio the resolution and the range are a part each.
    private static IReadOnlyList<string> ResolutionHdrAudioLines(OverlayData data)
    {
        string?[] video = [PrettyResolution(data.Resolution), CompactHdrSuffix(data.Hdr)];
        return Blank(data.Audio) is not { } audio ? [.. video.OfType<string>()] : Joined(video) is { } line ? [line, audio] : [audio];
    }

    // Beside a combined label only the Dolby Vision mark says something new; a word such as HDR10 would repeat the label's.
    private static string? DolbyVisionIcon(OverlayData data) => data.Hdr?.Contains("DV", StringComparison.Ordinal) == true ? "dolby-vision" : null;

    private static string? HdrIcon(string? value) => value switch
    {
        null or "" => null,
        _ when value.Contains("DV", StringComparison.Ordinal) => "dolby-vision",
        "HDR10" => "hdr10",
        "HDR" => "hdr",
        _ => null,
    };

    private static string? AudioIcon(string? value) => string.IsNullOrEmpty(value) ? null
        : value.Equals("atmos", StringComparison.OrdinalIgnoreCase) ? "atmos" : "volume";

    private static string? VideoCodecIcon(string? value) => string.IsNullOrEmpty(value) ? null : value == "AV1" ? "av1" : "film";

    /// <summary>
    /// A score out of 10 with one decimal place, "7.5", as the web's <c>formatOutOfTen</c>: halves round away from zero, as
    /// the server's own <c>display</c> does, so a card never reads differently from its title's page.
    /// </summary>
    public static string OutOfTen(double score) => (Math.Round(score * 10, MidpointRounding.AwayFromZero) / 10).ToString("0.0", English);

    private static string? OutOfTen(double? value) => value is { } score ? OutOfTen(score) : null;

    private static string? Percent(double? value) => value is { } score ? $"{Math.Round(score, MidpointRounding.AwayFromZero).ToString(English)}%" : null;

    // "IMDb 7.5", "RT 92%": a score never stands without its source.
    private static OverlayDef Rating(string id, string label, string description, string accent, Func<string> mark, Func<OverlayData, string?> score,
        string? source = null) =>
        new(id, OverlayCategory.Ratings, label, description, OverlayPosition.LeftEdge, false,
            data => score(data) is { } value ? $"{mark()} {value}" : null,
            DefaultAccent: accent, RatingSource: source, SourceMark: mark, GetScore: score);

    // Whether the library has the series or season whole; null where the server does not say.
    private static bool? IsComplete(OverlayData data) =>
        data is { AvailabilityHave: int have, AvailabilityTotal: int total and > 0 } ? have >= total : null;

    private static string? Availability(OverlayData data) => IsComplete(data) switch
    {
        true => AppText.Get("web.settings.overlays.badge.availability.value.complete"),
        false => AppText.Get("web.settings.overlays.badge.availability.value.fraction", ("have", data.AvailabilityHave ?? 0),
            ("total", data.AvailabilityTotal ?? 0)),
        _ => null,
    };

    private static string? Runtime(int? minutes) => minutes is int m and > 0
        ? m >= 60 ? $"{m / 60}h {m % 60}m" : $"{m}m"
        : null;

    // The language's English name, as the web's Intl.DisplayNames gives it ("en" → "English"); the code when unknown.
    private static string? LanguageName(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }
        try
        {
            var culture = CultureInfo.GetCultureInfo(code.Trim());
            return culture.EnglishName.Split(" (")[0] is { Length: > 0 } name && !culture.EnglishName.StartsWith("Unknown", StringComparison.Ordinal)
                ? name
                : code;
        }
        catch (CultureNotFoundException)
        {
            return code;
        }
    }

    // A status Silo knows in the language on screen, any other as the server sent it.
    private static string? ShowStatus(string? value) => ShowStatusKey(value) switch
    {
        "Returning" => AppText.Get("web.settings.overlays.badge.showStatus.value.returning"),
        "Ended" => AppText.Get("web.settings.overlays.badge.showStatus.value.ended"),
        "Cancelled" => AppText.Get("web.settings.overlays.badge.showStatus.value.cancelled"),
        "Upcoming" => AppText.Get("web.settings.overlays.badge.showStatus.value.upcoming"),
        var other => other,
    };

    private static string? ShowStatusKey(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" => null,
        "returning" or "returning series" or "continuing" or "in_production" or "in production" => "Returning",
        "ended" => "Ended",
        "cancelled" or "canceled" => "Cancelled",
        "upcoming" or "planned" => "Upcoming",
        _ => value,
    };
}
