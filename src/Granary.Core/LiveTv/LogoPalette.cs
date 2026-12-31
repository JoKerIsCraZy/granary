namespace Granary.Core.LiveTv;

/// <summary>
/// What a channel logo's pixels say of the ground to set it on (the web's <c>lib/tv/channelLogo.ts</c>): whether its art is
/// light or dark, and the color it is mostly. It is read from a small copy of the logo.
/// </summary>
/// <param name="Tone"><c>light</c> or <c>dark</c>; null for a logo with a ground of its own, and for art between the two.</param>
/// <param name="Color">As <c>#RRGGBB</c>; null for art without color.</param>
public sealed record LogoPalette(string? Tone, string? Color)
{
    /// <summary>The copy's width and height in pixels.</summary>
    public const int Sample = 16;

    /// <summary>Nothing can be said: the pixels could not be read.</summary>
    public static LogoPalette None { get; } = new(null, null);

    /// <summary>The palette of pixels of four bytes, blue, green, red and alpha, with the colors not multiplied by it.</summary>
    public static LogoPalette Of(ReadOnlySpan<byte> bgra) => new(ToneOf(bgra), ColorOf(bgra));

    // The pixels' mean, each counted by how much color it has, so white letters and black outlines do not grey a mark.
    private static string? ColorOf(ReadOnlySpan<byte> bgra)
    {
        double red = 0, green = 0, blue = 0, weight = 0;
        for (int at = 0; at + 3 < bgra.Length; at += 4)
        {
            var (b, g, r) = (bgra[at], bgra[at + 1], bgra[at + 2]);
            double most = Math.Max(r, Math.Max(g, b));
            if (bgra[at + 3] == 0 || most == 0)
            {
                continue;
            }
            // Saturation, less for the nearly black: 0 for any grey.
            double chroma = (most - Math.Min(r, Math.Min(g, b))) / most * (most / 255);
            double counted = bgra[at + 3] / 255.0 * chroma * chroma;
            red += r * counted;
            green += g * counted;
            blue += b * counted;
            weight += counted;
        }
        // Too little color in all of it to call it one.
        return weight == 0 || weight < bgra.Length / 4 * 0.02 ? null : $"#{Byte(red / weight):X2}{Byte(green / weight):X2}{Byte(blue / weight):X2}";
    }

    private static string? ToneOf(ReadOnlySpan<byte> bgra)
    {
        double weight = 0, light = 0;
        int clear = 0;
        for (int at = 0; at + 3 < bgra.Length; at += 4)
        {
            double alpha = bgra[at + 3] / 255.0;
            if (alpha < 0.5)
            {
                clear++;
            }
            // Relative luminance, near enough for a choice of two grounds.
            light += ((0.2126 * bgra[at + 2]) + (0.7152 * bgra[at + 1]) + (0.0722 * bgra[at])) / 255 * alpha;
            weight += alpha;
        }
        if (weight == 0 || clear < bgra.Length / 4 * 0.05)
        {
            return null;
        }
        return (light / weight) switch
        {
            >= 0.6 => "light",
            <= 0.45 => "dark",
            _ => null,
        };
    }

    private static byte Byte(double value) => (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
}
