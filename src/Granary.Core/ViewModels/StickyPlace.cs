namespace Granary.Core.ViewModels;

/// <summary>
/// Where a panel that stays in sight stands in a scrolled page (CSS's <c>position: sticky</c>): it moves down its column with
/// the scroll, never past the column's end.
/// </summary>
/// <param name="Start">The panel's top in the page, unmoved.</param>
/// <param name="Room">How far down the panel can go.</param>
public readonly record struct StickyPlace(double Start, double Room)
{
    /// <summary>What a panel in sight keeps to the top of the page's view.</summary>
    public const double Gap = 24;

    /// <summary>
    /// The panel's way down, as a composition expression: <c>scroll</c> is the scroller's manipulation, <c>p</c> holds
    /// <c>start</c> (<see cref="Start"/> less <see cref="Gap"/>) and <c>room</c>.
    /// </summary>
    public const string Expression = "Clamp(-scroll.Translation.Y - p.start, 0, p.room)";

    /// <summary>
    /// The place of a panel <paramref name="height"/> high whose top is at <paramref name="top"/>, in a column that ends at
    /// <paramref name="columnEnd"/>. One too tall for the <paramref name="view"/> stays put, or its foot could never be seen.
    /// </summary>
    public static StickyPlace Of(double top, double height, double columnEnd, double view) =>
        new(top, height + (2 * Gap) > view ? 0 : Math.Max(0, columnEnd - top - height));
}
