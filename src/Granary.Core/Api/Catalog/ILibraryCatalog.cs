using Granary.Core.Api.Images;

namespace Granary.Core.Api.Catalog;

/// <summary>
/// What a library page reads of the catalog: from the server each time (<see cref="CatalogApi"/>), or as it was read a moment
/// ago (<see cref="ViewModels.KeptLibraryAnswers"/>).
/// </summary>
public interface ILibraryCatalog
{
    /// <inheritdoc cref="CatalogApi.BrowseAsync"/>
    Task<CatalogBrowseCollection> BrowseAsync(Uri server, CatalogQuery query, CancellationToken cancellationToken = default);

    /// <summary>As <see cref="BrowseAsync"/>, for a page far down a listing: never kept, and given up once it is scrolled past.</summary>
    Task<CatalogBrowseCollection> BrowseOnceAsync(Uri server, CatalogQuery query, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="CatalogApi.GetLettersAsync"/>
    Task<CatalogLetters> GetLettersAsync(Uri server, CatalogQuery query, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="CatalogApi.GetFiltersAsync"/>
    Task<CatalogFilters> GetFiltersAsync(Uri server, CatalogQuery scope, bool includeTechnical = false, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="CatalogApi.GetRatingsCapabilityAsync"/>
    Task<RatingsCapability> GetRatingsCapabilityAsync(Uri server, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="CatalogApi.ListLibrarySectionsAsync"/>
    Task<SectionCollection> ListLibrarySectionsAsync(Uri server, string libraryId, ImageParameters? images = null, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="CatalogApi.GetLibrarySectionItemsAsync"/>
    Task<Section> GetLibrarySectionItemsAsync(Uri server, string libraryId, string sectionId, ImageParameters? images = null, CancellationToken cancellationToken = default);

    /// <summary>The next reads ask the server again: the viewer tries again, or the server refused what an answer led to.</summary>
    void Forget();
}
