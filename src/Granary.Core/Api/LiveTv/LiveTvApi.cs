using System.Globalization;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;

namespace Granary.Core.Api.LiveTv;

/// <summary>
/// Live TV for the acting profile (docs/api-contract.md, 7.21; silo-server <c>docs/tv-api.md</c>): its channels, what they
/// show now, and its marks on them. Every read but the capability answers 409 <c>capability_disabled</c> while the server's
/// TV is off.
/// </summary>
public sealed class LiveTvApi(SiloHttp http)
{
    /// <summary>The largest page of channels with what is on now.</summary>
    public const int MaxOnNowPage = 100;

    /// <summary>The largest page of channels without their programs.</summary>
    public const int MaxChannelPage = 500;

    /// <summary>The largest page of channels with their programs over a stretch of time.</summary>
    public const int MaxGuidePage = 50;

    /// <summary>The longest stretch one read of the guide spans.</summary>
    public static readonly TimeSpan MaxGuideSpan = TimeSpan.FromHours(6);

    /// <summary>The largest page of groups.</summary>
    public const int MaxGroupPage = 1000;

    /// <summary>The longest search the server takes.</summary>
    public const int MaxSearch = 200;

    /// <summary>How many programs after the one on now a channel's own read lists at most.</summary>
    public const int MaxUpcoming = 5;

    public Task<TvCapabilities> GetCapabilitiesAsync(Uri server, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, "api/v2/tv/capabilities", SiloAuth.Profile, LiveTvJsonContext.Default.TvCapabilities, cancellationToken);

    /// <summary>The profile's On Now rows on Home, in their order; only where the capabilities name <c>home_rows</c>.</summary>
    public Task<TvHomeRowList> ListHomeRowsAsync(Uri server, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, "api/v2/tv/home-rows", SiloAuth.Profile, LiveTvJsonContext.Default.TvHomeRowList, cancellationToken);

    /// <summary>What the channels of <paramref name="filter"/> show now, from the <paramref name="offset"/>th on.</summary>
    /// <param name="images">The widths the pictures are drawn at.</param>
    public Task<TvOnNowPage> ListOnNowAsync(Uri server, TvFilter filter, int offset, int limit, ImageParameters images,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        CheckLimit(limit, MaxOnNowPage);
        string query = Filtered(filter)
            .AddFlag("uncollected", filter.Uncollected)
            .Add("offset", offset > 0 ? offset : null)
            .Add("limit", limit)
            .Add(images)
            .ToString();
        return http.GetAsync(server, "api/v2/tv/on-now" + query, SiloAuth.Profile, LiveTvJsonContext.Default.TvOnNowPage, cancellationToken);
    }

    /// <summary>As <see cref="ListOnNowAsync"/>, opened at <paramref name="place"/>. 404 when the list has not got the channel named.</summary>
    public Task<TvOnNowPage> OpenOnNowAsync(Uri server, TvFilter filter, TvListPlace place, int limit, ImageParameters images,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegative(place.Offset);
        CheckLimit(limit, MaxOnNowPage);
        string query = Filtered(filter)
            .AddFlag("uncollected", filter.Uncollected)
            .Add("around", place.Around)
            .Add("from_number", place.FromNumber)
            .Add("offset", place.Offset > 0 ? place.Offset : null)
            .Add("limit", limit)
            .Add(images)
            .ToString();
        return http.GetAsync(server, "api/v2/tv/on-now" + query, SiloAuth.Profile, LiveTvJsonContext.Default.TvOnNowPage, cancellationToken);
    }

    /// <summary>What one channel shows now and the programs that follow; also for a channel no list has. 404 outside the profile's lineup.</summary>
    public Task<TvOnNowPage> GetChannelOnNowAsync(Uri server, string channelId, ImageParameters images, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        string query = new QueryBuilder().Add("channel_id", channelId).Add("upcoming", MaxUpcoming).Add("limit", 1).Add(images).ToString();
        return http.GetAsync(server, "api/v2/tv/on-now" + query, SiloAuth.Profile, LiveTvJsonContext.Default.TvOnNowPage, cancellationToken);
    }

    /// <summary>A page of channels without their programs. With a limit of 1 its position says how many channels the filter has.</summary>
    public Task<TvChannelPage> ListChannelsAsync(Uri server, TvFilter filter, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        CheckLimit(limit, MaxChannelPage);
        return ReadChannelsAsync(server, Filtered(filter).Add("limit", limit), cancellationToken);
    }

