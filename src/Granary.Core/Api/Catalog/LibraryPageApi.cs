namespace Granary.Core.Api.Catalog;

/// <summary>
/// The library page's calls that <see cref="CatalogApi"/> does not make: the Collections tab and Shuffle.
/// Both act for the selected profile. The titles of a collection page through
/// <see cref="CatalogApi.BrowseAsync"/> with the <see cref="CatalogSources.LibraryCollection"/> source.
/// </summary>
public sealed class LibraryPageApi(SiloHttp http)
{
    /// <summary>The scope kind of a whole library.</summary>
    public const string LibraryScope = "library";

    /// <summary>The library's curated collections, their groups and the viewer's opted-in personal collections.</summary>
    public Task<LibraryCollectionTab> GetCollectionsAsync(Uri server, string libraryId, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, $"api/v2/library/{Segment(libraryId)}/collections", SiloAuth.Profile,
            LibraryPageJsonContext.Default.LibraryCollectionTab, cancellationToken);

    // As on Android, every shuffle call is bound to the profile that asked, including a delete sent while leaving.
    public Task<LibraryShuffleCapability> GetShuffleCapabilityAsync(Uri server, string profileId, CancellationToken cancellationToken) =>
        http.GetAsProfileAsync(server, "api/v2/shuffles/capabilities", profileId, LibraryPageJsonContext.Default.LibraryShuffleCapability,
            cancellationToken);

    /// <summary>A new shuffle and its first two picks. Never retry a create. A 409 means nothing here can play.</summary>
    public Task<LibraryShuffle> StartShuffleAsync(Uri server, string profileId, LibraryShuffleScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope.Id);
        return http.SendAsProfileAsync(HttpMethod.Post, server, "api/v2/shuffles?image_size=large", profileId,
            new LibraryShuffleRequest(new LibraryShuffleScope(scope.Kind, scope.Id)), LibraryPageJsonContext.Default.LibraryShuffleRequest,
            LibraryPageJsonContext.Default.LibraryShuffle, cancellationToken);
    }

    /// <summary>Re-checks the announced pick when the prompt opens, as the web's ShufflePlayingNext does.</summary>
    public Task<LibraryShuffle> GetShuffleAsync(Uri server, string profileId, string id, CancellationToken cancellationToken) =>
        http.GetAsProfileAsync(server, $"api/v2/shuffles/{Segment(id)}?image_size=large", profileId,
            LibraryPageJsonContext.Default.LibraryShuffle, cancellationToken);

    /// <summary>Moves on only while the title that played is still current, so a retry never skips a pick.</summary>
    public Task<LibraryShuffle> AdvanceShuffleAsync(Uri server, string profileId, string id, string fromContentId, CancellationToken cancellationToken) =>
        http.SendAsProfileAsync(HttpMethod.Post, server, $"api/v2/shuffles/{Segment(id)}/advance?image_size=large", profileId,
            new AdvanceShuffleRequest(fromContentId), LibraryPageJsonContext.Default.AdvanceShuffleRequest,
            LibraryPageJsonContext.Default.LibraryShuffle, cancellationToken);

    /// <summary>Pick Another replaces the named next pick, leaving the title on screen alone.</summary>
    public Task<LibraryShuffle> SkipShuffleItemAsync(Uri server, string profileId, string id, string nextContentId, CancellationToken cancellationToken) =>
        http.SendAsProfileAsync(HttpMethod.Post, server, $"api/v2/shuffles/{Segment(id)}/skip?image_size=large", profileId,
            new SkipShuffleRequest(nextContentId), LibraryPageJsonContext.Default.SkipShuffleRequest,
            LibraryPageJsonContext.Default.LibraryShuffle, cancellationToken);

    public Task DeleteShuffleAsync(Uri server, string profileId, string id, CancellationToken cancellationToken) =>
        http.SendAsProfileAsync(HttpMethod.Delete, server, $"api/v2/shuffles/{Segment(id)}", profileId, cancellationToken);

    // "." and ".." would be removed as dot segments and address another route.
    private static string Segment(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (value is "." or "..")
        {
            throw new ArgumentException($"'{value}' is not an id.", nameof(value));
        }
        return SiloHttp.Escape(value);
    }
}
