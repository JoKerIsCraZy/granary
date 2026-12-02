using Granary.Core.Api.Catalog;
using Granary.Core.ViewModels.Issues;

namespace Granary.Core.ViewModels;

// "Report an issue" from the page, as the web's movie, series, season and episode pages hand their title to ActionBar.tsx
// (reportKind, reportSubject, versions and the version picked there).
public sealed partial class ItemDetailViewModel
{
    /// <summary>What a report from this page is about; null until the title is read, and for a kind reports do not cover.</summary>
    public ReportProblemRequest? ReportRequest()
    {
        if (State != ItemDetailState.Ready || _item is not { } item || _contentId.Length == 0
            || item.Type is not (CatalogItemTypes.Movie or CatalogItemTypes.Series or CatalogItemTypes.Season or CatalogItemTypes.Episode))
        {
            return null;
        }
        IReadOnlyList<ReportVersionChoice> versions = item.Type is CatalogItemTypes.Movie or CatalogItemTypes.Episode
            ? [.. item.Versions.Where(v => v.FileId.Length > 0).Select(v => new ReportVersionChoice(v.FileId, ReportProblemText.Version(v)))]
            : [];
        return new ReportProblemRequest(item.Type, _contentId, ReportProblemText.Subject(item), versions, _picks.FileId);
    }
}
