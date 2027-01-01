namespace Granary.Core.Threading;

/// <summary>
/// When a full collection that WinUI asked for runs. WinUI wants one whenever the app's memory has grown by 50 MB, which a
/// title's page does as it opens, and the collection holds the window for as long as it takes: a page scrolled right after it
/// opened stood still. So it waits until the viewer has done nothing for a moment. One that waited long, or was asked for
/// again and again, takes the next short pause, so memory that is no longer used still goes.
/// </summary>
public sealed class CollectionTiming(TimeProvider time)
{
    /// <summary>How long the viewer must have done nothing.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromSeconds(3);

    /// <summary>The same for a collection that cannot wait much longer.</summary>
    public static readonly TimeSpan ShortRest = TimeSpan.FromMilliseconds(700);

    /// <summary>After this a collection takes the next <see cref="ShortRest"/>.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);

    /// <summary>So does one asked for this often: each time the app's memory has grown by another 50 MB.</summary>
    public const int ManyAsks = 8;

    private long? _askedAt;
    private int _asks;
    private long _usedAt = time.GetTimestamp();

    /// <summary>A collection waits for its moment.</summary>
    public bool IsDue => _askedAt is not null;

    /// <summary>WinUI wants a full collection.</summary>
    public void Ask()
    {
        _askedAt ??= time.GetTimestamp();
        _asks++;
    }

    /// <summary>The viewer did something that Windows' last input does not tell, or a page opened.</summary>
    public void Use() => _usedAt = time.GetTimestamp();

    /// <summary>
    /// Whether the waiting collection runs now, and how long it waited; the caller then runs it. Null while none waits or the
    /// viewer is busy. <paramref name="sinceInput"/> is the time since the last mouse or key input to Windows, which counts
    /// only while Granary is the window in front.
    /// </summary>
    public TimeSpan? Take(TimeSpan sinceInput, bool isInFront)
    {
        if (_askedAt is not { } askedAt)
        {
            return null;
        }
        var waited = time.GetElapsedTime(askedAt);
        var rested = time.GetElapsedTime(_usedAt);
        if (isInFront && sinceInput < rested)
        {
            rested = sinceInput;
        }
        if (rested < (waited >= Patience || _asks >= ManyAsks ? ShortRest : Rest))
        {
            return null;
        }
        _askedAt = null;
        _asks = 0;
        return waited;
    }
}