    /// <summary>
    /// The channels around <paramref name="channelId"/> in the profile's lineup, <paramref name="limit"/> in all, with their place
    /// in the whole. 404 when no list has the channel.
    /// </summary>
    public Task<TvChannelPage> ListChannelsAroundAsync(Uri server, string channelId, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        CheckLimit(limit, MaxChannelPage);
        return ReadChannelsAsync(server, new QueryBuilder().Add("around", channelId).Add("limit", limit), cancellationToken);
    }

    /// <summary>As <see cref="ListChannelsAroundAsync(Uri, string, int, CancellationToken)"/>, in the list <paramref name="filter"/> makes: 404 when that has not got the channel.</summary>
    public Task<TvChannelPage> ListChannelsAroundAsync(Uri server, TvFilter filter, string channelId, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        CheckLimit(limit, MaxChannelPage);
        return ReadChannelsAsync(server, Filtered(filter).Add("around", channelId).Add("limit", limit), cancellationToken);
    }

    /// <summary>
    /// What the channels of <paramref name="filter"/> show from <paramref name="start"/> to <paramref name="end"/>, at most
    /// <see cref="MaxGuideSpan"/> apart, from the <paramref name="offset"/>th channel on or where <paramref name="cursor"/> goes
    /// on. A large answer comes short: fewer channels, with a cursor for the rest, or less time (<see cref="TvGuidePage.End"/>).
    /// </summary>
    public Task<TvGuidePage> ListGuideAsync(Uri server, TvFilter filter, DateTimeOffset start, DateTimeOffset end, int offset, string? cursor, int limit,
        ImageParameters images, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        CheckLimit(limit, MaxGuidePage);
        string query = Filtered(filter)
            .Add("start", Instant(start))
            .Add("end", Instant(end))
            .Add("cursor", cursor)
            .Add("offset", cursor is null && offset > 0 ? offset : null)
            .Add("limit", limit)
            .Add("include", "summary")
            .Add(images)
            .ToString();
        return http.GetAsync(server, "api/v2/tv/guide" + query, SiloAuth.Profile, LiveTvJsonContext.Default.TvGuidePage, cancellationToken);
    }

    /// <summary>A page of the whole lineup from its <paramref name="offset"/>th channel on.</summary>
    public Task<TvChannelPage> ListChannelsAtAsync(Uri server, int offset, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        CheckLimit(limit, MaxChannelPage);
        return ReadChannelsAsync(server, new QueryBuilder().Add("offset", offset > 0 ? offset : null).Add("limit", limit), cancellationToken);
    }

    /// <summary>The collections the profile is offered, those it hid only with <paramref name="includeHidden"/>.</summary>
    public Task<TvCollectionList> ListCollectionsAsync(Uri server, bool includeHidden = false, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, "api/v2/tv/collections" + new QueryBuilder().AddFlag("include_hidden", includeHidden), SiloAuth.Profile,
            LiveTvJsonContext.Default.TvCollectionList, cancellationToken);

    public Task<TvGroupPage> ListGroupsAsync(Uri server, string? cursor = null, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, "api/v2/tv/groups" + new QueryBuilder().Add("limit", MaxGroupPage).Add("cursor", cursor), SiloAuth.Profile,
            LiveTvJsonContext.Default.TvGroupPage, cancellationToken);

    /// <summary>One program with its description and credits; 404 for one that is gone, or that the profile may not see.</summary>
    public Task<TvProgram> GetProgramAsync(Uri server, string programId, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, "api/v2/tv/programs/" + SiloHttp.PathSegment(programId, nameof(programId)), SiloAuth.Profile,
            LiveTvJsonContext.Default.TvProgram, cancellationToken);

    /// <summary>Marks a channel as <paramref name="profileId"/>'s favorite, or takes the mark off; unsent once another profile acts.</summary>
    public Task SetFavoriteAsync(Uri server, string channelId, bool favorite, string profileId, CancellationToken cancellationToken = default) =>
        http.SendAsProfileAsync(favorite ? HttpMethod.Put : HttpMethod.Delete, server,
            "api/v2/tv/favorites/" + SiloHttp.PathSegment(channelId, nameof(channelId)), profileId, cancellationToken);

