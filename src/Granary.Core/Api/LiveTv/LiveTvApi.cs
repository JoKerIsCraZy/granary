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

    /// <summary>The largest page of groups.</summary>
    public const int MaxGroupPage = 1000;

    /// <summary>The longest search the server takes.</summary>
    public const int MaxSearch = 200;

    /// <summary>How many programs after the one on now a channel's own read lists at most.</summary>
    public const int MaxUpcoming = 5;

    public Task<TvCapabilities> GetCapabilitiesAsync(Uri server, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, "api/v2/tv/capabilities", SiloAuth.Profile, LiveTvJsonContext.Default.TvCapabilities, cancellationToken);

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
        CheckLimit(limit, 500);
        return http.GetAsync(server, "api/v2/tv/channels" + Filtered(filter).Add("limit", limit), SiloAuth.Profile,
            LiveTvJsonContext.Default.TvChannelPage, cancellationToken);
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
