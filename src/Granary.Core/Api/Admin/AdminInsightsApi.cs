using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

/// <summary>Admin → Insights → Problems. The two lists have separate cursors and share the report's time window.</summary>
public sealed class AdminInsightsApi(SiloHttp http)
{
    private const string Root = "api/v2/admin/insights/";

    public Task<AdminInsightsCapabilities> CapabilitiesAsync(AdminActor actor, CancellationToken cancellationToken) =>
        http.GetAsAccountProfileAsync(actor.Server, Root + "capabilities", actor.AccountId, actor.ProfileId,
            AdminJsonContext.Default.AdminInsightsCapabilities, cancellationToken);

    public Task<AdminProblemsReport> ProblemsAsync(AdminActor actor, string range, string? zone, bool paged, bool refresh,
        string? problemsCursor, string? refusalsCursor, CancellationToken cancellationToken)
    {
        var query = new QueryBuilder().Add("range", range).Add("tz", zone).AddFlag("refresh", refresh);
        if (paged)
        {
            query.Add("groups_limit", 1).Add("problems_limit", 20).Add("refusals_limit", 20)
                .Add("problems_cursor", problemsCursor).Add("refusals_cursor", refusalsCursor);
        }
        return http.GetAsAccountProfileAsync(actor.Server, Root + (paged ? "problems/page" : "problems") + query, actor.AccountId,
            actor.ProfileId, AdminJsonContext.Default.AdminProblemsReport, cancellationToken);
    }
}

public sealed record AdminInsightsCapabilities(bool Available, bool Problems, bool ProblemsPage, bool? Allowed);

public sealed record AdminProblemsReport
{
    public AdminProblemTotals? Totals { get; init; }
    public IReadOnlyList<AdminProblem> Problems { get; init => field = value ?? []; } = [];
    public IReadOnlyList<AdminRefusal> Refusals { get; init => field = value ?? []; } = [];
    public AdminPageInfo? ProblemsPage { get; init; }
    public AdminPageInfo? RefusalsPage { get; init; }
    public bool ProblemsTruncated { get; init; }
    public bool RefusalsTruncated { get; init; }
}

public sealed record AdminProblemTotals(long Problems, long FailedStarts, long HeavyBuffering, long EndedBeforePicture, AdminRefusalTotals? RefusedStarts);

public sealed record AdminRefusalTotals(long Fault, long NotSupported, long Policy);

public sealed record AdminProblem(string Kind, string? Title, string? SeriesTitle, string? UserName, string? ProfileName,
    string? ClientName, string? DevicePlatform, string? DeviceModel, string? PlayMethod, DateTimeOffset? StartedAt, DateTimeOffset? EndedAt,
    long PlayedMs, long StallTotalMs, string? EndReason, string? FailureClassification);

public sealed record AdminRefusal(string Kind, string? Title, string? UserName, string? ProfileName, string? ClientName,
    string? DevicePlatform, string? DeviceModel, string? Reason, long Count, DateTimeOffset? LastAt);
