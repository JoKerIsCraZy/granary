using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.LiveTv;

/// <summary><c>GET /api/v2/tv/capabilities</c>: whether the profile has Live TV, and which kinds of channel it may watch.</summary>
/// <param name="State"><c>available</c>, <c>disabled</c>, <c>not_configured</c> or <c>unsupported</c>.</param>
/// <param name="SupportedModes"><c>scheduled</c> (a channel made of the library's titles) and <c>live</c> (a stream).</param>
/// <param name="TimeshiftWindowSeconds">How far back a live channel may be rewound at most.</param>
/// <param name="HomeRows">The profile may have On Now rows on Home.</param>
public sealed record TvCapabilities(
    string State,
    bool Allowed,
    IReadOnlyList<string>? SupportedModes = null,
    int TimeshiftWindowSeconds = 0,
    bool HomeRows = false,
    int? LiveBufferDefaultSeconds = null,
    bool? LiveDirect = null,
    bool LiveHevc = false,
    bool LiveStallReports = false,
    bool? LiveQuickStart = null,
    string? Revision = null)
{
    public bool IsAvailable => State == "available" && Allowed;

    /// <summary>The profile has live channels, not only scheduled ones.</summary>
    public bool HasLiveChannels => SupportedModes?.Contains("live") == true;
}

/// <summary>A channel as the profile's lineup lists it.</summary>
/// <param name="Mode"><c>scheduled</c> or <c>live</c>.</param>
/// <param name="Color">One of <see cref="TvChannelColors"/>' names; null without one.</param>
/// <param name="LogoTone">The art of a logo without a ground of its own: <c>light</c> or <c>dark</c>.</param>
/// <param name="OnScreenLogoUrl">The image <paramref name="OnScreenLogo"/> draws over the picture.</param>
/// <param name="OnScreenLogo">How the player draws the channel's logo over its picture; null for none, as on every live channel.</param>
/// <param name="Unplayable">Why nobody can play the channel now (<c>unsupported</c>); null while it plays.</param>
/// <param name="Listed">False for a channel only collections the profile hid hold: it plays, and no list has it.</param>
/// <param name="Matched">What a search found the channel by.</param>
public sealed record TvChannel(
    string Id,
    string Name,
    string Mode,
    bool Favorite,
    bool Listed = true,
    string? Number = null,
    string? Callsign = null,
    IReadOnlyList<string>? Tags = null,
    string? ContentRating = null,
    string? Group = null,
    string? Color = null,
    string? LogoUrl = null,
    string? LogoTone = null,
    string? OnScreenLogoUrl = null,
    TvOnScreenLogo? OnScreenLogo = null,
    string? Unplayable = null,
    TvSearchMatch? Matched = null)
{
    public bool IsLive => Mode == "live";
}

/// <summary>How a scheduled channel's logo stands over its picture. The player draws it: it is never in the stream.</summary>
/// <param name="Corner"><c>top_left</c>, <c>top_right</c>, <c>bottom_left</c> or <c>bottom_right</c>, never mirrored.</param>
/// <param name="Anchor">What the corner is of: the <c>picture</c> without its bars, or the <c>screen</c>.</param>
/// <param name="Style"><c>color</c>, or <c>white</c> for its shape alone.</param>
/// <param name="WidthPercent">Its width, and with the margins a part of the width of what <paramref name="Anchor"/> names.</param>
/// <param name="EverySeconds">It comes up this often in the program, for <paramref name="ShowSeconds"/>; 0 keeps it up.</param>
/// <param name="AvoidCredits">It stays off in the file's marked parts.</param>
/// <param name="ShowOnTune">It also comes up once as the viewer comes to the channel.</param>
public sealed record TvOnScreenLogo(
    bool Enabled,
    string Corner,
    string Anchor,
    string Style,
    int WidthPercent,
    int MarginXPercent,
    int MarginYPercent,
    int OpacityPercent,
    int EverySeconds,
    int ShowSeconds,
    bool AvoidCredits,
    bool ShowOnTune);

/// <summary>Why a search lists a channel.</summary>
/// <param name="By"><c>channel</c> (its name or number), <c>program</c> (what is on now) or <c>upcoming</c> (a later program).</param>
public sealed record TvSearchMatch(
    string By,
    string? ProgramId = null,
    string? ProgramTitle = null,
    DateTimeOffset? ProgramStartAt = null,
    DateTimeOffset? ProgramEndAt = null);

