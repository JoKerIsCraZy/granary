using Granary.Core.Api.LiveTv;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.LiveTv.Watch;

/// <summary>What the player says in place of a picture.</summary>
/// <param name="Detail">Empty where a wait is told instead (<see cref="RetryAt"/>).</param>
/// <param name="CanRetry">Another try of the viewer's can help.</param>
/// <param name="RetryAt">The channel is tried again by itself then.</param>
public sealed record LiveMessage(string Title, string Detail = "", bool CanRetry = false, DateTimeOffset? RetryAt = null);

/// <summary>The words for a live channel that did not start, or stopped (the web's <c>liveRefusalText.ts</c> and <c>LiveChannel.tsx</c>).</summary>
public static class LiveText
{
    /// <summary>A wait this long is told in minutes, not as "a moment".</summary>
    private static readonly TimeSpan LongWait = TimeSpan.FromSeconds(45);

    private static string NoStream => AppText.Get("web.tv.live.refused.limit.title");

    private static string NotPlayable => AppText.Get("web.tv.live.refused.unsupported.title");

    private static string DidNotStart => AppText.Get("web.tv.live.refused.error.title");

    private static string Stopped => AppText.Get("web.tv.live.ended.title");

    public static LiveMessage Of(LiveRefusal refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        var message = refusal.Kind switch
        {
            LiveRefusalKind.StreamLimit => Limit(refusal.Limit),
            LiveRefusalKind.Unsupported => new LiveMessage(NotPlayable, AppText.Get("web.tv.live.refused.unsupported.body")),
            LiveRefusalKind.SourceRefused => new LiveMessage(DidNotStart, AppText.Get("error.tv_source_refused")),
            LiveRefusalKind.Denied => new LiveMessage(DidNotStart, AppText.Get("error.permission_denied"), CanRetry: true),
            LiveRefusalKind.NotFound => ChannelGone,
            LiveRefusalKind.Stopped => new LiveMessage(Stopped, AppText.Get("web.tv.live.ended.stoppedByAdmin"), CanRetry: true),
            LiveRefusalKind.RepeatingClip => new LiveMessage(AppText.Get("web.tv.live.refused.repeatingClip.title"),
                AppText.Get("web.tv.live.ended.repeatingClip"), CanRetry: true),
            LiveRefusalKind.Disabled => new LiveMessage(AppText.Get("web.tv.live.refused.disabled.title"), AppText.Get("web.tv.live.refused.disabled.body")),
            LiveRefusalKind.Unreachable => new LiveMessage(AppText.Get("web.tv.live.refused.unreachable.title"),
                AppText.Get("web.tv.live.refused.unreachable.body"), CanRetry: true),
            LiveRefusalKind.Unavailable when refusal.RetryAt is null => new LiveMessage(AppText.Get("web.tv.live.refused.unavailable.title"),
                AppText.Get("web.tv.live.refused.unavailable.gaveUp"), CanRetry: true),
            LiveRefusalKind.Unavailable => new LiveMessage(AppText.Get("web.tv.live.refused.unavailable.title"), RetryAt: refusal.RetryAt),
            _ => new LiveMessage(DidNotStart, AppText.Get("web.tv.live.refused.error.body"), CanRetry: true),
        };
        return refusal.MayRetry ? message with { CanRetry = true } : message;
    }

    /// <summary>What a session that ended says; one of a reason this build does not know says no more than that.</summary>
    public static LiveMessage Of(string endReason) => endReason switch
    {
        TvEndReasons.Stopped => Ended(AppText.Get("web.tv.live.ended.stopped"), canRetry: true),
        TvEndReasons.Replaced => Ended(AppText.Get("web.tv.live.ended.replaced"), canRetry: true),
        TvEndReasons.Expired => Ended(AppText.Get("web.tv.live.ended.expired"), canRetry: true),
        TvEndReasons.IngestEnded or TvEndReasons.UpstreamLost or TvEndReasons.ServerStopping =>
            Ended(AppText.Get("web.tv.live.ended.interrupted"), canRetry: true),
        TvEndReasons.SourceChanged => Ended(AppText.Get("web.tv.live.ended.sourceChanged"), canRetry: true),
        TvEndReasons.StoppedByAdmin => Ended(AppText.Get("web.tv.live.ended.stoppedByAdmin"), canRetry: true),
        TvEndReasons.RepeatingClip => Ended(AppText.Get("web.tv.live.ended.repeatingClip"), canRetry: true),
        TvEndReasons.Outranked => Ended(AppText.Get("web.tv.live.ended.outranked"), canRetry: true),
        TvEndReasons.AccessChanged => Ended(AppText.Get("web.tv.live.ended.access"), canRetry: false),
        TvEndReasons.ProfileChanged or TvEndReasons.SignedOut => Ended(AppText.Get("web.tv.live.ended.signedOut"), canRetry: false),
        TvEndReasons.UnsupportedSource => Ended(AppText.Get("web.tv.live.refused.unsupported.body"), canRetry: false),
        _ => Ended("", canRetry: false),
    };

    /// <summary>The channel is not in the profile's lineup any more.</summary>
    public static LiveMessage ChannelGone => new(AppText.Get("web.tv.player.channelGone.title"), AppText.Get("web.tv.player.channelGone.body"));

    /// <summary>"Trying again in a moment", or in how many minutes when the source asked for a long pause.</summary>
    public static string Wait(TimeSpan left)
    {
        if (left < LongWait)
        {
            return AppText.Get("web.tv.live.refused.unavailable.body");
        }
        int minutes = (int)Math.Ceiling(left.TotalMinutes);
        return AppText.Get("web.tv.live.refused.unavailable.wait", ("count", minutes), ("count_text", AppText.Number(minutes)));
    }

    /// <summary>"12 seconds behind live", which a screen reader says of the timeline.</summary>
    public static string Behind(LiveTimelineView timeline)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        if (timeline.IsAtLive)
        {
            return AppText.Get("web.tv.live.atLive");
        }
        int seconds = Math.Max(1, (int)Math.Round(timeline.Behind));
        int minutes = (int)Math.Round(seconds / 60.0);
        return seconds < 60
            ? AppText.Get("web.tv.live.behind", ("count", seconds), ("count_text", AppText.Number(seconds)))
            : AppText.Get("web.tv.live.behindMinutes", ("count", minutes), ("count_text", AppText.Number(minutes)));
    }

    /// <summary>"−1:32", as the bar and its bubble show it.</summary>
    public static string BehindClock(double behind) => "−" + DetailFacts.Clock(Math.Max(0, Math.Round(behind)));

    private static LiveMessage Ended(string detail, bool canRetry) => new(Stopped, detail, canRetry);

    private static LiveMessage Limit(string? limit) => limit switch
    {
        "source" => new LiveMessage(NoStream, AppText.Get("web.tv.live.refused.limit.source"), CanRetry: true),
        "server" => new LiveMessage(NoStream, AppText.Get("web.tv.live.refused.limit.server"), CanRetry: true),
        "account" => new LiveMessage(NoStream, AppText.Get("web.tv.live.refused.limit.account"), CanRetry: true),
        "conversion_limit" or "conversion_too_slow" => new LiveMessage(NoStream, AppText.Get("tv.live.refused.limit.conversion_limit"), CanRetry: true),
        // No stream that comes free would help: it waits for an administrator.
        "conversion_off" => new LiveMessage(NotPlayable, AppText.Get("tv.live.refused.limit.conversion_off")),
        _ => new LiveMessage(NoStream, AppText.Get("web.tv.live.refused.limit.unknown"), CanRetry: true),
    };
}
