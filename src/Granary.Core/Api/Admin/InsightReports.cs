namespace Granary.Core.Api.Admin;

// GET /api/v2/admin/insights/*, as in Silo's contracts/api/v2/fixtures/get_admin_insights_*_ok.json.
// A server that predates a breakdown can leave it out.
internal sealed record InsightCoverage(long TotalSessions, long MeasuredSessions, long RouteFactsSessions, DateTimeOffset? OldestRouteFactsAt);
internal sealed record InsightTally(string Key, long Sessions, long Plays, long Titles);
internal sealed record InsightBucket(string LabelDate, long Plays, long WatchSeconds, int Direct, int Remux, int Transcode,
    int Movies, int Episodes, int OtherMedia, int ActiveAccounts, int ActiveProfiles, int NativeSessions, int JellyfinSessions);
internal sealed record InsightHeat(int DayOfWeek, int Hour, int Plays, long WatchSeconds);
internal sealed record InsightPeak(string Date, int PeakStreams, int PeakDirect, int PeakRemux, int PeakTranscode,
    int PeakStreamsDirect, int PeakStreamsRemux, int PeakStreamsTranscode);
internal sealed record InsightPlayTotals(long Plays, long WatchSeconds, long CompletedPlays, double CompletionRate, long Movies,
    long Episodes, int PeakConcurrentStreams, DateTimeOffset? PeakConcurrentAt, long Viewers,
    long Sessions = 0, long DirectPlays = 0, long RemuxPlays = 0, long TranscodePlays = 0);
internal sealed record InsightPlayback(InsightPlayTotals Summary, InsightCoverage? Coverage, InsightBucket[]? Buckets,
    InsightHeat[]? Heatmap, InsightPeak[]? PeakStreams, InsightTally[]? EndReasons,
    DateTimeOffset? From, DateTimeOffset? To, string? Tz, string? BucketUnit);

internal sealed record InsightTitle(string ContentId, string Title, int? Year, long Plays, long Viewers, long WatchSeconds,
    long CompletedPlays, int Episodes, string? LibraryName, DateTimeOffset? AddedAt);
internal sealed record InsightCollection(string LibraryId, string Name, long Plays, long Viewers, long WatchSeconds,
    long Titles, long PlayedTitles, double PlayedShare, long NeverStarted, long AddedTitles);
internal sealed record InsightTitles(InsightTitle[]? Movies, InsightTitle[]? Shows, InsightTitle[]? LeastFinished,
    InsightCollection[]? Libraries, string? Sort);
internal sealed record InsightViewer(string Username, string ProfileName, long Plays, long CompletedPlays, long WatchSeconds,
    DateTimeOffset? LastPlayedAt, string? UserId, string? ProfileId, double? FurthestPositionSeconds, InsightEpisode? LastEpisode);
internal sealed record InsightEpisode(int? SeasonNumber, int? EpisodeNumber, string Title, long Plays, long Viewers, long WatchSeconds, string? ContentId);
internal sealed record InsightTitleDetail(string Title, int? Year, InsightPlayTotals Summary, InsightBucket[]? Buckets,
    InsightViewer[]? Viewers, InsightEpisode[]? Episodes, DateTimeOffset? From, DateTimeOffset? To, string? Tz, string? BucketUnit,
    string? ContentId, string? Kind, double? DurationSeconds, bool ViewersTruncated, bool EpisodesTruncated);
internal sealed record InsightUserProfiles(InsightUserProfile[]? Items, AdminPageInfo? Page);
internal sealed record InsightUserProfile(string Id, string? Name);
internal sealed record InsightLibraryTotals(long Titles, long PlayedTitles, double PlayedShare, long NeverStarted, long AddedTitles,
    long AddedPlayed, double? MedianDaysToFirstPlay);
internal sealed record InsightLibrary(InsightLibraryTotals Summary, DateTimeOffset? OldestHistoryAt, InsightCollection[]? Libraries,
    InsightTally[]? Genres, InsightTally[]? Decades, InsightTally[]? ContentRatings, InsightTally[]? TimeToFirstPlay,
    InsightTitle[]? RecentlyAddedUnplayed);

internal sealed record InsightPeople(int TotalAccounts, int ActiveAccounts, int ActiveProfiles, long TotalWatchSeconds,
    InsightCoverage? Coverage, InsightAccount[]? Accounts, DateTimeOffset? From, DateTimeOffset? To);
internal sealed record InsightAccount(string UserId, string Username, bool IsLive, long Plays, long WatchSeconds, double DirectRate,
    double CompletionRate, DateTimeOffset? LastSeenAt, InsightProfile[]? Profiles, string? TopClient);
internal sealed record InsightProfile(string ProfileId, string ProfileName, bool IsLive, long Plays, long WatchSeconds,
    long DirectPlays, double CompletionRate, DateTimeOffset? LastSeenAt);

internal sealed record InsightDeviceTotals(long TotalSessions, long DirectSessions, double DirectRate, long RemuxSessions, long TranscodeSessions,
    long HwTranscodeSessions, long SwTranscodeSessions, long SubtitleBurnInSessions, long HdrTonemapSessions,
    long HdrTonemapHwSessions, long HdrTonemapSwSessions);
