using System.Globalization;

namespace Granary.Core.Overlays;

/// <summary>An ARGB colour of a badge.</summary>
public readonly record struct BadgeColor(byte A, byte R, byte G, byte B)
{
    public static readonly BadgeColor Transparent = new(0, 0, 0, 0);
    public static readonly BadgeColor White = new(255, 255, 255, 255);
    public static readonly BadgeColor Black = new(255, 0, 0, 0);

    // Halves round up, as a browser rounds a colour (0.7 alpha is 179, not 178).
    public static BadgeColor Rgba(byte r, byte g, byte b, double alpha) => new(Byte(Math.Clamp(alpha, 0, 1) * 255), r, g, b);

    /// <summary>"#RRGGBB"; null for anything else.</summary>
    public static BadgeColor? FromHex(string? hex) => Digits(hex, 6) is { } value
        ? new(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value)
        : null;

    /// <summary>"#RRGGBBAA", as a style stores its fill and border; null for anything else.</summary>
    public static BadgeColor? FromHexWithAlpha(string? hex) => Digits(hex, 8) is { } value
        ? new((byte)value, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8))
        : null;

    /// <summary>CSS's <c>color-mix(in srgb, accent p%, base)</c>: premultiplied, as browsers mix a colour with a see-through one.</summary>
    public static BadgeColor Mix(BadgeColor accent, double share, BadgeColor background)
    {
        double a1 = accent.A / 255.0 * share;
        double a2 = background.A / 255.0 * (1 - share);
        double alpha = a1 + a2;
        if (alpha <= 0)
        {
            return Transparent;
        }
        byte Channel(byte c1, byte c2) => Byte((c1 * a1 + c2 * a2) / alpha);
        return new(Byte(alpha * 255), Channel(accent.R, background.R), Channel(accent.G, background.G), Channel(accent.B, background.B));
    }

    /// <summary>The WCAG contrast ratio between two colours, their alpha left out, as the web's <c>contrastRatio</c>.</summary>
    public static double Contrast(BadgeColor a, BadgeColor b)
    {
        double first = a.Luminance;
        double second = b.Luminance;
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    /// <summary>Black or white, whichever reads better on this fill (the web's <c>readableTextOn</c>).</summary>
    public BadgeColor ReadableText() => Contrast(this, Black) > Contrast(this, White) ? Black : White;

    private double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);

    private static double Linear(byte part)
    {
        double channel = part / 255.0;
        return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    private static uint? Digits(string? hex, int count) =>
        hex is ['#', .. var digits] && digits.Length == count && digits.All(char.IsAsciiHexDigit)
            ? uint.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : null;

    private static byte Byte(double value) => (byte)Math.Round(value, MidpointRounding.AwayFromZero);
}
