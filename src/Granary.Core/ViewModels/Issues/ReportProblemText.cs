using Granary.Core.Api.Catalog;
using Granary.Core.Api.Issues;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels.Issues;

/// <summary>The report dialog's labels, in the web's words (<c>lib/issueText.ts</c>, <c>reportProblemVersions.ts</c>).</summary>
public static class ReportProblemText
{
    /// <summary>A category's name; one this client doesn't know reads as Other.</summary>
    public static string Category(string category) => IssueCategories.KnownOrOther(category) switch
    {
        IssueCategories.Video => AppText.Get("web.issues.category.video"),
        IssueCategories.Audio => AppText.Get("web.issues.category.audio"),
        IssueCategories.Subtitles => AppText.Get("web.issues.category.subtitles"),
        IssueCategories.Metadata => AppText.Get("web.issues.category.metadata"),
        IssueCategories.Version => AppText.Get("web.issues.category.version"),
        _ => AppText.Get("web.issues.category.otherProblem"),
    };

    /// <summary>
    /// The title with the season or episode it is about, as the web's <c>issueTargetName</c> and <c>issueTargetOfItem</c>:
    /// "1917", "Lupin · Season 3", "Lupin · S03E01 · Chapter 1".
    /// </summary>
    public static string Subject(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        bool inSeries = item.Type is CatalogItemTypes.Season or CatalogItemTypes.Episode && !string.IsNullOrWhiteSpace(item.SeriesTitle);
        string title = (inSeries ? item.SeriesTitle : item.Title) is { Length: > 0 } name ? name : AppText.Get("web.issues.target.untitled");
        string? detail = inSeries ? Detail(item) : null;
        return detail is null ? title : AppText.Get("web.issues.target.titleWithDetail", ("title", title), ("detail", detail));
    }

    /// <summary>
    /// A file as the report's picker names it: its edition and quality, as the page's version picker shows them, and its
    /// part of a split presentation.
    /// </summary>
    public static string Version(FileVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        string quality = PrePlayText.QualitySummary(version);
        string? edition = version.EditionRaw?.Trim();
        string label = !string.IsNullOrEmpty(edition) && quality.Length > 0
            ? AppText.Get("web.issues.version.editionQuality", ("edition", edition), ("quality", quality))
            : !string.IsNullOrEmpty(edition) ? edition
            : quality.Length > 0 ? quality
            : PrePlayText.FileIdFallback(version);
        return version.PresentationPartTotal > 1
            ? AppText.Get("web.issues.version.part", ("label", label), ("part", version.PresentationPartIndex))
            : label;
    }

    private static string? Detail(CatalogItemDetail item)
    {
        if (item.Type == CatalogItemTypes.Season)
        {
            return item.SeasonNumber is { } season ? AppText.Get("web.issues.target.season", ("season", season)) : null;
        }
        string? code = item.SeasonNumber is { } s && item.EpisodeNumber is { } e ? DetailText.EpisodeCode(s, e) : null;
        string? episodeTitle = string.IsNullOrWhiteSpace(item.Title) ? null : item.Title;
        return code is not null && episodeTitle is not null
            ? AppText.Get("web.issues.target.episodeWithTitle", ("code", code), ("title", episodeTitle))
            : code ?? episodeTitle;
    }
}
