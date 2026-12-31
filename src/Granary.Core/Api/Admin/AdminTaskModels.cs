using System.Globalization;
using System.Text.Json.Serialization;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

/// <summary>Sunday is day zero. Silo omits it, even on a weekly trigger. The time belongs to the server.</summary>
public sealed record TaskTrigger(string Type, long? IntervalMs = null, int? DayOfWeek = null, string? TimeOfDay = null, long? MaxRuntimeMs = null)
{
    public const long Maximum = 9_223_372_036_854;

    [JsonIgnore]
    public bool Valid => MaxRuntimeMs is null or (>= 0 and <= Maximum) && Type switch
    {
        "interval" => IntervalMs is >= 1 and <= Maximum,
        "daily" => HasTime,
        "weekly" => (DayOfWeek ?? 0) is >= 0 and <= 6 && HasTime,
        "startup" => true,
        _ => false,
    };

    private bool HasTime => TimeOnly.TryParseExact(TimeOfDay, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
}

public sealed record TaskExecution(string Id, string TaskKey, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt, long DurationMs,
    string Status, string? StopReason, long? MaxRuntimeMs, IReadOnlyList<TaskStep>? Steps, TaskMarkerResult? ResultData);

public sealed record TaskStep(string Name, string Status);
public sealed record TaskMarkerResult(long Failed);

public sealed record TaskMetrics(long Total, long Due, long Leased, DateTimeOffset? OldestDueAt, DateTimeOffset? OldestLeaseExpiresAt,
    IReadOnlyList<TaskReason>? ReasonCounts, IReadOnlyList<TaskBucket>? AttemptBuckets, IReadOnlyList<TaskSample>? DueSamples,
    IReadOnlyList<TaskSample>? RecentErrors);

public sealed record TaskReason(string Reason, long Count);
public sealed record TaskBucket(string Label, long Count);
public sealed record TaskSample(string Type, string Title, string? SeriesTitle, int? SeasonNumber, int? EpisodeNumber, long AttemptCount,
    DateTimeOffset? LastAttemptAt, DateTimeOffset? NextRefreshAt);

internal sealed record TaskExecutions(IReadOnlyList<TaskExecution> Items, PageInfo? Page);
internal sealed record TaskSchedule(string TaskKey, IReadOnlyList<TaskTrigger> Triggers);
internal sealed record TaskScheduleBody(IReadOnlyList<TaskTrigger> Triggers);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TaskSchedule))]
[JsonSerializable(typeof(TaskScheduleBody))]
[JsonSerializable(typeof(TaskExecutions))]
[JsonSerializable(typeof(TaskMetrics))]
[JsonSerializable(typeof(AdminTask))]
internal sealed partial class TasksJsonContext : JsonSerializerContext;
