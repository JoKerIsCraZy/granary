namespace Granary.Core.LiveTv.Watch;

/// <summary>
/// How a viewer is kept at live, in seconds before the end of what the channel has sent (the web's <c>liveFollow</c>,
/// <c>lib/tv/liveTimeline.ts</c>). That end moves a whole segment at a time, so every distance grows with the segment.
/// </summary>
/// <param name="Delay">"Live" plays this far before the end.</param>
/// <param name="SlowBelow">Closer than this, the picture is slowed a little until it is <paramref name="SlowUntil"/> away.</param>
/// <param name="SlowFloor">With this much loaded ahead it is not slowed, however close it is.</param>
/// <param name="FastAbove">Further than this, it is sped up a little until it is <paramref name="FastUntil"/> away.</param>
/// <param name="Lost">Further than this, it is moved to live, unless it can catch up (<see cref="IsLost"/>).</param>
/// <param name="Tolerance">A viewer who plays on this close to the live point is at live again.</param>
/// <param name="TooFar">With no rewind, a pause that left the picture further behind says that it goes on at live.</param>
public sealed record LiveFollow(double Delay, double SlowBelow, double SlowUntil, double SlowFloor, double FastAbove, double FastUntil, double Lost,
    double Tolerance, double TooFar)
{
    /// <summary>The longest segment the distances are scaled for: a playlist that claims an hour is not taken at its word.</summary>
    private const double MaxTargetSeconds = 60;

    /// <summary>Further behind than this, a picture would take too long to catch up.</summary>
    private const double CatchUpSeconds = 90;

    /// <summary>Before the stream has said how long its segments are: 2 seconds.</summary>
    public static LiveFollow Default { get; } = For(2, null);

    /// <param name="targetSeconds">The longest segment.</param>
    /// <param name="holdBackSeconds">How far before its end the stream itself asks to be played.</param>
    public static LiveFollow For(double targetSeconds, double? holdBackSeconds)
    {
        double t = double.IsFinite(targetSeconds) && targetSeconds > 0 ? Math.Min(targetSeconds, MaxTargetSeconds) : 2;
        double usual = 3 * t;
        double delay = holdBackSeconds is > 0 and var asked ? Math.Max(t + 1, asked) : usual;
        // A source that sends in bursts moves the end by a whole burst at a time.
        double burst = Math.Max(0, delay - usual);
        double slowBelow = delay - t - 0.5;
        double fastAbove = Math.Max(12, delay + t + 2 + burst);
        double tolerance = fastAbove - delay;
        return new LiveFollow(delay, slowBelow, slowBelow + Math.Max(3, t + 1), Math.Max(1.5, t / 2), fastAbove, fastAbove - Math.Max(3.5, t + 1.5),
            Math.Max(20, delay + 2 * t + 4 + burst), tolerance, tolerance + 4);
    }

    /// <summary>The picture is to be moved to live. One with enough loaded plays a little faster instead and skips nothing.</summary>
    public bool IsLost(double behindEnd, double loadedAhead) => behindEnd > Lost && (loadedAhead < SlowFloor || behindEnd > CatchUpSeconds);
}

/// <summary>
/// Where the end of a live stream is now, in the time of the load that plays (the web's <c>LiveEdge</c>). The player reads
/// a segment at a time, while the channel itself moves on every instant: "how far behind live" is one steady number this way.
/// </summary>
/// <remarks>
/// The web reads the end from the playlist. mpv does not say it, so what it has loaded stands for it: a player that keeps up has
/// loaded all there is. One that starts far back, or whose cache is full, has not, and keeps the end it knew.
/// </remarks>
public sealed class LiveEdge
{
    /// <summary>With less than this loaded ahead of the picture, the player has read all there is.</summary>
    internal const double CaughtUpSeconds = 45;

    /// <summary>How long a reading counts toward where the end is now.</summary>
    private const double MemorySeconds = 90;

    private readonly List<(double Offset, double At)> _readings = [];
    private double _last;
    private bool _isCaughtUp;

    /// <summary>What a segment's length, or the distance the stream asks for, lets the end run on without news.</summary>
    public double RunsOn { get; set; } = 4;

    public bool IsKnown => _readings.Count > 0;

    /// <summary>Another load counts its own seconds.</summary>
    public void Reset()
    {
        _readings.Clear();
        _last = 0;
        _isCaughtUp = false;
    }

    /// <summary>The playlist read before the load said that <paramref name="seconds"/> lie between the load's start and the end.</summary>
    public void Expect(double seconds, double now)
    {
        _readings.Clear();
        _readings.Add((seconds - now, now));
        _last = seconds;
        _isCaughtUp = false;
    }