    /// <summary>Hides a collection from <paramref name="profileId"/>'s lists, or shows it again; what it may watch stays the same.</summary>
    public Task SetCollectionHiddenAsync(Uri server, string collectionId, bool hidden, string profileId, CancellationToken cancellationToken = default) =>
        http.SendAsProfileAsync(hidden ? HttpMethod.Put : HttpMethod.Delete, server,
            "api/v2/tv/hidden-collections/" + SiloHttp.PathSegment(collectionId, nameof(collectionId)), profileId, cancellationToken);

    /// <summary>
    /// What to play on a channel now: the file a scheduled channel is in and where, that a live channel needs a session, or that
    /// nothing is on. 404 outside the profile's lineup.
    /// </summary>
    public Task<TvTune> TuneAsync(Uri server, string channelId, CancellationToken cancellationToken = default) =>
        http.SendAsync(HttpMethod.Post, server, ChannelPath(channelId) + "/tune", SiloAuth.Profile, LiveTvJsonContext.Default.TvTune, cancellationToken);

    /// <summary>
    /// Starts <paramref name="profileId"/>'s session on a live channel. Sending the same start again answers the session the first
    /// one made; a refusal is a problem of its own type.
    /// </summary>
    public Task<TvLiveSession> StartSessionAsync(Uri server, string channelId, TvLiveSessionStart start, string profileId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(start);
        return http.SendAsProfileAsync(HttpMethod.Post, server, ChannelPath(channelId) + "/session", profileId, start,
            LiveTvJsonContext.Default.TvLiveSessionStart, LiveTvJsonContext.Default.TvLiveSession, cancellationToken);
    }

    /// <summary>A session as it is now. One that is starting is answered once it no longer is, or after <paramref name="waitSeconds"/>.</summary>
    /// <param name="waitSeconds">Up to 10, only for a server with <see cref="TvCapabilities.LiveQuickStart"/>.</param>
    public Task<TvLiveSession> GetSessionAsync(Uri server, string sessionId, int? waitSeconds, string profileId, CancellationToken cancellationToken = default) =>
        http.GetAsProfileAsync(server, SessionPath(sessionId) + new QueryBuilder().Add("wait_seconds", waitSeconds), profileId,
            LiveTvJsonContext.Default.TvLiveSession, cancellationToken);

    /// <summary>Says the player still watches, and answers the session as it is now. 410 once it ended.</summary>
    public Task<TvLiveSession> SendHeartbeatAsync(Uri server, string sessionId, TvLiveHeartbeat heartbeat, string profileId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(heartbeat);
        return http.SendAsProfileAsync(HttpMethod.Post, server, SessionPath(sessionId) + "/heartbeat", profileId, heartbeat,
            LiveTvJsonContext.Default.TvLiveHeartbeat, LiveTvJsonContext.Default.TvLiveSession, cancellationToken);
    }

    /// <summary>Stops a session, which frees its stream; one already gone is no error.</summary>
    public Task StopSessionAsync(Uri server, string sessionId, string profileId, CancellationToken cancellationToken = default) =>
        http.SendAsProfileAsync(HttpMethod.Delete, server, SessionPath(sessionId), profileId, cancellationToken);

    private static string ChannelPath(string channelId) => "api/v2/tv/channels/" + SiloHttp.PathSegment(channelId, nameof(channelId));

    private static string SessionPath(string sessionId) => "api/v2/tv/sessions/" + SiloHttp.PathSegment(sessionId, nameof(sessionId));

    private Task<TvChannelPage> ReadChannelsAsync(Uri server, QueryBuilder query, CancellationToken cancellationToken) =>
        http.GetAsync(server, "api/v2/tv/channels" + query, SiloAuth.Profile, LiveTvJsonContext.Default.TvChannelPage, cancellationToken);

    private static string Instant(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static QueryBuilder Filtered(TvFilter filter)
    {
        string? search = filter.Search?.Trim();
        if (search is { Length: > MaxSearch })
        {
            search = search[..MaxSearch];
        }
        return new QueryBuilder()
            .Add("collection_id", filter.CollectionId)
            .AddFlag("favorites_only", filter.FavoritesOnly)
            .Add("group", filter.Group)
            .Add("program_kind", filter.Kind)
            .Add("q", string.IsNullOrEmpty(search) ? null : search);
    }

    private static void CheckLimit(int limit, int most)
    {
        if (limit < 1 || limit > most)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, $"The limit must be between 1 and {most}.");
        }
    }
}
