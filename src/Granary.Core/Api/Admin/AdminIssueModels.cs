using Granary.Core.Api.Issues;

namespace Granary.Core.Api.Admin;

/// <summary>Admin-only data, including other people's descriptions, playback diagnostics and relay results.</summary>
public sealed record AdminIssue : IssueSummary
{
    public int ReportCount { get; init; }

    public string? LatestDescription { get; init; }

    public string? PosterUrl { get; init; }

    public AdminIssueTracker? Tracker { get; init; }

    public IReadOnlyList<AdminIssueReport> Reports { get; init => field = value ?? []; } = [];

    public IReadOnlyList<AdminIssueActivity> Activity { get; init => field = value ?? []; } = [];

    public IReadOnlyList<AdminIssueFile> Files { get; init => field = value ?? []; } = [];

    public IReadOnlyList<string> FolderPaths { get; init => field = value ?? []; } = [];
}

public sealed record AdminIssueCounts(bool Enabled, int Open, int Resolved, int Dismissed);

public sealed record AdminIssueTracker(string State, string? ExternalId, string? ExternalUrl, string? LastError, DateTimeOffset? SyncedAt);

public sealed record AdminIssueActivity : IssueActivity
{
    public string? Audience { get; init; }

    public string? ReportId { get; init; }

    public string? RelayState { get; init; }
}

public sealed record AdminIssueFile(string? FilePath, string? Label, string? LibraryName, bool Present);

public sealed record AdminIssueReport(string Id, string? ReporterName, string? Description, long? PositionMs, DateTimeOffset? CreatedAt,
    string? RelayState, AdminIssuePlayback? PlaybackContext, AdminIssueObservations? ClientObservations);

public sealed record AdminIssueObservations(int? SubtitleDelayMs, long? DroppedFrames, string? DecodeEngine);

public sealed record AdminIssueSubtitle(string? Language, string? Codec, string? Format);

public sealed record AdminIssuePlayback
{
    public string? SessionId { get; init; }

    public bool Ended { get; init; }

    public string? PlayMethod { get; init; }

    public string? ClientName { get; init; }

    public string? ClientVersion { get; init; }

    public string? ClientBuild { get; init; }

    public string? DevicePlatform { get; init; }

    public IReadOnlyList<string> AdaptationReasons { get; init => field = value ?? []; } = [];

    public int? AudioTrackIndex { get; init; }

    public string? TargetResolution { get; init; }

    public string? TargetVideoCodec { get; init; }

    public string? TargetAudioCodec { get; init; }

    public int? TargetBitrateKbps { get; init; }

    public string? OutputContainer { get; init; }

    public string? OutputProtocol { get; init; }

    public string? HardwareAccel { get; init; }

    public string? ToneMapMode { get; init; }

    public string? PlanId { get; init; }

    public string? VideoDecision { get; init; }

    public string? AudioDecision { get; init; }

    public string? EndReason { get; init; }

    public AdminIssueSubtitle? Subtitle { get; init; }
}

internal sealed record AdminIssueChange(string Status, string? Note);

internal sealed record AdminIssueReply(string Body, string? ReportId);