internal sealed record InsightClient(string ClientName, string DevicePlatform, long TotalSessions, double DirectRate, InsightCodec[]? Cells, long TranscodeSessions, bool IsJellyfinClient);
internal sealed record InsightCodec(string SourceVideoCodec, long Sessions, double DirectRate, long TranscodeSessions);
internal sealed record InsightAdaptation(string Reason, long Sessions, double ShareOfAdapted);
internal sealed record InsightVersion(string ClientName, string DevicePlatform, string ClientVersion, long Sessions, DateTimeOffset? LastSeenAt, bool IsJellyfinClient,
    string? ClientBuild = null);
internal sealed record InsightChange(string From, string To, long Sessions);
internal sealed record InsightTrackUse(long Sessions, long SubtitledSessions, long ForcedSessions, long HearingImpairedSessions,
    InsightTally[]? Languages, InsightTally[]? Deliveries, InsightTally[]? Decisions, InsightTally[]? DeliveredChannels);
internal sealed record InsightDevices(InsightDeviceTotals Summary, InsightCoverage? Coverage, string[]? Codecs, InsightClient[]? Matrix,
    InsightAdaptation[]? AdaptationReasons, InsightTally[]? HwAccelBreakdown, InsightTally[]? SubtitleBurnInCodecs,
    InsightTally[]? SourceResolutions, InsightTally[]? DeliveredResolutions, InsightChange[]? ResolutionChanges,
    InsightClient[]? TopTranscoders, InsightVersion[]? ClientVersions, InsightBucket[]? ProtocolBuckets, InsightTrackUse? Subtitles, InsightTrackUse? Audio,
    DateTimeOffset? From, DateTimeOffset? To, string? Tz, string? BucketUnit);

internal sealed record InsightBandwidthTotals(long TotalEgressBytes, long PlaybackEgressBytes, long DownloadEgressBytes,
    long ApiEgressBytes, long NodeEgressBytes, long AvgDailyBytes, double PeakEgressKbps, DateTimeOffset? PeakEgressAt,
    int ActiveDays, long RemoteSessions, long LocalSessions);
internal sealed record InsightSource(string Key, string Kind, string Name, long EgressBytes, double PeakEgressKbps, double ShareOfTotal,
    string? NodeId, string? NodeType);
internal sealed record InsightTraffic(string Date, long EgressBytes, long PlaybackEgressBytes, long DownloadEgressBytes,
    double PeakEgressKbps, Dictionary<string, long>? BytesBySource, Dictionary<string, double>? PeakKbpsBySource, double PeakDownloadKbps);
internal sealed record InsightBandwidth(InsightBandwidthTotals Summary, bool HasRemoteNodes, InsightSource[]? Sources, InsightTraffic[]? Points,
    DateTimeOffset? From, DateTimeOffset? OldestMetricAt);

internal sealed record InsightUsage(long Requests, long InputTokens, long CachedInputTokens, long OutputTokens, long TotalTokens,
    double AudioSeconds, string? Model, string? ProviderName, string? Feature, string[]? Models, string? Key, string? ProviderType);
internal sealed record InsightTokens(string Date, long InputTokens, long OutputTokens, Dictionary<string, long>? TokensByModel,
    Dictionary<string, long>? TokensByFeature);
internal sealed record InsightAi(InsightUsage Summary, DateTimeOffset? From, DateTimeOffset? To, string? TrackingSince, InsightUsage[]? Models, InsightUsage[]? Features, InsightTokens[]? Points);

internal sealed record InsightLogPage(InsightLogEntry[]? Entries);
internal sealed record InsightLogEntry(DateTimeOffset? Timestamp, string? Message, System.Text.Json.Nodes.JsonObject? Attrs);
internal sealed record InsightHistory(InsightSession[]? Items, AdminPageInfo? Page);
internal sealed record InsightSession(string MediaTitle, string? SeriesTitle, string Username, string? ProfileName, string? PlayMethod,
    string? DevicePlatform, DateTimeOffset? StartedAt, string? ClientName = null, string? ClientVersion = null, string? ClientBuild = null,
    string? MediaTransport = null);
/// <summary>The files sent outside a playback session, newest first (<c>GET /admin/media-transfers</c>).</summary>
internal sealed record InsightDownloads(InsightDownload[]? Items, AdminPageInfo? Page);
/// <param name="FileSize">Null when unknown, or when a converted copy was sent.</param>
/// <param name="PlaybackPace">The rate it was sent at, in multiples of the rate the file plays at.</param>
internal sealed record InsightDownload(string? Kind, bool Active, bool AtPlaybackSpeed, long BytesSent, string? ClientIp, string? ClientName,
    string? ClientVersion, string? UserAgent, long? FileSize, DateTimeOffset? LastByteAt, string? MediaFileId, string? MediaTitle,
    string? SeriesTitle, double? PlaybackPace, long RequestCount, DateTimeOffset StartedAt, string? Username);
internal sealed record InsightJobAccess(string State, bool Available, bool Allowed);
internal sealed record InsightJob(string? Id, string? MediaFileId, string? Title, string? Requester, string? Kind, string? Language,
    double? Progress, string? Status, int? Season, int? Episode, DateTimeOffset? UpdatedAt);
internal sealed record InsightJobs(InsightJob[]? Items, AdminPageInfo? Page, long Total);
internal sealed record InsightJobLanguage(string Language, long Completed);
internal sealed record InsightJobHistory(InsightJob[]? Recent, long Completed, long Failed, InsightJobLanguage[]? Languages);
