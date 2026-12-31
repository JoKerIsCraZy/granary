using System.Text.Json.Serialization;

namespace Granary.Core.Api.LiveTv;

/// <summary>What to play on a channel now (<c>POST /api/v2/tv/channels/{id}/tune</c>).</summary>
/// <param name="Status"><c>on_air</c>, <c>unavailable</c> or <c>session_required</c> (a live channel: start a session).</param>
/// <param name="FileId">The library file a scheduled channel is in; it starts with <c>playback/start</c>.</param>
/// <param name="StartPositionSeconds">Where in the file the channel is at <paramref name="ServerTime"/>.</param>
/// <param name="SlotEndAt">When the program after it starts: tune again then.</param>
/// <param name="Program">What is on; a live channel's may be missing.</param>
/// <param name="Reason">Why nothing is on, with <c>unavailable</c>.</param>
public sealed record TvTune(
    string Status,
    DateTimeOffset ServerTime,
    string? Mode = null,
    string? LineupRevision = null,
    string? FileId = null,
    string? MediaItemId = null,
    double? StartPositionSeconds = null,
    DateTimeOffset? SlotEndAt = null,
    TvProgram? Program = null,
    string? Reason = null,
    int? RetryAfterSeconds = null)
{
    public bool IsOnAir => Status == "on_air";

    public bool NeedsSession => Status == "session_required";
}

/// <summary>What the player takes of a live channel's own video, beyond H.264.</summary>
public sealed record TvClientCapabilities(
    IReadOnlyList<string>? VideoCodecs = null,
    IReadOnlyList<string>? DynamicRanges = null,
    int? MaxWidth = null,
    int? MaxHeight = null,
    int? MaxBitrate = null)
{
    /// <summary>H.264 alone, which every player takes.</summary>
    public static TvClientCapabilities None { get; } = new();

    [JsonIgnore]
    public bool TakesHevc => VideoCodecs is { Count: > 0 };
}

/// <summary>Starts a session on a live channel. A repeat after a lost answer sends exactly the same.</summary>
/// <param name="PlayerInstanceId">One id per player, kept for its life: a new session ends the player's others.</param>
/// <param name="AttemptId">A new id per start the viewer makes.</param>
/// <param name="ReplaceSessionId">The session with the picture, which this one ends once it is ready (a change of channel).</param>
public sealed record TvLiveSessionStart(
    string InstallationId,
    string PlayerInstanceId,
    string AttemptId,
    TvClientCapabilities ClientCapabilities,
    string? ReplaceSessionId = null,
    int? MaxTimeshiftWindowSeconds = null);

/// <summary>Says the player still watches.</summary>
/// <param name="StallCount">How often the picture stopped to wait for more since the session began, only for a server that takes it.</param>
public sealed record TvLiveHeartbeat(bool IsPaused, int? StallCount = null, int? StalledMs = null);

/// <summary>One player's stream of a live channel.</summary>
/// <param name="State"><c>starting</c>, <c>ready</c>, <c>reconnecting</c> or <c>ended</c>.</param>
/// <param name="MasterUrl">The stream's playlist. The path itself is the right to it: it is never logged or shown.</param>
/// <param name="TimeshiftWindowSeconds">How far behind live the session may go; 0 for live only.</param>
/// <param name="WindowStart">The earliest moment it can play now; null until there is a picture.</param>
/// <param name="LiveOffsetSeconds">How far behind live to start, for a source that sends unevenly.</param>
/// <param name="EndReason">Why it is over (<see cref="TvEndReasons"/>).</param>
/// <param name="Refusal">With <c>ended</c>: the start was refused after it had been answered.</param>
public sealed record TvLiveSession(
    string Id,
    string ChannelId,
    string State,
    string MasterUrl,
    int HeartbeatIntervalSeconds,
    int TimeshiftWindowSeconds = 0,
    DateTimeOffset? WindowStart = null,
    int? LiveOffsetSeconds = null,
    TvLivePlayback? Playback = null,
    TvLiveRefusal? Refusal = null,
    string? EndReason = null)
{
    public bool IsStarting => State == "starting";

    public bool HasEnded => State == "ended";

    /// <summary>The player is given the source's own HEVC.</summary>
    public bool IsHevc => Playback?.Video?.Codec == "hevc";

    /// <summary>Without the stream's address, which must not reach a log.</summary>
    public override string ToString() => $"live session {State}";
}

/// <summary>What the server does with a live channel's stream.</summary>
public sealed record TvLivePlayback(string? Method = null, TvLiveVideo? Video = null);

/// <param name="Codec"><c>h264</c>, or <c>hevc</c> for the source's own.</param>
public sealed record TvLiveVideo(string? Codec = null, int? Width = null, int? Height = null);

/// <summary>The problem a start would have been answered with.</summary>
public sealed record TvLiveRefusal(string Type, string? Code = null, int? RetryAfterSeconds = null);

/// <summary>Why a live session is over.</summary>
public static class TvEndReasons
{
    public const string Stopped = "stopped";
    public const string Expired = "expired";
    public const string Replaced = "replaced";
    public const string AccessChanged = "access_changed";
    public const string ProfileChanged = "profile_changed";
    public const string SignedOut = "signed_out";
    public const string SourceChanged = "source_changed";
    public const string UpstreamLost = "upstream_lost";
    public const string IngestEnded = "ingest_ended";
    public const string UnsupportedSource = "unsupported_source";
    public const string ServerStopping = "server_stopping";
    public const string StoppedByAdmin = "stopped_by_admin";
    public const string RepeatingClip = "repeating_clip";
    public const string Outranked = "outranked";
}
