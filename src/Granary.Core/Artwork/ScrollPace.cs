namespace Granary.Core.Artwork;

/// <summary>
/// Whether cards pass by too fast to show their artwork, told by the area of them that comes into view each second: a wide
/// window brings many posters with each row and stutters at a speed a narrow one scrolls smoothly, and a row paged sideways
/// brings few.
/// </summary>
public sealed class ScrollPace
{
    /// <summary>
    /// The square view pixels a second cards still show their artwork at: 2,800 pixels a second in a window 3,500 wide, 6,200 in
    /// one 1,600 wide. Measured: up to there the frames take no longer than with the artwork held back.
    /// </summary>
    public const double FastArea = 10_000_000;

    // A view change this long after the last starts a new movement: its speed is not known yet.
    private static readonly TimeSpan NewMovementAfter = TimeSpan.FromMilliseconds(250);

    private double _area;

    /// <summary>The cards only pass by.</summary>
    public bool IsFast => _area > FastArea;

    /// <summary>A view of this size moved by this much since <paramref name="elapsed"/>.</summary>
    public void Move(double across, double down, double viewWidth, double viewHeight, TimeSpan elapsed)
    {
        double area = elapsed > TimeSpan.Zero
            ? (Math.Abs(down) * viewWidth + Math.Abs(across) * viewHeight) / elapsed.TotalSeconds
            : 0;
        // Smoothed: a single frame's step says little, and a jump with nothing before it counts in full.
        _area = elapsed > NewMovementAfter ? area : _area * 0.6 + area * 0.4;
    }

    /// <summary>The view stands still.</summary>
    public void Stop() => _area = 0;
}
