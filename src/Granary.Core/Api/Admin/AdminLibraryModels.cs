using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

/// <summary>The administration projection of GET libraries, including form fields absent from the dashboard.</summary>
public sealed record ManagedLibrary
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Type { get; init; } = "";
    public string[] Paths { get; init; } = [];
    public bool Enabled { get; init; }
    public int SortOrder { get; init; }
    public string MetadataLanguage { get; init => field = value ?? "en"; } = "en";
    public bool AutoTranslateMetadata { get; init; }
    public bool ChapterThumbnailsEnabled { get; init; }
    public bool ChapterThumbnailsSupported { get; init; }
    public bool IntroDetectionEnabled { get; init; }
    public bool TrickplayEnabled { get; init; }
    public bool TrickplaySupported { get; init; }
    public bool TrickplayGenerate { get; init; } = true;
    public bool DialogueProcessingEnabled { get; init; }
    public bool BoxSetsEnabled { get; init; }
    public int BoxSetMinMovies { get; init; } = 2;
    public bool BoxSetsInSearch { get; init; } = true;
    public string[] TrailerKinds { get; init => field = value ?? []; } = [];
    public bool RealtimeMonitoring { get; init; }
    public string EpisodeOrderProvider { get; init => field = value ?? ""; } = "";
    public string? PosterUrl { get; init; }
    public DateTimeOffset? LastScannedAt { get; init; }
    public string? ScanWarningCode { get; init; }
    public string? ScanWarningMessage { get; init; }
    public DateTimeOffset? ScanWarningAt { get; init; }
    public bool CanClean => ScanWarningCode is "empty_root" or "dead_root";
}

public sealed record LibrarySupport(bool Allowed, string State, bool BoxSets, bool EpisodeOrdering, bool IgnoreUnmatched,
    bool RealtimeMonitoring, bool Trickplay, bool TrickplaySidecars, bool TrickplaySupported, bool UnlinkedEpisodeFiles);

public sealed record LibraryMonitor(string LibraryId, string State, string? Backend, string? Detail, long Directories,
    bool Enabled, DateTimeOffset? UpdatedAt);

internal sealed record LibraryMonitoring(bool ServerEnabled, LibraryMonitor[] Libraries);

public sealed record LibraryPreviews(string LibraryId, long Ready, long Pending, long Running, long Unusable, long AwaitingSidecar,
    long SheetBytes, bool TrickplayGenerate);

public sealed record LibraryMount(string LibraryId, string LibraryName, bool Healthy, string Status, string? Summary,
    LibraryRootCheck[] Roots, DateTimeOffset? CheckedAt);

public sealed record LibraryRootCheck(string Path, bool Reachable, bool SuspectEmpty, string? ErrorCode, string? ErrorMessage);

