using Granary.Core.Auth;

namespace Granary.Core.Api.Issues;

/// <summary>The sign-in a report belongs to. A profile id alone can also belong to a different account on this server.</summary>
public sealed record IssueReporter(string ServerId, Uri Server, string? AccountId, string ProfileId)
{
    public static IssueReporter? Of(ISessionManager session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.State == SessionState.Ready && session.ActiveServer is { } server && session.ProfileId is { Length: > 0 } profile
            ? new IssueReporter(server.Id, server.BaseUri, session.Account?.Id, profile)
            : null;
    }
}

/// <summary>
/// <c>GET /api/v2/issues/status</c> (docs/api-contract.md, 7.20): whether the viewer may report issues with titles now. Read before
/// showing "Report an issue".
/// </summary>
public sealed record IssueFeatureStatus
{
    /// <summary><c>available</c>, or <c>disabled</c> while an administrator turned reporting off.</summary>
    public string State { get; init; } = "";

    /// <summary>The viewer may report.</summary>
    public bool Allowed { get; init; }

    /// <summary>The viewer may write a comment on a report whose title is still available.</summary>
    public bool CommentsSupported { get; init; }

    /// <summary>The categories in display order; null when the answer named none.</summary>
    public IReadOnlyList<string>? Categories { get; init; }

    /// <summary>New issues also go to an outside issue tracker, with the reporter's words and profile name.</summary>
    public bool SharedWithTracker { get; init; }

    /// <summary>The viewer can report on this server now, as the web's <c>canReportIssues</c>.</summary>
    public bool CanReport => State == "available" && Allowed;
}

/// <summary>The categories a report can name (silo-server <c>internal/issues/types.go</c>).</summary>
public static class IssueCategories
{
    public const string Video = "video";
    public const string Audio = "audio";
    public const string Subtitles = "subtitles";
    public const string Metadata = "metadata";
    public const string Version = "version";
    public const string Other = "other";

    private static readonly string[] Known = [Video, Audio, Subtitles, Metadata, Version, Other];

    /// <summary>A category this client knows; any other reads as <see cref="Other"/>, as the web's <c>knownIssueCategory</c>.</summary>
    public static string KnownOrOther(string? value) => Array.IndexOf(Known, value) >= 0 ? value! : Other;
}

/// <summary>What a report is about: a movie, series, season or episode by its content id.</summary>
public sealed record IssueTargetRef(string Kind, string ContentId);

/// <summary>The three measurements a player report may include (silo-server <c>internal/apiv2/issues.go</c>).</summary>
public sealed record IssueClientObservations(int? SubtitleDelayMs, long? DroppedFrames, string DecodeEngine);

/// <summary>The body of <c>POST /api/v2/issues</c>; members left null are left out.</summary>
public sealed record IssueReportCreate
{
    /// <summary>The longest description a report may carry.</summary>
    public const int DescriptionMax = 2000;

    /// <summary>The client's id for this report: a repeat with it answers the report the first try made.</summary>
    public required string SubmissionId { get; init; }

    public required IssueTargetRef Target { get; init; }

    public required string Category { get; init; }

    public string? Description { get; init; }

    /// <summary>The version, for a movie or episode; null for all versions.</summary>
    public string? MediaFileId { get; init; }

    /// <summary>The moment in the title when the viewer opened the player report.</summary>
    public long? PositionMs { get; init; }

    public string? PlaybackSessionId { get; init; }

    public IssueClientObservations? ClientObservations { get; init; }
}

/// <summary>The report the server made; Granary reads only what says it went through.</summary>
public sealed record IssueReport
{
    public string Id { get; init; } = "";

    public string IssueId { get; init; } = "";

    public string Status { get; init; } = "";

    public string Category { get; init; } = "";
}