/// <summary>A program on a channel. A scheduled channel's comes from the library, a live one's from its guide.</summary>
/// <param name="Listing"><c>none</c> for a live channel's time its guide says nothing of.</param>
/// <param name="Kind">One of <see cref="TvProgramKinds.All"/>; null when the server cannot tell.</param>
/// <param name="ImageUrl">The guide's own picture; it takes the width drawn as <c>w</c> (<see cref="TvPictures"/>).</param>
/// <param name="Description">What it is about, and <paramref name="Credits"/> who is in it: only in the program's own read.</param>
public sealed record TvProgram(
    string Id,
    string ChannelId,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    string Title,
    string? Subtitle = null,
    int? SeasonNumber = null,
    int? EpisodeNumber = null,
    IReadOnlyList<string>? Categories = null,
    string? Rating = null,
    bool IsLive = false,
    bool IsNew = false,
    bool? IsPremiere = null,
    string? Kind = null,
    int? Year = null,
    string? StarRating = null,
    string? ImageUrl = null,
    string? Listing = null,
    string? MediaItemId = null,
    string? Description = null,
    IReadOnlyList<TvProgramCredit>? Credits = null)
{
    /// <summary>Time of a live channel that its guide has no listing for: it has no title to show.</summary>
    public bool IsUnlisted => Listing == "none";
}

/// <param name="Role">director, actor, writer, adapter, producer, composer, editor, presenter, commentator or guest.</param>
public sealed record TvProgramCredit(string Role, string Name);

/// <summary>The library's title behind a program, in the profile's metadata language.</summary>
/// <param name="Type"><c>movie</c> or <c>episode</c>.</param>
/// <param name="Year">The movie's year, or the year the series began.</param>
/// <param name="Runtime">Minutes.</param>
/// <param name="Overview">Cut by the server to about 280 characters.</param>
public sealed record TvProgramSummary(
    string MediaItemId,
    string Type,
    string Title,
    IReadOnlyList<string>? Genres = null,
    string? SeriesId = null,
    string? SeriesTitle = null,
    int? SeasonNumber = null,
    int? EpisodeNumber = null,
    int? Year = null,
    int? Runtime = null,
    string? ContentRating = null,
    string? Overview = null,
    string? BackdropUrl = null,
    string? BackdropThumbhash = null,
    string? PosterUrl = null,
    string? PosterThumbhash = null,
    string? LogoUrl = null);

/// <summary>A program with what the library knows of it.</summary>
public sealed record TvSlot(TvProgram Program, TvProgramSummary? Summary = null);

/// <summary>What a channel shows at the moment of the read.</summary>
/// <param name="Now">Null between programs, and when the profile may not play what is on.</param>
/// <param name="Upcoming">What follows, only when the read asked for it; else <paramref name="Next"/> alone.</param>
public sealed record TvOnNowItem(TvChannel Channel, TvSlot? Now = null, string? Reason = null, TvSlot? Next = null, IReadOnlyList<TvSlot>? Upcoming = null);

/// <summary>Where a page of channels stands in its list.</summary>
public sealed record TvListPosition(int Offset, int Total, string? PreviousCursor = null);

/// <param name="ServerTime">The server's clock as it answered (<c>LiveTvClock</c>).</param>
/// <param name="LineupRevision">Another one means the profile's channels changed.</param>
/// <param name="SearchPartial">The search index is still being built: more may be found in a moment.</param>
public sealed record TvOnNowPage(
    IReadOnlyList<TvOnNowItem> Items,
    DateTimeOffset ServerTime,
    PageInfo? Page = null,
    string? LineupRevision = null,
    TvListPosition? Position = null,
    string? SearchRevision = null,
    bool? SearchPartial = null);

/// <summary><c>GET /api/v2/tv/home-rows</c>: a row of the profile's Home with what channels have on now.</summary>
/// <param name="Source"><c>favorites</c>, <c>collection</c> or <c>group</c>: which channels it shows.</param>
/// <param name="ItemLimit">How many cards it shows at most.</param>
/// <param name="Title">Null for the row's usual name.</param>
/// <param name="After">The Home section it stands right after; null at the top.</param>
public sealed record TvHomeRow(string Id, string Source, int ItemLimit, string? Title = null, string? CollectionId = null, string? Group = null,
    string? After = null)
{
    /// <summary>The channels it shows.</summary>
    public TvFilter Filter => Source switch
    {
        "collection" => new TvFilter(CollectionId: CollectionId),
        "group" => new TvFilter(Group: Group),
        _ => new TvFilter(FavoritesOnly: true),
    };
}

