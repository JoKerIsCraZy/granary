using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// The head of a collection's page, as the web's CollectionPageHero: its description, whose it is when another profile shares
// it, and the backdrop a server collection can have.
public sealed partial class PersonalListViewModel
{
    /// <summary>The page shows a collection: the hero stands in place of the plain title.</summary>
    [ObservableProperty]
    public partial bool IsCollection { get; private set; }

    /// <summary>The collection's description with its line breaks; empty without one, and until it is read.</summary>
    [ObservableProperty]
    public partial string CollectionDescription { get; private set; } = "";

    /// <summary>"by Mara · Read-only", the name tagged <c>name</c>; empty unless another profile shares the collection.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TextRun> CollectionByline { get; private set; } = [];

    /// <summary>A server collection's backdrop; null without one. A personal collection has none.</summary>
    [ObservableProperty]
    public partial BrowseHeroTitle? CollectionBackdrop { get; private set; }

    private void ClearHero()
    {
        IsCollection = _collection is not null;
        CollectionDescription = "";
        CollectionByline = [];
        CollectionBackdrop = null;
    }

    // Without the profiles' names the line stays away: it is only there to name one.
    private async Task ShowOwnerAsync(CollectionRouteParameter collection, int visit, string owner, Uri server)
    {
        if (_profiles is null)
        {
            return;
        }
        var profiles = await _profiles.ListAsync(server);
        if (IsShowing(collection, visit))
        {
            string name = profiles.Items.FirstOrDefault(p => p.Id == owner)?.Name ?? AppText.Get("web.collections.personalOwnership.anotherProfile");
            CollectionByline = AppText.Runs("web.collections.pageActions.byline", ("owner", name));
        }
    }

    // A server collection's page reads its description and backdrop from a library's Collections tab, as the web does: the
    // library it was opened in, else one that lists it.
    private async Task ReadServerCollectionAsync(CollectionRouteParameter collection, int visit, Uri server)
    {
        if (_libraryPages is null)
        {
            return;
        }
        try
        {
            IReadOnlyList<string> libraries = collection.LibraryId is { Length: > 0 } opened
                ? [opened]
                : LibrariesListing(collection.CollectionId, await _collections!.ListServerAsync(server));
            foreach (string library in libraries)
            {
                var tab = await _libraryPages.GetCollectionsAsync(server, library);
                if (!IsShowing(collection, visit))
                {
                    return;
                }
                if (tab.Collections.FirstOrDefault(c => c.Id == collection.CollectionId) is { } found)
                {
                    CollectionDescription = found.Description?.Trim() ?? "";
                    var backdrop = ArtworkUrl.Resolve(server, found.BackdropUrl);
                    CollectionBackdrop = backdrop is null && string.IsNullOrEmpty(found.BackdropThumbhash)
                        ? null
                        : new BrowseHeroTitle(found.Id, found.Title, "", Overview: null, LogoUrl: null, backdrop, found.BackdropThumbhash);
                    return;
                }
            }
            if (IsShowing(collection, visit))
            {
                // No library lists it any more: what an earlier visit showed is gone too.
                CollectionDescription = "";
                CollectionBackdrop = null;
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            // Without it the page shows its titles under the name alone.
            _logger.LogWarning(ex, "Could not read a server collection's description and backdrop");
        }
    }

    // The first library that shows it among its first few; else every library whose list was cut short.
    private static IReadOnlyList<string> LibrariesListing(string id, ServerCollectionList list) =>
        list.Libraries.FirstOrDefault(library => library.Collections.Any(c => c.Id == id)) is { } listing
            ? [listing.LibraryId]
            : [.. list.Libraries.Where(library => library.IsCutShort).Select(library => library.LibraryId)];
}
