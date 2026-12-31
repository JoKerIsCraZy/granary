using Granary.Core.Api.Catalog;

namespace Granary.Core.ViewModels.Detail;

/// <summary>
/// The profile's rating on Silo's scale, 1 to 10, shown as five stars with half stars: 7 is three and a half stars, 0 is
/// no rating. What a click, OK or a drag on the stars makes of it, as the web's <c>StarRating.tsx</c>.
/// </summary>
public static class RatingScore
{
    public const int StarCount = RatingSet.Max / 2;

    /// <summary>The rating that fills star <paramref name="star"/> (1 to 5) whole.</summary>
    public static int OfStar(int star) => star * 2;

    /// <summary>The star (1 to 5) a rating ends in; 0 without one.</summary>
    public static int StarOf(int score) => (score + 1) / 2;

    /// <summary>The rating in stars, for a screen reader's "3.5 stars".</summary>
    public static decimal Stars(int score) => score / 2m;

    /// <summary>How much of star <paramref name="star"/> (1 to 5) a rating fills: 0, 0.5 or 1.</summary>
    public static double Fill(int star, int score) => Math.Clamp(score - OfStar(star - 1), 0, 2) / 2.0;

    /// <summary>A click or a tap fills the whole star, or clears the rating when that star is the one set.</summary>
    public static int Clicked(int star, int current) => OfStar(star) == current ? 0 : OfStar(star);

    /// <summary>
    /// OK on a star: the whole star, then its half, then no rating. A remote cannot drag, and the arrows only move between
    /// the stars, so this is its way to a half star (Silo's phone app steps the set star to its half too).
    /// </summary>
    public static int Pressed(int star, int current)
    {
        int whole = OfStar(star);
        return current == whole ? whole - 1 : current == whole - 1 ? 0 : whole;
    }

    /// <summary>
    /// The rating under a sideways drag: the half star nearest to <paramref name="position"/>, counted in stars from the
    /// first one's leading edge. Past either end it is the first or the last half.
    /// </summary>
    public static int Dragged(double position) =>
        (int)Math.Clamp(Math.Floor(position * 2) + 1, RatingSet.Min, RatingSet.Max);
}