public sealed record TvHomeRowList(IReadOnlyList<TvHomeRow> Items);

public sealed record TvChannelPage(
    IReadOnlyList<TvChannel> Items,
    PageInfo? Page = null,
    string? LineupRevision = null,
    TvListPosition? Position = null,
    string? SearchRevision = null,
    bool? SearchPartial = null);

/// <summary>Channels with what they show over a stretch of time (<c>GET /api/v2/tv/guide</c>).</summary>
/// <param name="Items">The page's channels, each with cells that tile the page's time.</param>
/// <param name="End">Where every row of this page ends: earlier than asked for when one channel alone would be too much for an answer.</param>
/// <param name="Summaries">What the library knows of the programs, by <see cref="TvProgram.MediaItemId"/>.</param>
public sealed record TvGuidePage(
    IReadOnlyList<TvGuideRow> Items,
    DateTimeOffset Start,
    DateTimeOffset End,
    DateTimeOffset ServerTime,
    PageInfo? Page = null,
    string? LineupRevision = null,
    TvListPosition? Position = null,
    string? SearchRevision = null,
    bool? SearchPartial = null,
    IReadOnlyDictionary<string, TvProgramSummary>? Summaries = null);

public sealed record TvGuideRow(TvChannel Channel, IReadOnlyList<TvGuideCell> Cells);

/// <summary>A part of a channel's time, cut to the time asked for.</summary>
/// <param name="Status"><c>program</c>, <c>block</c> or <c>unavailable</c>; one not known here counts as unavailable.</param>
public sealed record TvGuideCell(DateTimeOffset StartAt, DateTimeOffset EndAt, string Status, TvProgram? Program = null, TvGuideBlock? Block = null);

/// <summary>A run of short programs the guide shows as one entry: when it starts and ends, and how many it holds.</summary>
public sealed record TvGuideBlock(DateTimeOffset StartAt, DateTimeOffset EndAt, int ProgramCount);

/// <summary>An administrator's set of channels the profile is offered.</summary>
/// <param name="Hidden">The profile hid it from its lists; it is listed only when asked for.</param>
public sealed record TvCollection(string Id, string Name, int ChannelCount, bool Hidden = false, IReadOnlyList<string>? ChannelIds = null);

/// <param name="UncollectedCount">How many listed channels no collection shown holds.</param>
public sealed record TvCollectionList(IReadOnlyList<TvCollection> Items, int UncollectedCount = 0, string? LineupRevision = null);

/// <summary>A source's own name for a set of its channels ("News"), with how many of the profile's are in it.</summary>
public sealed record TvGroup(string Name, int ChannelCount);

public sealed record TvGroupPage(IReadOnlyList<TvGroup> Items, PageInfo? Page = null, string? LineupRevision = null);

/// <summary>Which channels a Live TV list holds; every part given narrows it further.</summary>
/// <param name="Kind">Only channels with a program of this kind on now (<see cref="TvProgramKinds"/>).</param>
/// <param name="Search">What the viewer typed, up to <see cref="LiveTvApi.MaxSearch"/> characters.</param>
/// <param name="Uncollected">The channels no collection shown holds: On Now only.</param>
public sealed record TvFilter(
    string? CollectionId = null,
    bool FavoritesOnly = false,
    string? Group = null,
    string? Kind = null,
    string? Search = null,
    bool Uncollected = false)
{
    /// <summary>Every channel of the profile's lineup.</summary>
    public static TvFilter All { get; } = new();
}

/// <summary>Where a list of channels is opened: its start, unless one of these says otherwise.</summary>
/// <param name="Around">With this channel near the middle of the page.</param>
/// <param name="FromNumber">At the first channel with this number or a later one; only in the whole lineup.</param>
/// <param name="Offset">At this place, from 0.</param>
public readonly record struct TvListPlace(string? Around = null, string? FromNumber = null, int Offset = 0);

/// <summary>What a program is, for the guide's colors and the page's type filter, in the web's order (its <c>lib/tv/programKind.ts</c>).</summary>
public static class TvProgramKinds
{
    public static IReadOnlyList<string> All { get; } = ["movie", "series", "sports", "news", "kids", "music", "documentary", "shopping"];

    /// <summary>The kind when it is one this build knows, else null.</summary>
    public static string? Known(string? kind) => kind is not null && All.Contains(kind, StringComparer.Ordinal) ? kind : null;
}
