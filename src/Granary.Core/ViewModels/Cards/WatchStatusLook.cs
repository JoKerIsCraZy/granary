namespace Granary.Core.ViewModels.Cards;

/// <summary>
/// The sizes of a card's watch status, the watched check or the episodes left, as the web's <c>watchStatusMetrics</c>
/// (<c>overlayScale.ts</c>): they follow the artwork within bounds, so the check neither covers a small poster nor gets lost
/// on a big one, and grow with Windows' text size to 1.35 times.
/// </summary>
/// <param name="CheckDiameter">The watched check's disc.</param>
/// <param name="CountHeight">The pill with the episodes left, and the least it is wide.</param>
/// <param name="Inset">From the artwork's top and right edge.</param>
public readonly record struct WatchStatusLook(double CheckDiameter, double CountHeight, double FontSize, double Inset)
{
    /// <summary>The least space between the badges in the top left corner and the status.</summary>
    public const double Gap = 3;

    private const double MostTextScale = 1.35;

    public static WatchStatusLook Of(double artworkWidth, double artworkHeight, bool isWide, double textScale = 1)
    {
        double text = Math.Clamp(textScale, 1, MostTextScale);
        return new(
            (isWide ? Within(artworkHeight * 0.125, 18, 24) : Within(artworkWidth * 0.11, 16, 20)) * text,
            Within(artworkWidth * 0.14, 20, 24) * text,
            Within(artworkWidth * 0.085, 11, 13) * text,
            Within(Math.Min(artworkWidth, artworkHeight) * 0.045, 5, 9) * text);
    }

    private static double Within(double value, double least, double most) => Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), least, most);
}
