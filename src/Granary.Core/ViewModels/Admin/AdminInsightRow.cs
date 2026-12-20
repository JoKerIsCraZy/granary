using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>A session or a group of refused attempts, as the web's admin-insights/ProblemsLists.tsx.</summary>
public sealed record AdminInsightRow(string Title, string Kind, string Detail, string Evidence)
{
    internal static AdminInsightRow Of(AdminProblem row, TimeZoneInfo zone)
    {
        string title = Join(row.SeriesTitle, row.Title);
        string detail = Join(When(row.StartedAt, zone), row.UserName, row.ProfileName, row.ClientName, row.DevicePlatform,
            row.DeviceModel, string.IsNullOrEmpty(row.PlayMethod) ? null : AdminPlayMethod.Label(row.PlayMethod));
        string evidence = row.Kind switch
        {
            "heavy_buffering" => Stalled(row),
            "failed_start" when string.IsNullOrEmpty(row.FailureClassification) && row.EndReason == "aborted" =>
                AppText.Get("web.admin.insights.problems.evidence.serverEnded"),
            "failed_start" => AppText.Get("web.admin.insights.problems.evidence.playerError",
                ("classification", row.FailureClassification ?? AppText.Get("web.admin.insights.problems.group.unknown"))),
            "ended_before_picture" when row.StartedAt is { } start && row.EndedAt is { } end =>
                AppText.Get("web.admin.insights.problems.evidence.noPicture", ("duration", AdminText.Uptime(start, end))),
            _ => AdminText.None,
        };
        return new(TitleOf(title), Label(row.Kind), detail, evidence);
    }

    internal static AdminInsightRow Of(AdminRefusal row, TimeZoneInfo zone)
    {
        string detail = Join(When(row.LastAt, zone), row.UserName, row.ProfileName, row.ClientName, row.DevicePlatform, row.DeviceModel);
        string key = "web.admin.insights.problems.reason." + row.Reason;
        string reason = TextCatalog.Embedded(AppLanguage.English).Contains(key) ? AppText.Get(key) : row.Reason ?? AdminText.None;
        return new(TitleOf(row.Title), Label(row.Kind), detail, $"{AdminText.Count(row.Count)} × {reason}");
    }

    private static string TitleOf(string? title) =>
        string.IsNullOrWhiteSpace(title) ? AppText.Get("web.admin.insights.titles.unknownTitle") : title;

    private static string Join(params string?[] values) => string.Join(" · ", values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct());

    private static string? When(DateTimeOffset? date, TimeZoneInfo zone) =>
        date is { } instant ? DateText.DateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime, seconds: false) : null;

    private static string Stalled(AdminProblem row)
    {
        double total = (double)row.StallTotalMs + row.PlayedMs;
        return AppText.Get("web.admin.insights.problems.evidence.stalled", ("stall", Duration(row.StallTotalMs)),
            ("played", Duration(row.PlayedMs)), ("share", NumberText.Decimal(total > 0 ? row.StallTotalMs * 100d / total : 0, 1, 0)));
    }

    private static string Duration(long ms) => AdminText.Duration((long)Math.Round(Math.Max(0, ms) / 1000d, MidpointRounding.AwayFromZero));

    private static string Label(string kind) => kind switch
    {
        "failed_start" => AppText.Get("web.admin.insights.problems.kind.failedStart"),
        "heavy_buffering" => AppText.Get("web.admin.insights.problems.kind.heavyBuffering"),
        "ended_before_picture" => AppText.Get("web.admin.insights.problems.kind.endedBeforePicture"),
        "not_supported" => AppText.Get("web.admin.insights.problems.kind.notSupported"),
        "policy" => AppText.Get("web.admin.insights.problems.kind.policy"),
        "fault" => AppText.Get("web.admin.insights.problems.kind.fault"),
        _ => AppText.Get("web.admin.insights.problems.group.unknown"),
    };
}
