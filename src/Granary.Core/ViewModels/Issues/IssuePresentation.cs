using Granary.Core.Api.Issues;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels.Issues;

/// <summary>A queue row. A viewer's row never carries the administrator's descriptions or tracker errors.</summary>
public sealed record IssueRow(string Id, string Title, string Subtitle, string Status, string Summary = "", string Tracker = "", Uri? Poster = null)
{
    public string StatusLabel => IssueText.Status(Status);

    public string AccessibleName => IssueText.Join(Title, Subtitle, StatusLabel, Summary, Tracker);

    public bool HasSummary => Summary.Length > 0;

    public bool HasTracker => Tracker.Length > 0;

    public bool HasPoster => Poster is not null;
}

public sealed record IssueFact(string Label, string Value);

public sealed record IssueUpdate(string Byline, string Body);

/// <summary>What the viewer's page and the administrator's sheet have in common. A receipt carries only dates and status.</summary>
public sealed record IssueThread(string Id, string Status, string Category, string Title, string? ContentId, IReadOnlyList<IssueFact> Facts,
    string Description, string Resolution, IReadOnlyList<IssueUpdate> Activity, bool Receipt = false, bool PlaybackAttached = false)
{
    internal static IssueThread Empty { get; } = new("", "", "", "", null, [], "", "", []);

    public string StatusLabel => IssueText.Status(Status);

    /// <summary>The icon of its category; only the administrator's queue has one, as on the web.</summary>
    public string CategoryIcon { get; init; } = "";

    public bool HasTitleLink => !string.IsNullOrEmpty(ContentId);

    public bool HasDescription => Description.Length != 0;

    public bool HasResolution => Resolution.Length != 0;

    public bool HasActivity => Activity.Count != 0;
}

/// <summary>As the web's lib/issueText.ts, Issues.tsx and IssueDetail.tsx.</summary>
internal static class IssueText
{
    internal static string Status(string value) => value switch
    {
        "open" => AppText.Get("web.issues.status.open"),
        "resolved" => AppText.Get("web.issues.status.resolved"),
        "dismissed" => AppText.Get("web.issues.status.dismissed"),
        _ => value,
    };

    private static string TitleName(IssueTitle? target) =>
        target?.Title is { Length: > 0 } name ? name : AppText.Get("web.issues.target.untitled");

    internal static string Title(IssueTitle? target, bool includeYear = false)
    {
        string title = TitleName(target);
        if (includeYear && target?.Year is > 0 and var year)
        {
            title = AppText.Get("web.admin.issues.sheet.titleWithYear", ("title", title), ("year", NumberText.Digits(year)));
        }
        var detail = TargetDetail(target);
        return string.IsNullOrEmpty(detail) ? title
            : AppText.Get("web.issues.target.titleWithDetail", ("title", title), ("detail", detail));
    }

    private static string? TargetDetail(IssueTitle? target)
    {
        string? detail = null;
        if (target is { Kind: "season", SeasonNumber: { } season })
        {
            detail = AppText.Get("web.issues.target.season", ("season", season));
        }
        if (target is { Kind: "episode" })
        {
            string? code = target is { SeasonNumber: { } s, EpisodeNumber: { } e } ? DetailText.EpisodeCode(s, e) : null;
            detail = code is not null && target.EpisodeTitle is { Length: > 0 } episode
                ? AppText.Get("web.issues.target.episodeWithTitle", ("code", code), ("title", episode))
                : code ?? target.EpisodeTitle;
        }
        return detail;
    }

    private static string ViewerTitle(ViewerIssue report) =>
        report.Receipt ? AppText.Get("web.issues.receipt.title") : Title(report.Target);

    internal static IssueRow Row(ViewerIssue report)
    {
        string title = report.Receipt ? AppText.Get("web.issues.receipt.title") : TitleName(report.Target);
        string? detail = report.Receipt ? null : TargetDetail(report.Target);
        string subtitle = AppText.Get(string.IsNullOrEmpty(detail) ? "web.issues.list.rowDetailNoTarget" : "web.issues.list.rowDetail",
            ("detail", detail), ("category", ReportProblemText.Category(report.Category)), ("date", Date(report.CreatedAt)));
        return new IssueRow(report.Id, title, subtitle, report.Status);
    }

