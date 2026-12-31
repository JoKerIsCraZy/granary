namespace Granary.Core.Playback;

/// <summary>A piece of the seek bar between two chapter cuts, in pixels.</summary>
public readonly record struct SeekBarSegment(double Start, double End)
{
    public double Width => End - Start;
}

/// <summary>
/// The seek bar cut where chapters start, as the web's <c>SeekBar</c> masks its track: a gap of two pixels at each start,
/// none so close to an end that it would leave a sliver.
/// </summary>
public static class SeekBarSegments
{
    public const double Gap = 2;

    // The web cuts between half a percent and 99.5 percent of the title.
    private const double Margin = 0.005;

    /// <param name="chapterStarts">Where chapters start, in seconds, in any order.</param>
    /// <param name="duration">The title's length in seconds.</param>
    /// <param name="width">The track's width in pixels.</param>
    /// <returns>The pieces from left to right, the whole track without a cut; none without a width.</returns>
    public static IReadOnlyList<SeekBarSegment> Of(IEnumerable<double> chapterStarts, double duration, double width)
    {
        ArgumentNullException.ThrowIfNull(chapterStarts);
        if (!(width > 0))
        {
            return [];
        }
        if (!(duration > 0))
        {
            return [new(0, width)];
        }
        var segments = new List<SeekBarSegment>();
        double from = 0;
        foreach (double share in chapterStarts.Select(start => start / duration).Where(share => share is > Margin and < 1 - Margin).Order())
        {
            double cut = share * width;
            // Two chapters that start within a gap make one cut, not a piece without width.
            if (cut - Gap / 2 > from)
            {
                segments.Add(new(from, cut - Gap / 2));
            }
            from = Math.Max(from, cut + Gap / 2);
        }
        if (width > from)
        {
            segments.Add(new(from, width));
        }
        return segments;
    }

    /// <summary>What of <paramref name="segment"/> lies between two places of the track; null when nothing does.</summary>
    public static SeekBarSegment? Within(SeekBarSegment segment, double from, double to)
    {
        double start = Math.Max(segment.Start, from);
        double end = Math.Min(segment.End, to);
        return end > start ? new(start, end) : null;
    }
}
