namespace Granary.Core.Navigation;

/// <summary>The sizes of a title page's head, as the web's <c>DetailHero</c>, <c>DetailTitle</c> and <c>detailLayout.css</c>.</summary>
public static class DetailHeroLayout
{
    private const double LeastSeriesHeight = 384;
    private const double MostHeight = 704;

    private const double WideTitle = 72;
    private const double NarrowTitle = 48;
    private const double EpisodeTitle = 36;
    private const double NarrowSeriesTitle = 30;

    // A bounded title's line box, which leaves the letters' tails room; a movie's stands tighter.
    private const double BoundedLeading = 1.15;
    private const double Leading = 0.98;

    /// <summary>
    /// The least height of the head on a page <paramref name="pageHeight"/> high, its text at the bottom: 72 % of it for a
    /// movie, and for a series and its episodes 58 %, but at least 384 px, so the episodes start on the first screen. Never
    /// more than 704 px: the web stops only a series there, and on a tall window a movie's head was mostly empty.
    /// </summary>
    public static double MinHeight(double pageHeight, bool isSeries)
    {
        double height = double.IsFinite(pageHeight) ? Math.Max(0, pageHeight) : 0;
        return isSeries ? Math.Clamp(height * 0.58, LeastSeriesHeight, MostHeight) : Math.Min(height * 0.72, MostHeight);
    }

    /// <summary>
    /// The sizes to try for a title, the first that fits wins: the font size, its line height and how many lines it may take
    /// (0 for any number). A movie's title has one size and wraps freely. A series' and an episode's keep to two lines and step
    /// down twice until they fit, the smallest in three lines; in a window under 1024 px they have one size and three lines.
    /// </summary>
    public static IReadOnlyList<DetailTitleStep> TitleSteps(bool isSeries, bool isEpisode, bool isNarrow)
    {
        if (!isSeries && !isEpisode)
        {
            double movie = isNarrow ? NarrowTitle : WideTitle;
            return [new DetailTitleStep(movie, movie * Leading, 0)];
        }
        if (isNarrow)
        {
            return [Bounded(NarrowSeriesTitle, 3)];
        }
        double size = isEpisode ? EpisodeTitle : WideTitle;
        return [Bounded(size, 2), Bounded(size * 5 / 6, 2), Bounded(size * 2 / 3, 3)];

        static DetailTitleStep Bounded(double size, int lines) => new(size, size * BoundedLeading, lines);
    }
}

/// <summary>One size a title may have; see <see cref="DetailHeroLayout.TitleSteps"/>.</summary>
public readonly record struct DetailTitleStep(double FontSize, double LineHeight, int MaxLines)
{
    /// <summary>A title laid out this high keeps to its lines.</summary>
    public bool Fits(double height) => MaxLines == 0 || height <= (LineHeight * MaxLines) + 1;
}
