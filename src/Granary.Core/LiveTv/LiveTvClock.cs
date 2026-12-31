namespace Granary.Core.LiveTv;

/// <summary>
/// The server's clock, by which Live TV says what is on and how long it has left (the web's <c>lib/tv/serverClock.ts</c>):
/// this PC's, moved by how far off the last answer's <c>server_time</c> was. A difference under
/// <see cref="Noise"/> is the answer's travel, not a wrong clock.
/// </summary>
public sealed class LiveTvClock(TimeProvider time)
{
    /// <summary>A smaller change of the offset is left alone.</summary>
    public static readonly TimeSpan Noise = TimeSpan.FromMilliseconds(250);

    private long _offsetTicks;

    public DateTimeOffset Now => time.GetUtcNow() + Offset;

    /// <summary>How far the server's clock is ahead of this PC's.</summary>
    public TimeSpan Offset => TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));

    /// <summary>Takes the time an answer that has just arrived was made at.</summary>
    public void Note(DateTimeOffset serverTime)
    {
        if (serverTime == default)
        {
            return;
        }
        var offset = serverTime - time.GetUtcNow();
        if ((offset - Offset).Duration() >= Noise)
        {
            Interlocked.Exchange(ref _offsetTicks, offset.Ticks);
        }
    }
}
