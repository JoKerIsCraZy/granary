using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Issues;

/// <summary>The acting profile that opened its reports. Report ids are private to it.</summary>
public sealed record IssueOwner(string ServerId, Uri Server, string AccountId, string ProfileId);

public sealed record IssuePage<T>
{
    public IReadOnlyList<T> Items { get; init => field = value ?? []; } = [];

    public PageInfo? Page { get; init; }
}

public sealed record IssueTitle(string Kind, string ContentId, string? Title, int? SeasonNumber, int? EpisodeNumber, string? EpisodeTitle, int? Year);

public sealed record IssueVersion(string? Label, string? Resolution);

/// <summary>Fields common to a report and the problem administrators manage. Their ids belong to different endpoints.</summary>
public abstract record IssueSummary
{
    public string Id { get; init => field = value ?? ""; } = "";

    public string Status { get; init => field = value ?? ""; } = "";

    public string Category { get; init => field = value ?? ""; } = "";

    public IssueTitle? Target { get; init; }

    public IssueVersion? Version { get; init; }

    public string? ResolutionNote { get; init; }

    public DateTimeOffset? CreatedAt { get; init; }

    public DateTimeOffset? UpdatedAt { get; init; }

    public DateTimeOffset? ResolvedAt { get; init; }
}

/// <summary>Only the activity the server addressed to this profile.</summary>
public record IssueActivity
{
    public string? Kind { get; init; }

    public string? Author { get; init; }

    public string? AuthorName { get; init; }

    public string? Body { get; init; }

    public string? StatusTo { get; init; }

    public DateTimeOffset? CreatedAt { get; init; }
}

/// <summary>GET /issues/{id}. A receipt is for a title this viewer can no longer open.</summary>
public sealed record ViewerIssue : IssueSummary
{
    public bool Receipt { get; init; }

    public string? Description { get; init; }

    public long? PositionMs { get; init; }

    public bool PlaybackAttached { get; init; }

    public bool CommentsSharedWithTracker { get; init; }

    public IReadOnlyList<IssueActivity> Activity { get; init => field = value ?? []; } = [];
}

internal sealed record IssueComment(string Body, bool? TrackerDisclosureShown);