    /// <summary>The player has loaded up to <paramref name="loadedEnd"/> and plays at <paramref name="position"/>.</summary>
    /// <param name="now">Seconds of a clock that only runs forward.</param>
    public void Note(double loadedEnd, double position, double now)
    {
        _isCaughtUp = loadedEnd - position < CaughtUpSeconds && loadedEnd >= _last;
        if (loadedEnd <= _last && IsKnown)
        {
            return;
        }
        _last = loadedEnd;
        _readings.Add((loadedEnd - now, now));
        // A player that is still catching up says too little: what was known before it stays.
        while (_isCaughtUp && _readings.Count > 1 && now - _readings[0].At > MemorySeconds)
        {
            _readings.RemoveAt(0);
        }
        Prune();
    }

    /// <summary>The end now. A channel whose source has stalled is not growing: it runs only a little past what was last loaded.</summary>
    public double? End(double now)
    {
        if (!IsKnown)
        {
            return null;
        }
        double end = Math.Max(now + _readings.Max(r => r.Offset), _last);
        return _isCaughtUp ? Math.Min(end, _last + RunsOn) : end;
    }

    // Only the largest offsets count, so one that is older and smaller than a later one says nothing any more.
    private void Prune()
    {
        double newest = _readings[^1].Offset;
        _readings.RemoveAll(r => r.Offset < newest);
    }
}

/// <summary>What a live channel's timeline shows, in seconds behind live (the web's <c>liveTimelineView</c>).</summary>
/// <param name="IsAtLive">The viewer follows live: the thumb is at the end and stays there.</param>
/// <param name="Behind">How far behind live the picture is; 0 at live.</param>
/// <param name="Available">How far back the viewer can go now.</param>
/// <param name="Span">The whole bar: the session's window, which does not change as the channel fills it.</param>
/// <param name="IsSeekable">Whether the bar can be moved along at all.</param>
public sealed record LiveTimelineView(bool IsAtLive, double Behind, double Available, double Span, bool IsSeekable, bool CanBack, bool CanForward)
{
    /// <summary>A window shorter than this is no timeline worth moving along: the bar is shown full and fixed.</summary>
    public const double MinWindowSeconds = 30;

    /// <summary>A move that ends this close to live goes to live.</summary>
    public const double SnapToLiveSeconds = 2;

    /// <summary>While the picture plays, how far behind it is does not change: a reading this far off is a real change.</summary>
    private const double SteadySeconds = 1.5;

    public static LiveTimelineView AtLive { get; } = new(true, 0, 0, 1, false, false, false);

    internal static LiveTimelineView Of(LivePlace? place, bool isFollowing, double windowSeconds, double delay)
    {
        bool isSeekable = windowSeconds >= MinWindowSeconds;
        double span = Math.Max(1, windowSeconds - delay);
        if (place is not { } now)
        {
            return AtLive with { IsAtLive = isFollowing, Span = span, IsSeekable = isSeekable };
        }
        double available = Math.Clamp(now.Live - now.Earliest, 0, span);
        double behind = isFollowing ? 0 : Math.Clamp(now.Live - now.At, 0, span);
        double from = isFollowing ? Math.Min(now.Live, now.At) : now.At;
        return new LiveTimelineView(isFollowing, behind, available, span, isSeekable, isSeekable && from - now.Earliest >= 1, isSeekable && !isFollowing);
    }

    /// <summary>This view, with <see cref="Behind"/> as <paramref name="shown"/> has it while the picture plays and the two are close.</summary>
    internal LiveTimelineView SteadiedBy(LiveTimelineView shown, bool isPlaying) =>
        isPlaying && !IsAtLive && !shown.IsAtLive && Math.Abs(Behind - shown.Behind) < SteadySeconds ? this with { Behind = shown.Behind } : this;
}

/// <summary>Where a live stream can be played now, in the time of the load that plays.</summary>
/// <param name="Earliest">The earliest second the viewer may go back to.</param>
/// <param name="Live">Where "live" plays now.</param>
/// <param name="End">The end of what the channel has sent.</param>
internal readonly record struct LivePlace(double Earliest, double Live, double End, double At)
{
    /// <param name="start">The first second the channel still holds; null when it is not known.</param>
    public static LivePlace Of(double end, double? start, double at, double windowSeconds, double delay, double segment)
    {
        double live = Math.Max(start ?? 0, end - delay);
        double earliest = windowSeconds > 0
            // One segment in from the start, which is the next to go.
            ? Math.Min(live, Math.Max((start ?? at) + (start is null ? 0 : segment), end - windowSeconds))
            : live;
        return new LivePlace(earliest, live, end, at);
    }
}
