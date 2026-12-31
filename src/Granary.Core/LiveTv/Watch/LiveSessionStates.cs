using Granary.Core.Api;
using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Watch;

/// <summary>Where the player's stream of a live channel stands.</summary>
public abstract record LiveWatch
{
    /// <summary>No live channel is watched.</summary>
    public sealed record Idle : LiveWatch;

    /// <param name="Since">When this start began, for an honest "still starting".</param>
    public sealed record Starting(string ChannelId, DateTimeOffset Since) : LiveWatch;

    /// <param name="LoadKey">Another one means the player loads the stream's address again.</param>
    /// <param name="IsResting">
    /// The viewer had paused and there is nothing left to play on from: the session ended, or its player failed. The picture stays,
    /// and Play is the viewer's own try (<see cref="LiveSessionController.Retry"/>).
    /// </param>
    public sealed record Playing(string ChannelId, TvLiveSession Session, string LoadKey, bool IsResting = false) : LiveWatch;

    /// <summary>The player could not go on and the session is read first, or a start got no answer and is asked again.</summary>
    public sealed record Recovering(string ChannelId) : LiveWatch;

    /// <param name="Reason">One of <see cref="TvEndReasons"/>.</param>
    public sealed record Ended(string ChannelId, string Reason) : LiveWatch;

    /// <param name="BackTo">The channel that was playing, when a change to another was refused: the viewer goes back to it.</param>
    public sealed record Refused(string ChannelId, LiveRefusal Refusal, string? BackTo = null) : LiveWatch;
}

/// <summary>Why a live channel did not start.</summary>
public enum LiveRefusalKind
{
    /// <summary>No stream is free (<see cref="LiveRefusal.Limit"/> says which limit).</summary>
    StreamLimit,

    /// <summary>The server cannot play the channel's stream.</summary>
    Unsupported,

    /// <summary>The server may not connect to the channel's source, until an administrator changes it.</summary>
    SourceRefused,

    /// <summary>The server's playback rules turn the viewer down.</summary>
    Denied,
    NotFound,

    /// <summary>An administrator stopped the stream while it started.</summary>
    Stopped,

    /// <summary>The source sends a short clip in a loop, as a provider does for an account that ran out.</summary>
    RepeatingClip,

    /// <summary>Live channels are off, or not part of this server.</summary>
    Disabled,

    /// <summary>The source did not answer, or the channel did not start in time; tried again at <see cref="LiveRefusal.RetryAt"/>.</summary>
    Unavailable,

    /// <summary>The server itself does not answer.</summary>
    Unreachable,
    Error,
}

/// <param name="Limit">
/// With <see cref="LiveRefusalKind.StreamLimit"/>: <c>source</c>, <c>server</c>, <c>account</c>, <c>conversion_off</c>,
/// <c>conversion_limit</c> or <c>conversion_too_slow</c>; null for one this build does not know.
/// </param>
/// <param name="RetryAt">When the channel is tried again by itself; null once only the viewer tries.</param>
/// <param name="MayRetry">The viewer may try again though the kind alone would not say so.</param>
public sealed record LiveRefusal(LiveRefusalKind Kind, string? Limit = null, DateTimeOffset? RetryAt = null, bool MayRetry = false);

/// <summary>What a session's start, or its end before there was a picture, comes to (the web's <c>lib/tv/liveSessionRules.ts</c>).</summary>
public static class LiveSessionRules
{
    /// <summary>409, 410 or 404 of a session that is over.</summary>
    private const string SessionEnded = "tv_session_ended";

    private const string RepeatingClip = "repeating_clip";

    private static readonly string[] Limits = ["source", "server", "account", "conversion_off", "conversion_limit", "conversion_too_slow"];

