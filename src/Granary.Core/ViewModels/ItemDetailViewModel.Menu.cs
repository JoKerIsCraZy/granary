using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Catalog;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels;

// The entries of the ⋯ menu that are not a button as well, as the web's ActionBar.tsx. Shuffle, the watchlist and Download have
// parts of their own; a Watch Party, a report and a request for seasons have view models beside the page's.
public sealed partial class ItemDetailViewModel
{
    /// <summary>"Media Info" shows: a movie or an episode with a file.</summary>
    [ObservableProperty]
    public partial bool HasMediaInfo { get; private set; }

    /// <summary>What Media Info shows now, the file picked under the buttons open; null for a page without files.</summary>
    public MediaInfoSheet? MediaInfo() =>
        HasMediaInfo && _prePlayItem is { } item ? DetailMediaInfo.Sheet(item, Pickers.Version?.FileId) : null;

    private void ShowMediaInfo() => HasMediaInfo = _prePlayItem is { Type: CatalogItemTypes.Movie or CatalogItemTypes.Episode };
}
