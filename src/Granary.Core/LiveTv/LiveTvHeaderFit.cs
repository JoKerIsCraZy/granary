namespace Granary.Core.LiveTv;

/// <summary>
/// How the search and the two views of the Live page's header stand at the width it has, from how wide its texts are in the
/// viewer's language (the header of the web's <c>pages/tv/LiveTV.tsx</c>, which wraps by its content).
/// </summary>
/// <param name="IsBesideTitle">Both stand at the right of the title; else on a line under it.</param>
/// <param name="IsOneLine">The views stand beside the search; else under it, each over the whole width.</param>
/// <param name="SearchWidth">The search's width; for two lines it takes them whole.</param>
public readonly record struct LiveTvHeaderFit(bool IsBesideTitle, bool IsOneLine, double SearchWidth)
{
    /// <summary>Between the title and the search, and between the search and the views.</summary>
    public const double TitleGap = 16;
    public const double Gap = 8;

    // The web's w-80 from 64rem, w-60 below, and its two lines below 32rem.
    private const double WideFrom = 1024;
    private const double WideSearch = 320;
    private const double Search = 240;
    private const double OneLineFrom = 512;

    // The web lets the search shrink beside long texts; narrower than this it gets a line of its own.
    private const double LeastSearch = 180;

    /// <param name="width">The header's width.</param>
    /// <param name="title">How wide the title and the line under it are.</param>
    /// <param name="views">How wide the two views are with their texts.</param>
    public static LiveTvHeaderFit At(double width, double title, double views)
    {
        double room = width - title - TitleGap - Gap - views;
        if (width >= WideFrom && room >= WideSearch)
        {
            return new(true, true, WideSearch);
        }
        if (room >= Search)
        {
            return new(true, true, Search);
        }
        double line = width - Gap - views;
        return width >= OneLineFrom && line >= LeastSearch ? new(false, true, Math.Min(line, Search)) : new(false, false, width);
    }
}