public sealed record LibraryJob
{
    public string Id { get; init; } = "";
    public string Kind { get; init; } = "";
    public string State { get; init; } = "";
    public string? LibraryId { get; init; }
    public string? LibraryName { get; init; }
    public bool Terminal { get; init; }
    public bool Cancelable { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public LibraryJobProgress? Progress { get; init; }
    public LibraryJobFailure? Failure { get; init; }
    public RefreshResult? RefreshResult { get; init; }
    public string? Owner => LibraryId ?? RefreshResult?.LibraryId;
}

public sealed record LibraryJobProgress(long Current, long Total, string Unit);
public sealed record LibraryJobFailure(string? Title, string? Detail);
public sealed record RefreshResult(string LibraryId, long Refreshed, long Failed);
public sealed record LibraryFolder(string Name, string Path);
public sealed record FolderPage(string Path, string Parent, IReadOnlyList<LibraryFolder> Items, PageInfo? Page);
public sealed record LibraryProvider(string PluginInstallationId, string CapabilityId, string ProviderSlug, bool Enabled,
    int Priority, bool Local);
public sealed record LibraryProviderLevel(string ContentLevel, LibraryProvider[] Entries);
public sealed record LibraryProviders(LibraryProviderLevel[] Levels);
public sealed record LibraryTranslation(string Id, string Status, string TargetLanguage, double Progress,
    string? ProgressMessage, string? ErrorMessage, long FieldsDone, long FieldsTotal);
internal sealed record LibraryTranslations(LibraryTranslation[] Jobs);
internal sealed record TranslationInput(string TargetLanguage);

internal sealed record LibraryPageResult<T>(IReadOnlyList<T> Items, PageInfo? Page, long? Total);
internal sealed record LibraryOrderEntry(string Id, int Position);
internal sealed record LibraryOrdering(LibraryOrderEntry[] Entries);
internal sealed record LibraryScanRequest(string LibraryId);
internal sealed record LibraryScanResponse(string LibraryId, string? Mode, string? Status, int Cancelled);
internal sealed record LibraryRefreshRequest(string Mode);
internal sealed record LibraryCleanupResult(string Status, string? Message);
internal sealed record LibraryProviderWrite(string PluginInstallationId, string CapabilityId, int Priority, bool Enabled);
internal sealed record LibraryLevelWrite(string ContentLevel, LibraryProviderWrite[] Entries);
internal sealed record LibraryChainWrite(LibraryLevelWrite[] Levels);

// Omitted fields and explicit false have different meanings, especially on older Silo releases.
internal sealed record LibraryWrite(string Name, string Type, string[] Paths, string MetadataLanguage, bool? Enabled,
    bool? AutoTranslateMetadata, bool ChapterThumbnailsEnabled, bool IntroDetectionEnabled, bool? TrickplayEnabled,
    bool? TrickplayGenerate, bool? DialogueProcessingEnabled, bool? BoxSetsEnabled, int? BoxSetMinMovies,
    bool? BoxSetsInSearch, string[] TrailerKinds, bool RealtimeMonitoring, string? EpisodeOrderProvider,
    LibraryChainWrite? Providers);

public sealed record LibraryHealthQuery(string Area, string? Search = null, bool Ignored = false, string? LibraryId = null);

/// <summary>Shared fields of the catalog health lists, kept in their original string ID space.</summary>
public sealed record CatalogIssue
{
    public string LibraryId { get; init; } = "";
    public string? LibraryName { get; init; }
    public string? ContentId { get; init; }
    public string? ContentType { get; init; }
    public string? Title { get; init; }
    public int Year { get; init; }
    public string? FileId { get; init; }
    public string? FilePath { get; init; }
    public string? RootPath { get; init; }
    public string? SampleFilePath { get; init; }
    public string? Provider { get; init; }
    public string? ProviderId { get; init; }
    public string? State { get; init; }
    public string? Status { get; init; }
    public string? Reason { get; init; }
    public string? InferredType { get; init; }
    public string? TypeConfidence { get; init; }
    public DateTimeOffset? FirstSeenAt { get; init; }
    public DateTimeOffset? LastSeenAt { get; init; }
    public long ObservedFileCount { get; init; }
    public long FileCount { get; init; }
    public string? TmdbId { get; init; }
    public string? TvdbId { get; init; }
    public string? ImdbId { get; init; }
    public JsonElement EvidenceJson { get; init; }
    public LibraryRootOverride? ActiveOverride { get; init; }
}

public sealed record LibraryRootOverride(string? ForcedType = null, string? ForcedTitle = null, int? ForcedYear = null,
    string? ForcedTmdbId = null, string? ForcedTvdbId = null, string? ForcedImdbId = null, string? Note = null);

internal sealed record RootInput(string LibraryId, string RootPath, string? ForcedType, string? ForcedTitle, int? ForcedYear,
    string? ForcedTmdbId, string? ForcedTvdbId, string? ForcedImdbId, string? Note);

public sealed record CatalogBacklog(string LibraryId, long TotalCount, long PendingCount, long ParkedCount, long MovieCount,
    long SeriesCount, long RawFileCount);

public sealed record BacklogEntry(string LibraryId, string? State, string? FilePath, string? ObservedRootPath, string? BaseTitle,
    int AttemptCount, string? FailureKind, string? LastError, DateTimeOffset? AvailableAt, DateTimeOffset? LastAttemptedAt);
internal sealed record BacklogPage(string LibraryId, BacklogEntry[] Movies, BacklogEntry[] Series, BacklogEntry[] RawFiles, PageInfo? Page);
internal sealed record BacklogAction(string LibraryId, string Status, CatalogBacklog Queue);

public sealed record LibraryMatch(string Title, string? OriginalTitle, int Year, string? Overview, string[]? Sources,
    Dictionary<string, string> ProviderIds);
internal sealed record MatchRequest(string? LibraryId, string Title, int? Year, int Limit, Dictionary<string, string>? ProviderIds);
internal sealed record LibraryMatches(LibraryMatch[] Candidates, bool Truncated);
internal sealed record ApplyMatch(string? LibraryId, Dictionary<string, string> ProviderIds);
internal sealed record MatchResult(string ContentId, bool Updated);

internal sealed record LibraryAiCapability(bool Allowed, string State, string? TextProvider);
internal sealed record LibraryAiProviders(LibraryAiProvider[] Providers);
internal sealed record LibraryAiProvider(string Name, string[] UsedBy);

[JsonSerializable(typeof(LibraryAiCapability))]
[JsonSerializable(typeof(LibraryAiProviders))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LibraryPageResult<ManagedLibrary>), TypeInfoPropertyName = "Libraries")]
[JsonSerializable(typeof(LibraryPageResult<LibraryPreviews>), TypeInfoPropertyName = "Previews")]
[JsonSerializable(typeof(LibraryPageResult<LibraryJob>), TypeInfoPropertyName = "Jobs")]
[JsonSerializable(typeof(LibraryPageResult<CatalogIssue>), TypeInfoPropertyName = "Issues")]
[JsonSerializable(typeof(LibraryPageResult<CatalogBacklog>), TypeInfoPropertyName = "Queues")]
[JsonSerializable(typeof(ManagedLibrary))]
[JsonSerializable(typeof(LibraryOrdering))]
[JsonSerializable(typeof(LibrarySupport))]
[JsonSerializable(typeof(LibraryScanRequest))]
[JsonSerializable(typeof(LibraryScanResponse))]
[JsonSerializable(typeof(AdminTask))]
[JsonSerializable(typeof(LibraryMonitoring))]
[JsonSerializable(typeof(LibraryCleanupResult))]
[JsonSerializable(typeof(LibraryMount))]
[JsonSerializable(typeof(LibraryRefreshRequest))]
[JsonSerializable(typeof(LibraryJob))]
[JsonSerializable(typeof(LibraryWrite))]
[JsonSerializable(typeof(LibraryProviders))]
[JsonSerializable(typeof(LibraryChainWrite))]
[JsonSerializable(typeof(FolderPage))]
[JsonSerializable(typeof(LibraryTranslation))]
[JsonSerializable(typeof(LibraryTranslations))]
[JsonSerializable(typeof(TranslationInput))]
[JsonSerializable(typeof(BacklogPage))]
[JsonSerializable(typeof(BacklogAction))]
[JsonSerializable(typeof(RootInput))]
[JsonSerializable(typeof(MatchRequest))]
[JsonSerializable(typeof(LibraryMatches))]
[JsonSerializable(typeof(ApplyMatch))]
[JsonSerializable(typeof(MatchResult))]
internal sealed partial class LibrariesAdminJsonContext : JsonSerializerContext;
