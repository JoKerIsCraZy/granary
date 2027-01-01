namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>
/// The piece of a cell's slanting lines that is drawn. Time without listings can be days long, too wide to draw in one, so the
/// piece is a little wider than the screen and follows it by whole lines: nobody sees it move. The lines keep their place on the
/// lanes, not in the cell, which begins earlier once earlier time is read.
/// </summary>
/// <param name="Left">Where it begins on the lanes, at or before what is on screen of the cell: the cell cuts the rest.</param>
public readonly record struct GuideHatch(double Left, double Width)
{
    /// <summary>A line is the last of every 8 px across them, as the web's <c>transparent 0 7px, var(--border) 7px 8px</c>.</summary>
    public const double From = 7;
    public const double To = 8;

    /// <summary>
    /// How far the piece moves at a time: 35 of the web's lines, which take 395.98 px. A whole number, also of a screen's own pixels
    /// at 125, 150 and 175%, keeps every line as sharp as it was.
    /// </summary>
    public const double Step = 396;

    private const int LinesInStep = 35;

    /// <summary>The web's 8 px, but for the trace that makes a step a whole number.</summary>
    public static readonly double Period = Step / (LinesInStep * Math.Sqrt(2));

    /// <summary>
    /// The piece for a cell. Its width depends on the cell's and the screen's, never on where the grid is: a scroll only moves it.
    /// </summary>
    /// <param name="left">Where the cell begins on the lanes, and <paramref name="right"/> where it ends.</param>
    /// <param name="from">Where on the lanes the screen begins.</param>
    /// <param name="width">How much of the lanes is on screen.</param>
    public static GuideHatch Of(double left, double right, double from, double width)
    {
        double shown = Math.Min(right - left, width);
        if (!(shown > 0))
        {
            return default;
        }
        double start = Math.Max(left, Math.Min(from, right - shown));
        return new GuideHatch(Math.Floor(start / Step) * Step, (Math.Ceiling(shown / Step) + 1) * Step);
    }
}
