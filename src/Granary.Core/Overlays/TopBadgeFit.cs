namespace Granary.Core.Overlays;

/// <summary>What a badge in the top left corner is made of, in pixels, for <see cref="TopBadgeFit"/> to fit it.</summary>
/// <param name="Border">Both side borders together; the paddings are both sides' too.</param>
/// <param name="Media">The icon, image or source chip ahead of the text; 0 without one.</param>
/// <param name="Gap">Between the two; 0 unless there are both.</param>
/// <param name="HasWordmark">The icon is a word ("ATMOS"), which may shrink; any other keeps its size.</param>
/// <param name="HasChip">The media is a source chip: its text condenses with the score's.</param>
public readonly record struct BadgeParts(double Border, double Padding, double CompactPadding, double Media, double Text, double Gap, double CompactGap,
    bool HasWordmark = false, bool HasChip = false, bool CanSplit = false, bool CanStackRating = false);

public enum BadgeFitKind
{
    /// <summary>One line, perhaps tighter, condensed or cut short.</summary>
    Single,

    /// <summary>Each part of a combined badge on its own line.</summary>
    Split,

    /// <summary>A rating's source over its score.</summary>
    StackRating,

    Hidden,
}

/// <summary>How a badge fits its room.</summary>
/// <param name="IsCompact">With less padding, and less space beside its icon.</param>
/// <param name="ScaleX">How far its letters are condensed, 1 for not at all.</param>
/// <param name="ShrinksWordmark">Its icon, a word, shrinks to the room.</param>
/// <param name="TextRoom">The width its text ends in, with an ellipsis; null for a text shown whole.</param>
public readonly record struct BadgeFit(BadgeFitKind Kind, bool IsCompact = false, double ScaleX = 1, bool ShrinksWordmark = false, double? TextRoom = null);

/// <summary>
/// Fits the badges in the top left corner beside the watch status, as the web's <c>topBadgeFit.ts</c> (Silo's apps fit theirs
/// alike): with less padding, then condensed, then a combined badge on two lines and a rating's source over its score, and
/// only then cut short.
/// </summary>
public static class TopBadgeFit
{
    /// <summary>The padding and the space beside an icon of a badge that has to save width, at the web's 185 px poster.</summary>
    public const double CompactPaddingX = 3;
    public const double CompactIconGap = 2;

    private const double LeastCondensed = 0.8;
    private const double LeastRatingScale = 0.5;
    private const double Tolerance = 0.5;
    // Kept free beside condensed letters, so rounding never clips the last one.
    private const double Breathing = 1;

    public static BadgeFit Fit(BadgeParts parts, double room)
    {
        if (room <= 0)
        {
            return new(BadgeFitKind.Hidden);
        }
        if (parts.Border + parts.Padding + parts.Media + parts.Gap + parts.Text <= room + Tolerance)
        {
            return new(BadgeFitKind.Single);
        }
        if (parts.Border + parts.CompactPadding + parts.Media + parts.CompactGap + parts.Text <= room + Tolerance)
        {
            return new(BadgeFitKind.Single, IsCompact: true);
        }
        double inner = room - parts.Border - parts.CompactPadding;
        if (parts.HasWordmark && parts.Text == 0)
        {
            return inner <= 0 ? new(BadgeFitKind.Hidden) : new(BadgeFitKind.Single, IsCompact: true, ShrinksWordmark: true);
        }
        double media = parts.HasChip ? 0 : parts.Media;
        double letters = parts.Text + (parts.HasChip ? parts.Media : 0);
        double budget = inner - parts.CompactGap - media - Breathing;
        if (letters > 0 && budget > 0 && letters * LeastCondensed <= budget)
        {
            return new(BadgeFitKind.Single, IsCompact: true, ScaleX: Math.Clamp(budget / letters, LeastCondensed, 1));
        }
        if (parts.CanSplit)
        {
            return new(BadgeFitKind.Split);
        }
        if (parts.CanStackRating)
        {
            return new(inner <= 0 ? BadgeFitKind.Hidden : BadgeFitKind.StackRating);
        }
        double textRoom = inner - parts.CompactGap - media;
        return inner <= 0 || parts.Text <= 0 || textRoom <= 0
            ? new(BadgeFitKind.Hidden)
            : new(BadgeFitKind.Single, IsCompact: true, ScaleX: LeastCondensed, ShrinksWordmark: parts.HasWordmark, TextRoom: textRoom);
    }

    /// <summary>The scale at which a stacked rating's wider line fits, down to a half; null when even that is too wide.</summary>
    public static double? RatingScale(double room, double chrome, double widestLine)
    {
        double inner = room - chrome;
        if (inner <= 0)
        {
            return null;
        }
        if (widestLine <= inner + Tolerance)
        {
            return 1;
        }
        double scale = inner / widestLine;
        return scale < LeastRatingScale ? null : scale;
    }
}
