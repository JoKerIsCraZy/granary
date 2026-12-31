using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

public sealed record DownloadStorage(IReadOnlyList<StorageLocation> Locations, int CacheHours, long DefaultBudgetBytes,
    int DiskCeilingPercent, long FreedLast30DaysBytes, int PreparingJobs, int StaleDeviceDays);

public sealed record StorageLocation
{
    public string Key { get; init; } = "";
    public string Kind { get; init; } = "";
    public string? NodeId { get; init; }
    public string Name { get; init; } = "";
    public string? Dir { get; init; }
    public string? PendingDir { get; init; }
    public string? DirSource { get; init; }
    public string? BudgetSource { get; init; }
    public long BudgetBytes { get; init; }
    public long InUseBytes { get; init; }
    public long InUseFiles { get; init; }
    public long CachedBytes { get; init; }
    public long CachedFiles { get; init; }
    public long UntrackedBytes { get; init; }
    public long UntrackedFiles { get; init; }
    public long StaleWaitingBytes { get; init; }
    public long WaitingDownloads { get; init; }
    public long CleanupBacklog { get; init; }
    public bool ReplicasDisagree { get; init; }
    public bool Enabled { get; init; }
    public bool Online { get; init; }
    public bool StorageFull { get; init; }
    public DateTimeOffset? LastHealthCheck { get; init; }
    public DateTimeOffset? ReconciledAt { get; init; }
    public DiskReading? Usage { get; init; }

    public bool Offline => Kind == "node" && !Online;
}

public sealed record DiskReading
{
    public long Bytes { get; init; }
    public long Files { get; init; }
    public long PartialBytes { get; init; }
    public long PartialFiles { get; init; }
    public long OtherBytes { get; init; }
    public long FsTotalBytes { get; init; }
    public long FsUsedBytes { get; init; }
    public string? FsType { get; init; }
    public bool Ephemeral { get; init; }
    public bool SharesScratch { get; init; }
    public bool Stale { get; init; }
    public string? Error { get; init; }
    public DateTimeOffset? MeasuredAt { get; init; }
}

public sealed record DownloadNode(string Id, string? ConfigEtag, string? DownloadArtifactDirOverride,
    long? DownloadArtifactMaxBytesOverride);

