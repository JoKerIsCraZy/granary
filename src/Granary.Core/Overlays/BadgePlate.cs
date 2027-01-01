namespace Granary.Core.Overlays;

/// <summary>
/// The shape a badge's word stands on, as a picture: its fill, border, round corners and shadow, in device pixels. A library
/// shows hundreds of badges in a few shapes. WinUI draws each round border anew, which took a third of the time a page of
/// cards needs, so each shape is drawn once here and every badge of that shape shows the same picture, stretched between its
/// two ends to the badge's width.
/// </summary>
/// <param name="Width">The shape's own, without its shadow; of a badge wider than its two ends just those and the pixel between.</param>
/// <param name="LeftRadius">The corners' on the left: 0 on a tab at the artwork's left edge.</param>
/// <param name="Across">The border's width at the top and the foot.</param>
/// <param name="Mark">The left edge's own colour, as wide as <paramref name="LeftEdge"/>; null where the border is one colour all round.</param>
public readonly record struct BadgePlate(int Width, int Height, double LeftRadius, double RightRadius, double Across, double LeftEdge, double RightEdge,
    BadgeColor Fill, BadgeColor Edge, BadgeColor? Mark, BadgeShadow? Shadow)
{
    // Each pixel of an edge is looked at this many times both ways, for smooth curves.
    private const int Looks = 8;

    /// <summary>The pixels the shadow needs on each side of the shape.</summary>
    public int Spread => Shadow is { } shadow ? (int)Math.Ceiling(shadow.Blur + shadow.Down) : 0;

    public int PixelWidth => Width + 2 * Spread;

    public int PixelHeight => Height + 2 * Spread;

    /// <summary>The ends that are not stretched, their shadow included; what lies between them is the same all along.</summary>
    public int LeftEnd => Spread + End(LeftRadius, LeftEdge, Across);

    public int RightEnd => Spread + End(RightRadius, RightEdge, Across);

    /// <summary>Whether a wider badge can show this plate stretched; one narrower than the two ends has a plate of its own width.</summary>
    public bool IsStretched => PixelWidth == LeftEnd + 1 + RightEnd;

    /// <summary>
    /// The plate of a badge this large in device pixels, in its style and colours; null for bare text, which has none.
    /// </summary>
    /// <param name="left">The border's width on the left, in the web's pixels; 0 on a tab at the artwork's left edge.</param>
    /// <param name="density">The device pixels in one of the web's.</param>
    public static BadgePlate? Of(OverlayPreset preset, BadgeColors colors, int width, int height, double left, double right, bool isLeftTab,
        bool isRightTab, double density)
    {
        ArgumentNullException.ThrowIfNull(preset);
        bool hasEdge = preset.BorderWidth > 0 || left > 0 || right > 0;
        if (width <= 0 || height <= 0 || (colors.Fill.A == 0 && !hasEdge && preset.BoxShadow is null))
        {
            return null;
        }
        double radius = Math.Min((preset.CornerRadius ?? height) * density, height / 2.0);
        // With both, a mark on the left and a border of the profile's own; with a mark alone that is the border's colour.
        var mark = isLeftTab ? null : colors.LeftBorder;
        var shadow = preset.BoxShadow is { } box ? new BadgeShadow(box.Down * density, box.Blur * density, box.Color) : null;
        var plate = new BadgePlate(width, height, isLeftTab ? 0 : radius, isRightTab ? 0 : radius, preset.BorderWidth * density, left * density,
            right * density, colors.Fill, colors.Border, mark, shadow);
        int ends = End(plate.LeftRadius, plate.LeftEdge, plate.Across) + 1 + End(plate.RightRadius, plate.RightEdge, plate.Across);
        return plate with { Width = Math.Min(width, ends) };
    }

    /// <summary>The picture, row by row: blue, green, red and opacity, the colours premultiplied, as a WriteableBitmap holds them.</summary>
    public byte[] Draw()
    {
        byte[] pixels = new byte[PixelWidth * PixelHeight * 4];
        for (int y = 0; y < PixelHeight; y++)
        {
            for (int x = 0; x < PixelWidth; x++)
            {
                Pixel(x - Spread, y - Spread).CopyTo(pixels.AsSpan((y * PixelWidth + x) * 4));
            }
        }
        return pixels;
    }

    private byte[] Pixel(int x, int y)
    {
        var outer = new Shape(0, 0, Width, Height, LeftRadius, LeftRadius, RightRadius, RightRadius).Fitted();
        // The border's inner side is rounded by what it leaves of the radius, as CSS's.
        var inner = new Shape(LeftEdge, Across, Width - RightEdge, Height - Across, outer.LeftX - LeftEdge, outer.LeftY - Across,
            outer.RightX - RightEdge, outer.RightY - Across);
        int filled = 0;
        int edged = 0;
        int marked = 0;
        for (int i = 0; i < Looks * Looks; i++)
        {
            double atX = x + (i % Looks + 0.5) / Looks;
            double atY = y + (i / Looks + 0.5) / Looks;
            if (!outer.Holds(atX, atY))
            {
                continue;
            }
            filled++;
            if (!inner.Holds(atX, atY))
            {
                edged++;
                marked += Mark is not null && atX < LeftEdge ? 1 : 0;
            }
        }
        const double All = Looks * Looks;
        var drawn = default(Ink);
        if (Shadow is { } shadow && filled < All)
        {
            double darkness = Falloff((outer.Distance(x + 0.5, y + 0.5 - shadow.Down)) / (shadow.Blur / 2));
            drawn = drawn.Under(shadow.Color, darkness * (1 - filled / All));
        }
        // As the web's, whose fill lies under the border too: a see-through white edge lightens it.
        drawn = drawn.Under(Fill, filled / All).Under(Edge, (edged - marked) / All).Under(Mark ?? default, marked / All);
        return drawn.Bytes();
    }

    private static int End(double radius, double edge, double across) => (int)Math.Ceiling(Math.Max(Math.Max(radius, across), edge));

    // How much of a blurred edge's darkness is left this many deviations outside it: a half on the edge itself.
    private static double Falloff(double deviations) => 1 / (1 + Math.Exp(1.7 * deviations));

    // A rectangle whose corners are rounded alike on each side.
    private readonly record struct Shape(double Left, double Top, double Right, double Bottom, double LeftX, double LeftY, double RightX, double RightY)
    {
        // Corners that would meet are smaller, as CSS makes them.
        public Shape Fitted()
        {
            double room = LeftX + RightX > 0 ? Math.Min(1, (Right - Left) / (LeftX + RightX)) : 1;
            return this with { LeftX = LeftX * room, LeftY = LeftY * room, RightX = RightX * room, RightY = RightY * room };
        }

        public bool Holds(double x, double y)
        {
            if (x < Left || x > Right || y < Top || y > Bottom)
            {
                return false;
            }
            bool isLeft = x < Left + LeftX;
            if (!isLeft && x <= Right - RightX)
            {
                return true;
            }
            (double reachX, double reachY) = isLeft ? (LeftX, LeftY) : (RightX, RightY);
            double down = Math.Max(Top + reachY - y, y - (Bottom - reachY));
            if (reachX <= 0 || reachY <= 0 || down <= 0)
            {
                return true;
            }
            double across = (isLeft ? Left + LeftX - x : x - (Right - RightX)) / reachX;
            return across * across + down / reachY * (down / reachY) <= 1;
        }

        // To the edge, negative inside.
        public double Distance(double x, double y)
        {
            // The corner this point is at, as Holds takes it; 0 between the two.
            bool isLeft = x < Left + LeftX;
            double radius = isLeft ? LeftX : x > Right - RightX ? RightX : 0;
            double across = isLeft ? Left + radius - x : x - (Right - radius);
            double down = Math.Max(Top + radius - y, y - (Bottom - radius));
            if (radius <= 0 || across <= 0 || down <= 0)
            {
                // A straight side, or a square corner.
                across = Math.Max(Left - x, x - Right);
                down = Math.Max(Top - y, y - Bottom);
                radius = 0;
            }
            return across > 0 && down > 0 ? Math.Sqrt(across * across + down * down) - radius : Math.Max(across, down);
        }
    }

    // A pixel's colour so far, premultiplied.
    private readonly record struct Ink(double A, double R, double G, double B)
    {
        // This pixel under a colour that covers so much of it.
        public Ink Under(BadgeColor color, double covered)
        {
            double alpha = color.A / 255.0 * covered;
            double left = 1 - alpha;
            return new(alpha + A * left, color.R / 255.0 * alpha + R * left, color.G / 255.0 * alpha + G * left, color.B / 255.0 * alpha + B * left);
        }

        public byte[] Bytes() => [Byte(B), Byte(G), Byte(R), Byte(A)];

        private static byte Byte(double part) => (byte)Math.Round(Math.Clamp(part, 0, 1) * 255);
    }
}