    /// <summary>Waits before a channel whose source did not answer is tried again.</summary>
    private static readonly TimeSpan[] UnavailableRetry =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)];

    /// <summary>Waits before the server is asked again after it did not answer, or the player could not go on.</summary>
    private static readonly TimeSpan[] Reconnect =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15)];

    /// <summary>A session that ends for one of these is started again by itself.</summary>
    public static bool Restarts(string? reason) =>
        reason is TvEndReasons.Expired or TvEndReasons.IngestEnded or TvEndReasons.UpstreamLost or TvEndReasons.ServerStopping;

    /// <summary>
    /// The request came to nothing on its way (no connection, a lost answer, a gateway with no server behind it) and may work a
    /// little later. What the server or a proxy turned away stays turned away.
    /// </summary>
    public static bool IsUnanswered(Exception error) => error switch
    {
        ProfileChangedException => false,
        SiloApiException { HasProblem: true } => false,
        SiloApiException { Status: var status } => status is < 400 or >= 500 or 408 or 429,
        _ => true,
    };

    /// <summary>The server no longer has the session.</summary>
    public static bool IsGone(Exception error) =>
        error is SiloApiException { HasProblem: true, Code: SessionEnded or ProblemCodes.NotFound };

    public static TimeSpan RetryAfter(Exception? error) => error is SiloApiException { RetryAfter: { } wait } && wait > TimeSpan.Zero ? wait : TimeSpan.Zero;

    /// <summary>The wait after <paramref name="failures"/> in a row before this one, spread by <paramref name="random"/> (0 to 1).</summary>
    public static TimeSpan ReconnectWait(int failures, TimeSpan asked, double random)
    {
        var wait = Rung(Reconnect, failures) * (0.75 + random * 0.5);
        return wait > asked ? wait : asked;
    }

    /// <summary>Why a start was refused.</summary>
    public static LiveRefusal Refusal(Exception error, DateTimeOffset now, int failures) =>
        error is SiloApiException { HasProblem: true } problem
            ? Refusal(problem.Code, problem.Problem.Errors is [{ Code: var code }, ..] ? code : null, RetryAfter(problem), now, failures)
            : new LiveRefusal(LiveRefusalKind.Error);

    /// <summary>Why a start was refused after it had been answered: the refusal its session names, else what its end means.</summary>
    public static LiveRefusal Refusal(TvLiveSession session, DateTimeOffset now, int failures)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Refusal is { } refusal)
        {
            return Refusal(refusal.Type, refusal.Code, TimeSpan.FromSeconds(Math.Max(0, refusal.RetryAfterSeconds ?? 0)), now, failures);
        }
        var (type, code) = session.EndReason switch
        {
            TvEndReasons.UnsupportedSource => ("tv_unsupported_source", (string?)null),
            TvEndReasons.RepeatingClip => (ProblemCodes.DependencyUnavailable, RepeatingClip),
            TvEndReasons.StoppedByAdmin => ("tv_stream_stopped", null),
            TvEndReasons.Outranked => ("tv_stream_limit_reached", "source"),
            TvEndReasons.UpstreamLost or TvEndReasons.IngestEnded or TvEndReasons.ServerStopping or TvEndReasons.Expired =>
                (ProblemCodes.DependencyUnavailable, null),
            TvEndReasons.AccessChanged => (ProblemCodes.NotFound, null),
            _ => ("", null),
        };
        return Refusal(type, code, TimeSpan.Zero, now, failures);
    }

    /// <summary>The refusal of a channel that did not get ready in time.</summary>
    public static LiveRefusal NotStarting(DateTimeOffset now, int failures) =>
        Refusal(ProblemCodes.DependencyUnavailable, null, TimeSpan.Zero, now, failures);

    private static LiveRefusal Refusal(string type, string? code, TimeSpan asked, DateTimeOffset now, int failures)
    {
        switch (type)
        {
            case "tv_stream_limit_reached":
                return new LiveRefusal(LiveRefusalKind.StreamLimit, Limits.Contains(code, StringComparer.Ordinal) ? code : null);
            case "tv_unsupported_source":
                return new LiveRefusal(LiveRefusalKind.Unsupported);
            case "tv_source_refused":
                return new LiveRefusal(LiveRefusalKind.SourceRefused);
            case "tv_stream_stopped":
                return new LiveRefusal(LiveRefusalKind.Stopped);
            case ProblemCodes.PermissionDenied:
                return new LiveRefusal(LiveRefusalKind.Denied);
            case ProblemCodes.NotFound:
                return new LiveRefusal(LiveRefusalKind.NotFound);
            case ProblemCodes.CapabilityDisabled or ProblemCodes.CapabilityUnsupported:
                return new LiveRefusal(LiveRefusalKind.Disabled);
            case ProblemCodes.DependencyUnavailable when code == RepeatingClip:
                return new LiveRefusal(LiveRefusalKind.RepeatingClip);
            case ProblemCodes.DependencyUnavailable:
                var wait = Rung(UnavailableRetry, failures);
                return new LiveRefusal(LiveRefusalKind.Unavailable, RetryAt: now + (wait > asked ? wait : asked));
            default:
                return new LiveRefusal(LiveRefusalKind.Error);
        }
    }

    private static TimeSpan Rung(TimeSpan[] ladder, int failures) => ladder[Math.Clamp(failures, 0, ladder.Length - 1)];
}
