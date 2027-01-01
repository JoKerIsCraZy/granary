namespace Granary.Core.Artwork;

/// <summary>A line of a hatching, from its lower left end to its upper right one.</summary>
public readonly record struct HatchLine(double X1, double Y1, double X2, double Y2);

/// <summary>
/// The slanting lines of Silo's web over what is not there, its <c>repeating-linear-gradient(135deg, …)</c>, as lines to
/// draw: WinUI cannot repeat a gradient without fading what lies over it.
/// </summary>
public static class HatchLines
{
    /// <summary>The middles of the lines over a box; none for one without a size, or where the lines are none.</summary>
    /// <param name="from">Where a line starts within each period, in pixels across the lines, counted from the top left corner.</param>
    /// <param name="to">Where it ends: a line is as thick as the two are apart.</param>
    public static IReadOnlyList<HatchLine> Of(double width, double height, double from, double to, double period)
    {
        // Each is false for a number that is none. Lines less than a pixel apart are no pattern, and would be endless ones.
        bool hasSize = double.IsFinite(width) && double.IsFinite(height) && width > 0 && height > 0;
        bool hasLines = from >= 0 && to > from && period >= to && period >= 1 && double.IsFinite(period);
        if (!hasSize || !hasLines)
        {
            return [];
        }
        // A line's ends are square to it, so it runs on past the box, which cuts it.
        double past = to - from;
        List<HatchLine> lines = [];
        for (double start = from; start * Math.Sqrt(2) < width + height; start += period)
        {
            // Every point of a line has the same x + y.
            double sum = (start + (past / 2)) * Math.Sqrt(2);
            double left = Math.Max(0, sum - height) - past;
            double right = Math.Min(width, sum) + past;
            lines.Add(new HatchLine(left, sum - left, right, sum - right));
        }
        return lines;
    }
}
