using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public sealed partial class AdminInsightsViewModel
{
    [ObservableProperty]
    public partial IReadOnlyList<ProblemCard> Cards { get; private set; } = [];

    [ObservableProperty]
    public partial string EmptyText { get; private set; } = "";

    [ObservableProperty]
    public partial string Coverage { get; private set; } = "";

    [ObservableProperty]
    public partial string Policy { get; private set; } = "";

    [ObservableProperty]
    public partial bool ShowRetention { get; private set; }

    private void ShowTotals(AdminProblemsReport report, TimeZoneInfo zone)
    {
        if (report.Totals is not { RefusedStarts: { } refused } totals)
        {
            throw new System.Text.Json.JsonException("Missing Insights totals.");
        }
        var coverage = report.Coverage;
        long sessions = coverage?.Sessions ?? 0;
        long unverified = coverage?.UnverifiedWebSessions ?? 0;
        long issues = totals.FailedStarts + totals.HeavyBuffering;
        bool selectable = report.Timeline is not null;
        string? fault = selectable && refused.Fault > 0 ? "fault" : null;
        string notCounted = AppText.Get("web.admin.insights.problems.card.notCounted");
        string reasons = string.Join("\n", report.NotSupportedReasons.Select(reason => AdminInsightRow.Join(
            AdminInsightRow.Reason(reason.Reason), AdminText.Count(reason.Count),
            string.Join(", ", (reason.Clients ?? []).Select(AdminInsightRow.DisplayName)))));

        // Only refused starts caused by faults contribute to the Problems and Failed starts cards.
        Cards =
        [
            new(AppText.Get("web.admin.insights.problems.card.problems"), AdminText.Count(totals.Problems),
                AppText.Get("web.admin.insights.problems.card.inSessions", ("amount", ProblemPage.Amount(sessions)),
                    ("count", AdminText.Count(issues)), ("sessions", AdminText.Count(sessions))),
                selectable && issues > 0 ? "problems" : fault,
                AppText.Get("web.admin.insights.problems.card.refusedStarts", ("amount", ProblemPage.Amount(refused.Fault)),
                    ("count", AdminText.Count(refused.Fault))), fault, Warning: totals.Problems > 0),
            new(AppText.Get("web.admin.insights.problems.card.failedStarts"), AdminText.Count(totals.FailedStarts + refused.Fault),
                AppText.Get("web.admin.insights.problems.card.inSessionsOnly", ("count", AdminText.Count(totals.FailedStarts))),
                selectable && totals.FailedStarts > 0 ? "failed_start" : fault,
                AppText.Get("web.admin.insights.problems.card.refusedByServer", ("count", AdminText.Count(refused.Fault))), fault),
            new(AdminInsightRow.Label("heavy_buffering"), AdminText.Count(totals.HeavyBuffering),
                unverified > 0 ? AppText.Get("web.admin.insights.problems.card.webUnverified", ("amount", ProblemPage.Amount(unverified)),
                    ("count", AdminText.Count(unverified))) : "", selectable && totals.HeavyBuffering > 0 ? "heavy_buffering" : null,
                Hint: unverified > 0 ? AppText.Get("web.admin.insights.problems.unverifiedTooltip") : null),
            new(AdminInsightRow.Label("ended_before_picture"), AdminText.Count(totals.EndedBeforePicture), notCounted,
                selectable && totals.EndedBeforePicture > 0 ? "ended_before_picture" : null),
            new(AdminInsightRow.Label("not_supported"), AdminText.Count(refused.NotSupported), notCounted,
                selectable && refused.NotSupported > 0 ? "not_supported" : null, reasons),
        ];
        EmptyText = coverage switch
        {
            { Sessions: 0 } => AppText.Get("web.admin.insights.problems.empty.noSessions"),
            { ReportingSessions: 0 } => AppText.Get("web.admin.insights.problems.empty.noReports"),
            _ => AppText.Get("web.admin.insights.problems.empty.noProblems"),
        };
        Coverage = coverage is { Sessions: > 0, ReportsSince: { } since }
            ? AppText.Get("web.admin.insights.problems.coverage", ("sessions_amount", ProblemPage.Amount(sessions)),
                ("pictured", AdminText.Count(coverage.PicturedSessions)), ("sessions", AdminText.Count(sessions)),
                ("unreported_amount", ProblemPage.Amount(coverage.UnreportedSessions)), ("unreported", AdminText.Count(coverage.UnreportedSessions)),
                ("date", DateText.MediumDate(TimeZoneInfo.ConvertTime(since, zone).DateTime)))
            : "";
        Policy = refused.Policy > 0 ? AppText.Get("web.admin.insights.problems.policyRefusals", ("policy", AdminText.Count(refused.Policy))) : "";
        ShowRetention = report.From < coverage?.RefusalsSince;
    }
}
