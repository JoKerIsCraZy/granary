namespace Granary.Core.Overlays;

/// <summary>A badge's size, or its place in the badges' area, at the web's 185 px poster.</summary>
public readonly record struct BadgeBox(double X, double Y, double Width, double Height);

/// <summary>Where the badges of a poster's foot and of an edge band stand, as the web's <c>BottomRows</c> and <c>BandMarks</c>.</summary>
public static class BadgeLayout
{
    // Rounding of the measured widths.
    private const double Tolerance = 0.5;

    /// <summary>
    /// Places the two bottom corners row by row, from the foot up: a badge shares its width only with the one beside it, so a
    /// long badge in one corner cuts none of the other's. A pair too wide for the card takes two lines, the right badge below.
    /// </summary>
    /// <param name="left">The left corner's badges from the top down; only their widths and heights count.</param>
    /// <returns>The left corner's places, then the right's, and the height of it all.</returns>
    public static (IReadOnlyList<BadgeBox> Places, double Height) BottomRows(IReadOnlyList<BadgeBox> left, IReadOnlyList<BadgeBox> right,
        double width, double gap, double stackGap)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var places = new BadgeBox[left.Count + right.Count];
        int levels = Math.Max(left.Count, right.Count);
        double y = 0;
        for (int level = 0; level < levels; level++)
        {
            // The shorter corner lines up with the foot.
            int start = left.Count - levels + level;
            int end = right.Count - levels + level;
            if (level > 0)
            {
                y += stackGap;
            }
            if (start >= 0 && end >= 0 && left[start].Width + gap + right[end].Width <= width + Tolerance)
            {
                double height = Math.Max(left[start].Height, right[end].Height);
                PlaceLeft(start, y + height - left[start].Height);
                PlaceRight(end, y + height - right[end].Height);
                y += height;
                continue;
            }
            if (start >= 0)
            {
                PlaceLeft(start, y);
                y += left[start].Height;
            }
            if (end >= 0)
            {
                y += start >= 0 ? stackGap : 0;
                PlaceRight(end, y);
                y += right[end].Height;
            }
        }
        return (places, y);

        void PlaceLeft(int index, double top) => places[index] = left[index] with { X = 0, Y = top, Width = Math.Min(left[index].Width, width) };

        void PlaceRight(int index, double top)
        {
            double wide = Math.Min(right[index].Width, width);
            places[left.Count + index] = right[index] with { X = width - wide, Y = top, Width = wide };
        }
    }

    /// <summary>
    /// How many marks of a band fit whole, each after the first behind a divider with a gap on both sides; at least one, which
    /// then ends in an ellipsis. A mark cut short ("AT…") would say nothing.
    /// </summary>
    public static int BandMarks(IReadOnlyList<double> widths, double width, double gap, double divider)
    {
        ArgumentNullException.ThrowIfNull(widths);
        double taken = 0;
        for (int i = 0; i < widths.Count; i++)
        {
            taken += (i > 0 ? gap + divider + gap : 0) + widths[i];
            if (i > 0 && taken > width + Tolerance)
            {
                return i;
            }
        }
        return widths.Count;
    }
}
