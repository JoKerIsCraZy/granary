using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels;

/// <summary>
/// What the library pages read a moment ago, so that a library opened again, or got ready ahead of the click, shows its titles
/// at once instead of placeholders. An answer serves the profile it was read for, for <see cref="KeepFor"/>, as long as nothing
/// the viewer did and nothing in the catalog changed (<see cref="ViewerStateChanges"/>). One for the whole app.
/// </summary>
public sealed class KeptLibraryAnswers : ILibraryCatalog
{
    /// <summary>How long an answer is used again.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(5);

    // As long as a request of SiloHttp may take.
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(100);

    private readonly CatalogApi _catalog;
    private readonly ISessionManager _session;
    private readonly ViewerStateChanges _changes;
    private readonly TimeProvider _time;
    private readonly KeptAnswers<Key, object> _answers;
    // The sidebar's libraries, whose entries are what opens a library.
    private volatile Listed? _libraries;
    // Counts Forget, so that a list on its way then is not kept after it.
    private int _forgotten;
    // Counts the lists asked for, so that an older one that comes late does not replace a newer one.
    private long _lists;

    public KeptLibraryAnswers(CatalogApi catalog, ISessionManager session, ViewerStateChanges changes, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(session);
        _catalog = catalog;
        _session = session;
        _changes = changes;
        _time = time;
        // A request is sent as whichever profile acts when it goes out, and answers for what was so at that moment.
        _answers = new(time, KeepFor, GiveUpAfter,
            key => SeriesAirings.Acts(session, key.Server, key.Profile) && key.Version == changes.Version);
        session.Changed += (_, _) => Forget();
    }

    public Task<CatalogBrowseCollection> BrowseAsync(Uri server, CatalogQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        // Rules go in a body, and a listing by them is a viewer's own search: asked each time.
        return query.UsesRules
            ? _catalog.BrowseAsync(server, query, cancellationToken)
            : AskAsync(server, "titles" + query.ToQueryString(), stop => _catalog.BrowseAsync(server, query, stop), cancellationToken);
    }

    public Task<CatalogBrowseCollection> BrowseOnceAsync(Uri server, CatalogQuery query, CancellationToken cancellationToken = default) =>
        _catalog.BrowseAsync(server, query, cancellationToken);

    public Task<CatalogLetters> GetLettersAsync(Uri server, CatalogQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.UsesRules
            ? _catalog.GetLettersAsync(server, query, cancellationToken)
            : AskAsync(server, "letters" + query.ToQueryString(), stop => _catalog.GetLettersAsync(server, query, stop), cancellationToken);
    }

    public Task<CatalogFilters> GetFiltersAsync(Uri server, CatalogQuery scope, bool includeTechnical = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return AskAsync(server, $"filters {includeTechnical}{scope.ScopeQuery()}", stop => _catalog.GetFiltersAsync(server, scope, includeTechnical, stop),
            cancellationToken);
    }

    public Task<RatingsCapability> GetRatingsCapabilityAsync(Uri server, CancellationToken cancellationToken = default) =>
        AskAsync(server, "ratings", stop => _catalog.GetRatingsCapabilityAsync(server, stop), cancellationToken);

    public Task<SectionCollection> ListLibrarySectionsAsync(Uri server, string libraryId, ImageParameters? images = null,
        CancellationToken cancellationToken = default) =>
        AskAsync(server, $"rows {libraryId} {Sizes(images)}", stop => _catalog.ListLibrarySectionsAsync(server, libraryId, images, stop), cancellationToken);

    public Task<Section> GetLibrarySectionItemsAsync(Uri server, string libraryId, string sectionId, ImageParameters? images = null,
        CancellationToken cancellationToken = default) =>
        AskAsync(server, $"row {libraryId}/{sectionId} {Sizes(images)}",
            stop => _catalog.GetLibrarySectionItemsAsync(server, libraryId, sectionId, images, stop), cancellationToken);

    /// <summary>
    /// The answer to <paramref name="what"/>, kept or fetched; callers that ask for the same while it is on its way share it.
    /// </summary>
    internal async Task<T> AskAsync<T>(Uri server, string what, Func<CancellationToken, Task<T>> fetch, CancellationToken cancellationToken)
        where T : class
    {
        var key = new Key(server.AbsoluteUri, _session.ProfileId, _changes.Version, what);
        return (T)await _answers.GetAsync(key, async stop => await fetch(stop), cancellationToken);
    }

    /// <summary>The profile's libraries as the sidebar or a page last read them; null when that is too long ago or something changed since.</summary>
    internal VisibleLibraryList? Libraries(Uri server) =>
        _libraries is { List: { } list } listed && listed.For == ListingFor(server) && _time.GetUtcNow() - listed.At < KeepFor ? list : null;

    /// <summary>Called as a list of libraries is asked for: what it answers for, to keep it by.</summary>
    internal ListRead StartList(Uri server) => new(ListingFor(server), Interlocked.Increment(ref _lists));

    internal void Keep(Uri server, ListRead read, VisibleLibraryList libraries)
    {
        if (read.For == ListingFor(server) && SeriesAirings.Acts(_session, read.For.Server, read.For.Profile)
            && !(_libraries is { } last && last.For == read.For && last.Number > read.Number))
        {
            // Without the profile's preferences hidden ones are among them: nothing to go by, nor is the list before it.
            _libraries = new Listed(read.For, read.Number, _time.GetUtcNow(), libraries.PreferencesRead ? libraries : null);
        }
    }

    private ListedFor ListingFor(Uri server) => new(server.AbsoluteUri, _session.ProfileId, _changes.Version, Volatile.Read(ref _forgotten));

    public void Forget()
    {
        Interlocked.Increment(ref _forgotten);
        _libraries = null;
        _answers.Clear();
    }

    private static string Sizes(ImageParameters? images) =>
        images is null ? "" : string.Join('&', images.Values.Select(size => $"{size.Key}={size.Value}"));

    private readonly record struct Key(string Server, string? Profile, long Version, string What);

    internal readonly record struct ListedFor(string Server, string? Profile, long Version, int Forgotten);

    internal readonly record struct ListRead(ListedFor For, long Number);

    private sealed record Listed(ListedFor For, long Number, DateTimeOffset At, VisibleLibraryList? List);
}
