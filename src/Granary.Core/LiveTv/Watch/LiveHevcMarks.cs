using System.Collections.Concurrent;

namespace Granary.Core.LiveTv.Watch;

/// <summary>
/// Which channels are not asked for in their source's own HEVC at the moment (the web's <c>lib/tv/liveHevc.ts</c>). One for the
/// app: a channel whose HEVC failed here is asked for as H.264 until Granary starts again.
/// </summary>
public sealed class LiveHevcMarks(TimeProvider time)
{
    /// <summary>For a refusal of HEVC that names no time.</summary>
    internal static readonly TimeSpan LeftOut = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, Mark> _marks = new(StringComparer.Ordinal);

    public bool LeavesOut(string channelId) => _marks.TryGetValue(channelId, out var mark) && time.GetUtcNow() < mark.Until;

    /// <summary>The channel's HEVC gave no picture on this PC.</summary>
    public void Failed(string channelId) => _marks[channelId] = new Mark(DateTimeOffset.MaxValue, Rests: false);

    /// <summary>
    /// What follows a start that came to nothing, for a channel that can come in two forms: the refusal, another one, or null to
    /// ask for the other form at once.
    /// </summary>
    public LiveRefusal? After(string channelId, LiveRefusal refusal, bool tookHevc)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        var now = time.GetUtcNow();
        if (tookHevc)
        {
            bool rests = refusal.Kind == LiveRefusalKind.Unavailable;
            if (!rests && refusal.Kind != LiveRefusalKind.Error)
            {
                return refusal;
            }
            _marks[channelId] = new Mark(rests && refusal.RetryAt is { } until ? until : now + LeftOut, rests);
            return null;
        }
        if (!_marks.TryGetValue(channelId, out var mark))
        {
            return refusal;
        }
        bool isFull = refusal is { Kind: LiveRefusalKind.StreamLimit, Limit: "conversion_limit" or "conversion_too_slow" };
        bool isDenied = refusal is { Kind: LiveRefusalKind.Unsupported } or { Kind: LiveRefusalKind.StreamLimit, Limit: "conversion_off" };
        if (mark.Rests && now < mark.Until)
        {
            if (isDenied || isFull)
            {
                // The server gives no H.264: the HEVC is the only way, once its rest is over or the viewer tries.
                _marks[channelId] = mark with { Until = DateTimeOffset.MinValue };
                return new LiveRefusal(LiveRefusalKind.Unavailable, RetryAt: mark.Until, MayRetry: true);
            }
            // Neither can be had: whichever comes back first.
            return refusal is { Kind: LiveRefusalKind.Unavailable, RetryAt: { } retryAt } && mark.Until < retryAt
                ? refusal with { RetryAt = mark.Until }
                : refusal;
        }
        if (!isDenied)
        {
            return refusal;
        }
        _marks.TryRemove(channelId, out _);
        return refusal with { MayRetry = true };
    }

    /// <param name="Rests">The server lets the HEVC rest and will give it again; else it failed here.</param>
    private sealed record Mark(DateTimeOffset Until, bool Rests);
}
