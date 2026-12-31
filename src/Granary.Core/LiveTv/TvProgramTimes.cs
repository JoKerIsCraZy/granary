using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv;

/// <summary>What a channel shows at an instant, and what follows from there.</summary>
/// <param name="Now">Null between programs, or when nothing is known any more.</param>
public sealed record TvPlaying(TvSlot? Now, IReadOnlyList<TvSlot> Upcoming)
{
    public static TvPlaying Nothing { get; } = new(null, []);
}

/// <summary>Walks a channel's programs by the clock (the web's <c>lib/tv/onNow.ts</c>).</summary>
public static class TvProgramTimes
{
    /// <summary>
    /// Steps an answer on to <paramref name="at"/>: it is for the instant it was read, and its programs carry their own
    /// times, so between reads the list is walked by the clock. Programs that ended are dropped.
    /// </summary>
    public static TvPlaying PlayingAt(TvOnNowItem? item, DateTimeOffset at)
    {
        if (item is null)
        {
            return TvPlaying.Nothing;
        }
        TvSlot? now = null;
        var upcoming = new List<TvSlot>();
        foreach (var slot in SlotsOf(item))
        {
            if (slot.Program.EndAt <= at)
            {
                continue;
            }
            if (slot.Program.StartAt > at)
            {
                upcoming.Add(slot);
            }
            else
            {
                now ??= slot;
            }
        }
        return new TvPlaying(now, upcoming);
    }

    /// <summary>The next instant after <paramref name="at"/> at which <see cref="PlayingAt"/> answers something else; null when none is known.</summary>
    public static DateTimeOffset? NextPlayingChange(TvOnNowItem? item, DateTimeOffset at) =>
        item is null
            ? null
            : SlotsOf(item).SelectMany(slot => new[] { slot.Program.StartAt, slot.Program.EndAt })
                .Where(time => time > at).Select(time => (DateTimeOffset?)time).Min();

    /// <summary>
    /// When what <paramref name="items"/> show is out of date: the first end of a program on now, or the first start on a
    /// channel with nothing on. Null when none names such an instant.
    /// </summary>
    public static DateTimeOffset? NextChange(IEnumerable<TvOnNowItem> items) =>
        items.Select(item => item.Now is { } now ? now.Program.EndAt : item.Next?.Program.StartAt).Min();

    /// <summary>How far <paramref name="now"/> is through a program, 0 to 1.</summary>
    public static double Progress(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now) =>
        end > start ? Math.Clamp((now - start) / (end - start), 0, 1) : 0;

    private static IEnumerable<TvSlot> SlotsOf(TvOnNowItem item)
    {
        if (item.Now is { } now)
        {
            yield return now;
        }
        foreach (var slot in item.Upcoming ?? (item.Next is { } next ? [next] : []))
        {
            yield return slot;
        }
    }
}
