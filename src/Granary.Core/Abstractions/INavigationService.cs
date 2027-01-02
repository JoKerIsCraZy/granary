namespace Granary.Core.Abstractions;

/// <summary>Top-level destinations. The UI layer maps each route to a page.</summary>
public enum AppRoute
{
    Home,

    /// <summary>Saved servers: switch, sign out, remove.</summary>
    Servers,

    AddServer,

    /// <summary>Sign-in for a saved server; the parameter is the <c>ServerEntry.Id</c>.</summary>
    SignIn,

    ProfilePicker,

    /// <summary>Change a temporary password before the account can be used.</summary>
    ChangePassword,

    Player,

    /// <summary>Search; the parameter is an optional query text.</summary>
    Search,

    /// <summary>One library; the parameter is the library id.</summary>
    Library,

    /// <summary>A movie, series, season or episode; the parameter is its catalog content id.</summary>
    Item,

    /// <summary>"Explore all" of a Home or library row; the parameter is a <see cref="SectionRouteParameter"/>.</summary>
    Section,

    /// <summary>The profile's settings; the parameter is an optional page ("playback", "subtitles").</summary>
    Settings,

    /// <summary>Favorites, Watchlist or History; the parameter is the list's source (<c>favorites</c>, <c>watchlist</c>, <c>history</c>).</summary>
    List,

    /// <summary>The profile's own collections, the ones other profiles share with it, and the server's.</summary>
    Collections,

    /// <summary>One collection's titles; the parameter is a <see cref="CollectionRouteParameter"/>.</summary>
    Collection,

    /// <summary>The profile's recommendation rows.</summary>
    ForYou,

    /// <summary>A For You row in full; the parameter is a <see cref="RecommendationSectionRouteParameter"/>.</summary>
    RecommendationSection,

    /// <summary>A week of airings.</summary>
    Calendar,

    /// <summary>Live TV: the guide, or what every channel shows now; the parameter is an optional
    /// <see cref="LiveTvGuideRouteParameter"/> or <see cref="LiveTvOnNowRouteParameter"/>.</summary>
    LiveTv,

    /// <summary>The profile's notification inbox.</summary>
    Notifications,

    /// <summary>The Requests hub: titles to request, and the account's requests.</summary>
    Requests,

    /// <summary>A movie or series known only from TMDB; the parameter is a <see cref="TitleRouteParameter"/>.</summary>
    Title,

    /// <summary>A Discover row in full, or a studio's, network's or genre's titles; the parameter is a <see cref="RequestTitlesRouteParameter"/>.</summary>
    RequestTitles,

    /// <summary>The server's administration, for an administrator; the parameter is an optional page (<c>AdminPages</c>).</summary>
    Admin,

    /// <summary>A profile's own collection made or changed; the parameter is a <see cref="CollectionEditorRouteParameter"/>.</summary>
    CollectionEditor,

    /// <summary>A cast or crew member and their titles; the parameter is the person's id.</summary>
    Person,

    /// <summary>The Watch Party hub: open a room, or join one by code or link.</summary>
    WatchParty,

    /// <summary>The Watch Party this profile is in (<c>WatchPartySession</c>).</summary>
    WatchPartyRoom,

    /// <summary>A movie box set's films; the parameter is a <see cref="BoxSetRouteParameter"/>.</summary>
    BoxSet,

    /// <summary>The active profile's downloads on this PC.</summary>
    Downloads,

    /// <summary>A series' downloads on this PC, by season; the parameter is the series' id.</summary>
    DownloadedSeries,

    /// <summary>This profile's reports, optionally at a report id from a notification.</summary>
    Issues,

    /// <summary>A plugin's page from the sidebar's Apps; the parameter is its <c>PluginApp.Key</c>.</summary>
    PluginApp,

    /// <summary>An ebook file or manga series. The parameter is the catalog content id.</summary>
    Reader,

    /// <summary>Granary's version, updates, release notes, licences and folders.</summary>
    About,
}

/// <summary>A movie box set, by its TMDB collection id in one library; the title names the page while it loads.</summary>
public sealed record BoxSetRouteParameter(string BoxSetId, string LibraryId, string Title);

