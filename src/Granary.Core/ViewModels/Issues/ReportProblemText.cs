using Granary.Core.Api.Catalog;
using Granary.Core.Api.Issues;
using Granary.Core.Playback;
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
        return Subject(item.Type, item.Title, item.SeriesTitle, item.SeasonNumber, item.EpisodeNumber);
    }

    // The same subject, followed by the time shown in the player (web: formatIssuePosition).
    internal static string PlaybackSubject(string kind, PlaybackMediaInfo media, long positionMs)
    {
        string? title = media.SeriesTitle is null ? media.Title : media.EpisodeTitle;
        string subject = Subject(kind, title, media.SeriesTitle, media.SeasonNumber, media.EpisodeNumber);
        return AppText.Get("web.issues.report.subjectAtPosition", ("subject", subject), ("position", DetailFacts.Clock(positionMs / 1000.0)));
    }

    private static string Subject(string kind, string? name, string? series, int? season, int? episode)
    {
        bool inSeries = kind is CatalogItemTypes.Season or CatalogItemTypes.Episode && !string.IsNullOrWhiteSpace(series);
        string title = (inSeries ? series : name) is { Length: > 0 } text ? text : AppText.Get("web.issues.target.untitled");
        string? detail = inSeries ? Detail(kind, name, season, episode) : null;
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

    private static string? Detail(string kind, string? title, int? season, int? episode)
    {
        if (kind == CatalogItemTypes.Season)
        {
            return season is { } number ? AppText.Get("web.issues.target.season", ("season", number)) : null;
        }
        string? code = season is { } s && episode is { } e ? DetailText.EpisodeCode(s, e) : null;
        string? episodeTitle = string.IsNullOrWhiteSpace(title) ? null : title;
        return code is not null && episodeTitle is not null
            ? AppText.Get("web.issues.target.episodeWithTitle", ("code", code), ("title", episodeTitle))
            : code ?? episodeTitle;
    }
}