public sealed record PreparedFile
{
    public string Id { get; init; } = "";
    public string? Title { get; init; }
    public string? Location { get; init; }
    public string? LocationName { get; init; }
    public string State { get; init; } = "";
    public string Format { get; init; } = "";
    public string? Container { get; init; }
    public string? VideoCodec { get; init; }
    public string? AudioCodec { get; init; }
    public string? Resolution { get; init; }
    public int? BitrateKbps { get; init; }
    public int? Year { get; init; }
    public int? SeasonNumber { get; init; }
    public int? EpisodeNumber { get; init; }
    public string? EpisodeTitle { get; init; }
    public long Bytes { get; init; }
    public long Downloading { get; init; }
    public long Waiting { get; init; }
    public long Finished { get; init; }
    public long StaleWaiting { get; init; }
    public WaitingDevice? OldestWaiting { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public DateTimeOffset? LastUsedAt { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }

    public bool Deletable => State is "cached" or "in_use";
}

public sealed record WaitingDevice(string? DeviceName, string? Username, DateTimeOffset? LastSeenAt);

public sealed record CopyDevice(string UserId, string ProfileId, string DeviceId, string Username, string ProfileName,
    string DeviceName, string Platform, long Copies, long BytesOnDevice, int Waiting, int Finished, int Failed, int Revoked,
    int Monitors, bool Stale, DateTimeOffset? LastSeenAt)
{
    public (string User, string Profile, string Device) Identity => (UserId, ProfileId, DeviceId);
}

public sealed record CopyEntry(string Id, string UserId, string ProfileId, string DeviceId, string Status, string? Title,
    CopyEpisode? Episode, string? Quality, string? EffectiveQuality, string? DeliveryFormat, long FileSize,
    int TargetBitrateKbps, string? LocationName, DateTimeOffset? CreatedAt, DateTimeOffset? UpdatedAt);

public sealed record CopyEpisode(int SeasonNumber, int EpisodeNumber, string? Title);

public sealed record StorageEvent(string Id, string Reason, string? Detail, string? Location, string? LocationName,
    StorageAccount? Account, StorageAccount? Actor, long Bytes, int Count, string[]? Titles, DateTimeOffset? OccurredAt);

public sealed record StorageAccount(string Id, string Username);

// Reuse the indicator's queue and event records. A progress update replaces only the reading on its own job.
public sealed partial record AdminDownloadPreparation
{
    // Assigned by the admin page after decoding, never sent to the server. Copies retain their visit.
    internal object? VisitIdentity { get; init; }
    public string? MediaType { get; init; }
    public string? EpisodeName { get; init; }
    public int? QueuePosition { get; init; }
    public string? Error { get; init; }
    public int Attempts { get; init; }
    public int MaxAttempts { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? PausedAt { get; init; }
    public DateTimeOffset? FailedAt { get; init; }
    public DateTimeOffset? NextRetryAt { get; init; }
    public bool ProgressUnavailable { get; init; }
    public string? LogSessionId { get; init; }
    public PreparationSource? Source { get; init; }
    public IReadOnlyList<PreparationRequester> Requesters { get; init => field = value ?? []; } = [];
}

public sealed partial record AdminDownloadPreparationOutput
{
    public string? AudioCodec { get; init; }
    public bool AllAudioTracks { get; init; }
    public string? Container { get; init; }
    public int? BitrateKbps { get; init; }
    public string? ToneMapSourceKind { get; init; }
    public string? ToneMapMode { get; init; }
}

public sealed partial record AdminDownloadPreparationProgress
{
    public DateTimeOffset? UpdatedAt { get; init; }
}

public sealed record PreparationSource(string? VideoCodec, string? Container, string? Resolution, long FileSize,
    int? BitrateKbps, bool Hdr, double DurationSeconds, PreparationTrack[]? AudioTracks);

public sealed record PreparationTrack(string? Codec, int? Channels, string? Language);
public sealed record PreparationRequester(string UserId, string? Username, string? ProfileName, string? DeviceId,
    string? DeviceName, string? DevicePlatform, string Status);

internal sealed record PreparationLog(string? Message, DateTimeOffset? Timestamp, JsonElement Attrs);

internal sealed record DownloadPage<T>(IReadOnlyList<T> Items, PageInfo? Page);
internal sealed record JobActionBody(string[] Ids);
internal sealed record DeleteFilesBody(string[] Ids, bool IncludeInUse);
internal sealed record RevokeIdsBody(string[] Ids, string Reason);
internal sealed record RevokeDeviceBody(string UserId, string ProfileId, string DeviceId, bool PauseMonitors, string Reason);
internal sealed record RevokeResult(int Revoked, long Bytes, int PausedMonitors, string[]? DownloadIds);
internal sealed record CleanupResult(long FreedBytes);
internal sealed record UntrackedResult(long Bytes, int Files, int FailedFiles);
internal sealed record ActionOutcomes(IReadOnlyList<DownloadOutcome> Results);
internal sealed record DownloadOutcome(string Id, string Outcome, long Bytes);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(DownloadStorage))]
[JsonSerializable(typeof(DownloadNode))]
[JsonSerializable(typeof(DownloadPage<DownloadNode>), TypeInfoPropertyName = "Nodes")]
[JsonSerializable(typeof(DownloadPage<PreparedFile>), TypeInfoPropertyName = "Files")]
[JsonSerializable(typeof(DownloadPage<CopyDevice>), TypeInfoPropertyName = "Devices")]
[JsonSerializable(typeof(DownloadPage<CopyEntry>), TypeInfoPropertyName = "Entries")]
[JsonSerializable(typeof(DownloadPage<StorageEvent>), TypeInfoPropertyName = "History")]
[JsonSerializable(typeof(DownloadPage<PreparationLog>), TypeInfoPropertyName = "Logs")]
[JsonSerializable(typeof(JobActionBody))]
[JsonSerializable(typeof(DeleteFilesBody))]
[JsonSerializable(typeof(RevokeDeviceBody))]
[JsonSerializable(typeof(RevokeIdsBody))]
[JsonSerializable(typeof(RevokeResult))]
[JsonSerializable(typeof(ActionOutcomes))]
[JsonSerializable(typeof(CleanupResult))]
[JsonSerializable(typeof(UntrackedResult))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class AdminDownloadsJsonContext : JsonSerializerContext;