/// <summary>Live TV's guide, whichever view the profile left the page in: from the player, or at one program.</summary>
/// <param name="ChannelId">The channel whose program to go to; null opens the guide at now.</param>
/// <param name="At">When the program is on.</param>
/// <remarks>Each is a way of its own to the page: the same program asked for twice is gone to twice.</remarks>
public sealed class LiveTvGuideRouteParameter(string? ChannelId = null, DateTimeOffset At = default)
{
    public string? ChannelId { get; } = ChannelId;

    public DateTimeOffset At { get; } = At;
}

/// <summary>What Live TV's channels show now, narrowed to those of a row on Home: the favorites, a collection or a group.</summary>
/// <remarks>As <see cref="LiveTvGuideRouteParameter"/>, each is a way of its own to the page.</remarks>
public sealed class LiveTvOnNowRouteParameter(bool FavoritesOnly, string? CollectionId, string? Group)
{
    public bool FavoritesOnly { get; } = FavoritesOnly;

    public string? CollectionId { get; } = CollectionId;

    public string? Group { get; } = Group;
}

/// <summary>Which row an "Explore all" grid lists: a Home row, or a library row when <see cref="LibraryId"/> is set.</summary>
/// <param name="SectionType">The row's <c>section_type</c>; Continue Watching and Next Up list landscape cards.</param>
public sealed record SectionRouteParameter(string SectionId, string Title, string? LibraryId = null, string? SectionType = null);

/// <summary>The collection the editor changes; null makes a new one, of <paramref name="Kind"/> (manual unless smart).</summary>
public sealed record CollectionEditorRouteParameter(string? CollectionId, string? Kind = null);

/// <summary>A collection whose titles a list shows in the collection's own order.</summary>
/// <param name="Source"><c>user_collection</c> for a personal collection, <c>library_collection</c> for a server one.</param>
/// <param name="LibraryId">The library a server collection opens in; null opens it across every library that has it.</param>
public sealed record CollectionRouteParameter(string Source, string CollectionId, string Title, string? LibraryId = null);

/// <summary>Which For You row a grid lists in full.</summary>
/// <param name="Kind">One of <c>RecommendationSectionKinds</c>.</param>
/// <param name="Key">A cluster's index or a genre's name, when the kind needs one.</param>
public sealed record RecommendationSectionRouteParameter(string Kind, string? Key, string Title);

/// <summary>A title from TMDB, by its media type (<c>movie</c> or <c>series</c>) and TMDB id; the title names it while it loads.</summary>
public sealed record TitleRouteParameter(string MediaType, long TmdbId, string Title);

/// <summary>
/// Titles from TMDB to request: a Discover row's (<see cref="Browse"/> null, <see cref="Key"/> its key, such as
/// <c>trending_movies</c>), or a studio's, network's or genre's (<see cref="Key"/> its slug).
/// </summary>
/// <param name="Title">Names the page while it loads; empty for the key's own words.</param>
/// <param name="MediaType">The media type a genre opens on, <c>movie</c> or <c>series</c>; movies when null.</param>
public sealed record RequestTitlesRouteParameter(string Key, string Title, Api.Requests.DiscoverBrowseKind? Browse = null, string? MediaType = null);

public interface INavigationService
{
    AppRoute? Current { get; }

    bool CanGoBack { get; }

    /// <summary>Starts of the player overlay. A start leaves the page underneath active, including any requests on their way.</summary>
    long PlayerStarts => 0;

    void NavigateTo(AppRoute route, object? parameter = null);

    /// <summary>Navigates and forgets the history, for example after sign-in, so Back cannot return to it.</summary>
    void ResetTo(AppRoute route, object? parameter = null);

    void GoBack();

    /// <summary>
    /// The page shows something else in place, such as another episode of its series: Back from a page opened after opens it
    /// with this parameter, and Back from this page still leaves it.
    /// </summary>
    void ReplaceParameter(object? parameter);

    /// <summary>
    /// A sidebar section (Home, Collections, a library), as the apps' tabs: only Home stays under it, so Back from it
    /// goes Home. Also where a page goes that replaces itself, as after its collection was deleted.
    /// </summary>
    void ShowSection(AppRoute route, object? parameter = null);

    /// <summary>Takes the player away once its playback has ended: the page it was played from shows again.</summary>
    void LeavePlayer();
}
