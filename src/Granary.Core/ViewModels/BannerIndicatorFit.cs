namespace Granary.Core.ViewModels;

/// <summary>
/// What of the counter ("01 —— 05"), the progress rail and the pause button fits at the foot of Home's banner beside Play and
/// More Info. As the web's HeroBanner the rail is 144 px, 80 px in less room and gone in still less; the pause button always
/// stays. The web asks the window's width; the banner here has less of it while the sidebar is open.
/// </summary>
/// <param name="RailWidth">0 when there is no room for a rail.</param>
public readonly record struct BannerIndicatorFit(double RailWidth, bool ShowsCounter)
{
    public const double LongRail = 144;
    public const double ShortRail = 80;

    /// <summary>From the banner's sides to its buttons.</summary>
    public const double Margin = 48;

    /// <summary>The air kept between More Info and whatever comes next.</summary>
    public const double Gap = 24;

    /// <summary>Between the counter, the rail and the pause button.</summary>
    public const double Spacing = 12;

    /// <summary>The counter's width: twice two digits of the monospaced font and the line between them.</summary>
    public const double CounterWidth = 96;

    public const double PauseWidth = 28;

    /// <param name="width">The banner's width.</param>
    /// <param name="buttons">The width of Play and More Info together; a slide with nothing to play has only the second.</param>
    public static BannerIndicatorFit For(double width, double buttons)
    {
        double room = width - (2 * Margin) - buttons - Gap;
        const double counter = CounterWidth + Spacing + PauseWidth;
        return room >= counter + LongRail + Spacing ? new(LongRail, true)
            : room >= counter + ShortRail + Spacing ? new(ShortRail, true)
            : new(0, room >= counter);
    }
}
