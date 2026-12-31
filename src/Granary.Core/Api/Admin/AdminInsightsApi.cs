using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

/// <summary>Admin → Insights → Problems, including the history detail opened from a problem session.</summary>
public sealed class AdminInsightsApi(SiloHttp http)
{
    private const string Root = "api/v2/admin/insights/";

    public Task<AdminInsightsCapabilities> CapabilitiesAsync(AdminActor actor, CancellationToken cancellationToken) =>
        http.GetAsAccountProfileAsync(actor.Server, Root + "capabilities", actor.AccountId, actor.ProfileId,
            AdminJsonContext.Default.AdminInsightsCapabilities, cancellationToken);

    internal Task<AdminProblemsReport> ProblemsAsync(AdminActor actor, QueryBuilder query, bool paged, CancellationToken cancellationToken) =>
        http.GetAsAccountProfileAsync(actor.Server, Root + (paged ? "problems/page" : "problems") + query, actor.AccountId,
            actor.ProfileId, AdminJsonContext.Default.AdminProblemsReport, cancellationToken);

    internal Task<AdminProblemSession> SessionAsync(AdminActor actor, string id, CancellationToken cancellationToken) =>
        http.GetAsAccountProfileAsync(actor.Server, "api/v2/admin/playback-history/" + Uri.EscapeDataString(id),
            actor.AccountId, actor.ProfileId, AdminJsonContext.Default.AdminProblemSession, cancellationToken);
}

public sealed record AdminInsightsCapabilities(bool Available, bool Problems, bool ProblemsPage, bool? Allowed, bool Downloads = false);

/// <summary>Shared shape of the capped Problems read and the paged read. Only the latter supplies the timeline.</summary>
public sealed record AdminProblemsReport
{
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public string? Tz { get; init; }
    public AdminProblemCoverage? Coverage { get; init; }
    public AdminProblemTotals? Totals { get; init; }
    public IReadOnlyList<AdminProblemReason> NotSupportedReasons { get; init => field = value ?? []; } = [];
    public IReadOnlyList<AdminProblemDay>? Timeline { get; init; }
    public IReadOnlyList<AdminProblemGroup> Groups { get; init => field = value ?? []; } = [];
    public IReadOnlyList<AdminProblem> Problems { get; init => field = value ?? []; } = [];
    public IReadOnlyList<AdminRefusal> Refusals { get; init => field = value ?? []; } = [];
    public AdminPageInfo? GroupsPage { get; init; }
    public AdminPageInfo? ProblemsPage { get; init; }
    public AdminPageInfo? RefusalsPage { get; init; }
    public long? GroupsTotal { get; init; }
    public long? ProblemsTotal { get; init; }
    public long? RefusalsTotal { get; init; }
    public long GroupsBefore { get; init; }
    public long ProblemsBefore { get; init; }
    public long RefusalsBefore { get; init; }
    public bool GroupsTruncated { get; init; }
    public bool ProblemsTruncated { get; init; }
    public bool RefusalsTruncated { get; init; }
}

public sealed record AdminProblemCoverage(long Sessions, long ReportingSessions, long PicturedSessions, long UnreportedSessions,
    long UnverifiedWebSessions, DateTimeOffset? ReportsSince, DateTimeOffset? RefusalsSince);

public sealed record AdminProblemTotals(long Problems, long FailedStarts, long HeavyBuffering, long EndedBeforePicture, AdminRefusalTotals? RefusedStarts);

public sealed record AdminRefusalTotals(long Fault, long NotSupported, long Policy);

public sealed record AdminProblemReason(string Reason, long Count, IReadOnlyList<string>? Clients);

public sealed record AdminProblemDay(DateOnly Date, long FailedStarts, long HeavyBuffering, long EndedBeforePicture, long Fault, long NotSupported, long Policy);

public sealed record AdminProblemGroup(string Key, long Sessions, long PicturedSessions, long FailedStarts, long EndedBeforePicture,
    long HeavyBuffering, long UnverifiedWebSessions, long RefusedStarts);

public sealed record AdminProblem(string Kind, string? SessionId, string? MediaItemId, string? Title, string? SeriesTitle, int? SeasonNumber,
    int? EpisodeNumber, string? UserName, string? ProfileName, string? ClientName, string? DevicePlatform, string? DeviceModel,
    string? PlayMethod, DateTimeOffset? StartedAt, DateTimeOffset? EndedAt, long PlayedMs, long StallTotalMs,
    string? EndReason, string? FailureClassification, string? ClientVersion = null, string? ClientBuild = null);

public sealed record AdminRefusal(string Kind, string? MediaItemId, string? Title, string? UserName, string? ProfileName, string? ClientName,
    string? DevicePlatform, string? DeviceModel, string? Reason, long Count, DateTimeOffset? LastAt,
    string? ClientVersion = null, string? ClientBuild = null);

public sealed record AdminProblemSession(string SessionId, string? MediaTitle, string? Username, string? ProfileName,
    string? ClientName, string? ClientVersion, string? DevicePlatform, string? LibraryName, DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt, double? PlayedSeconds, double? PausedSeconds, double? EndPositionSeconds, string? EndReason,
    string? PlayMethod, string? SourceVideoCodec, string? SourceResolution, string? SourceAudioCodec, string? SourceContainer,
    string? TargetVideoCodec, string? TargetResolution, string? TargetAudioCodec, string? OutputContainer,
    string? VideoDecision, string? AudioDecision, IReadOnlyList<string>? AdaptationReasons, string? ClientBuild = null,
    string? MediaTransport = null);