    internal static IssueThread Thread(ViewerIssue report)
    {
        var facts = Facts(report, report.Receipt, report.PositionMs);
        return new IssueThread(report.Id, report.Status, ReportProblemText.Category(report.Category), ViewerTitle(report),
            report.Receipt ? null : report.Target?.ContentId, facts, report.Receipt ? "" : report.Description ?? "",
            report.Receipt || report.Status == "open" ? "" : report.ResolutionNote ?? "",
            report.Receipt ? [] : [.. report.Activity.Select(entry => Update(entry, Author(entry)))],
            report.Receipt, !report.Receipt && report.PlaybackAttached);
    }

    internal static string Version(IssueVersion? version) => version switch
    {
        null => AppText.Get("web.issues.version.all"),
        { Label.Length: > 0 } v => v.Label,
        { Resolution.Length: > 0 } v => v.Resolution,
        _ => AppText.Get("web.issues.version.unnamed"),
    };

    private static IReadOnlyList<IssueFact> Facts(IssueSummary issue, bool receipt, long? position)
    {
        var facts = new List<IssueFact>();
        if (!receipt && issue.Target?.Kind is "movie" or "episode")
        {
            facts.Add(new(AppText.Get("web.issues.detail.version"), Version(issue.Version)));
        }
        if (!receipt && position is { } ms)
        {
            facts.Add(new(AppText.Get("web.issues.detail.position"), Clock(ms)));
        }
        if (issue.CreatedAt is not null)
        {
            facts.Add(new(AppText.Get("web.issues.detail.reported"), Date(issue.CreatedAt)));
        }
        if (issue.UpdatedAt is not null)
        {
            facts.Add(new(AppText.Get("web.issues.detail.updated"), Date(issue.UpdatedAt)));
        }
        if (issue.ResolvedAt is not null)
        {
            facts.Add(new(AppText.Get(issue.Status == "dismissed" ? "web.issues.detail.dismissedAt" : "web.issues.detail.resolvedAt"),
                Date(issue.ResolvedAt)));
        }
        return facts;
    }

    internal static string Date(DateTimeOffset? instant) => instant is { } value ? DateText.MediumDate(value.LocalDateTime) : "";

    internal static string When(DateTimeOffset? instant) => instant is { } value ? DateText.DateTime(value.LocalDateTime, false, true) : "";

    internal static string Clock(long milliseconds) => DetailFacts.Clock(Math.Clamp(milliseconds, 0, TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond) / 1000d);

    internal static string Join(params string?[] parts) => string.Join(" · ", parts.Where(s => !string.IsNullOrWhiteSpace(s)));

    internal static string Author(IssueActivity entry) => entry.Author switch
    {
        "you" => AppText.Get("web.issues.activity.author.you"),
        "admin" => entry.AuthorName is { Length: > 0 } name ? name : AppText.Get("web.issues.activity.author.admin"),
        _ => AppText.Get("web.issues.activity.author.system"),
    };

    internal static IssueUpdate Update(IssueActivity entry, string author)
    {
        string line = entry.CreatedAt is null ? author : AppText.Get("web.issues.activity.byline", ("author", author), ("date", When(entry.CreatedAt)));
        string body = entry.Body ?? "";
        if (entry.Kind == "status")
        {
            string change = entry.StatusTo switch
            {
                "open" => AppText.Get("web.issues.activity.reopened"),
                "dismissed" => AppText.Get("web.issues.activity.dismissed"),
                "resolved" => AppText.Get("web.issues.activity.resolved"),
                { Length: > 0 } status => AppText.Get("web.issues.activity.statusChanged", ("status", status)),
                _ => AppText.Get("web.issues.activity.updated"),
            };
            body = body.Length == 0 ? change : change + Environment.NewLine + body;
        }
        return new IssueUpdate(line, body);
    }
}
