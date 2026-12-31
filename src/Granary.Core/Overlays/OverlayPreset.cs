namespace Granary.Core.Overlays;

/// <summary>Where a badge style shows a badge's colour.</summary>
public enum AccentStrategy
{
    Fill,
    Border,
    Text,
}

/// <summary>A shadow straight below a badge or its text, at the web's 185 px poster; the web's never fall to a side.</summary>
public sealed record BadgeShadow(double Down, double Blur, BadgeColor Color);

/// <summary>A badge's colours in its style.</summary>
/// <param name="Border">All round, where the style has a border at all.</param>
/// <param name="LeftBorder">Square's mark of a coloured badge, on its left edge.</param>
public readonly record struct BadgeColors(BadgeColor Fill, BadgeColor Text, BadgeColor Border, BadgeColor? LeftBorder = null);

/// <summary>
/// How a badge style draws, at the web's reference poster width of 185 px (<c>lib/overlays/presets.ts</c>), with the
/// profile's own changes in it once <see cref="With"/> has added them.
/// </summary>
/// <param name="FontWeight">CSS's: 600 semibold, 700 bold, 800 extrabold.</param>
/// <param name="CharacterSpacing">XAML's thousandths of an em: 25 is Tailwind's tracking-wide, 100 tracking-widest.</param>
/// <param name="CornerRadius">Null for a full pill.</param>
/// <param name="PreferIcon">Badges with an icon show it unless the badge says otherwise.</param>
public sealed record OverlayPreset(OverlayPresetId Id, double FontSize, int FontWeight, int CharacterSpacing, double PaddingX, double PaddingY,
    double? CornerRadius, double StackGap, double IconSize, double IconGap, bool PreferIcon, AccentStrategy AccentStrategy)
{
    /// <summary>The poster width the sizes are for; a poster scales them with its width, a wide card keeps them.</summary>
    public const double ReferenceWidth = 185;

    // A colour's share in a fill of the profile's own.
    private const double OwnFillTint = 0.3;
    // From this opacity a fill, not the artwork, is behind the text.
    private const double SolidFill = 0.5;
    // The least contrast at which a badge's colour stays the text's on a solid fill.
    private const double AccentTextContrast = 3;
    // The least padding, in the font's size, of a badge the profile gave a fill or a border: bare text (Minimal, Edge band)
    // has next to none, and its letters would run into the frame.
    private const double FramedPaddingX = 0.6;
    private const double FramedPaddingY = 0.2;
    // An image in a whole badge's place stands higher than the text it replaces, so a logo reads as one.
    private const double ValueImageScale = 1.6;

    private static readonly BadgeShadow Raised = new(2, 6, BadgeColor.Rgba(0, 0, 0, 0.35));
    private static readonly BadgeShadow OffTheArtwork = new(1, 2, BadgeColor.Rgba(0, 0, 0, 0.85));
    private static readonly BadgeColor WhiteBorder = BadgeColor.Rgba(255, 255, 255, 0.15);
    // The web theme's own border colour, which a border without a colour takes.
    private static readonly BadgeColor ThemeBorder = new(255, 0x28, 0x28, 0x2E);

    // The style last drawn with a profile's own changes: every card on screen asks for the same one.
    private static OverlayPreset? _styled;

    public double BorderWidth { get; init; }

    /// <summary>The width of the border on the left edge of a coloured badge; 0 where the style has none.</summary>
    public double LeftBorderWidth { get; init; }

    public bool IsUppercase { get; init; } = true;

    /// <summary>A rating's source is a chip in the badge's colour ahead of its score, not a word ("IMDb 7.8").</summary>
    public bool HasSourceChips { get; init; }

    /// <summary>Each edge's badges are one strip of marks over a scrim, not stacks in its corners.</summary>
    public bool IsBand { get; init; }

    public BadgeShadow? TextShadow { get; init; }

    public BadgeShadow? BoxShadow { get; init; }

    /// <summary>What the profile changed of the style's colours; null for a style as it comes.</summary>
    public OverlayStyle? Style { get; private init; }

    /// <summary>A filled badge on a side of the poster is a tab flush with its edge; bare text keeps the corners' inset.</summary>
    public bool HasFlushRails => !IsBand && Id != OverlayPresetId.Minimal;

    public double ValueImageHeight => (FontSize + PaddingY * 2) * ValueImageScale;

    /// <summary>In the order the settings offer them. The radii of Minimal, Vibrant and Square are the web theme's own (8 and 10).</summary>
    public static IReadOnlyList<OverlayPreset> All { get; } =
    [
        new(OverlayPresetId.Minimal, 9, 600, 100, 4, 0, 8, 2, 10, 4, false, AccentStrategy.Text) { TextShadow = OffTheArtwork },
        new(OverlayPresetId.Classic, 10, 600, 25, 8, 2, null, 4, 11, 4, false, AccentStrategy.Fill) { BorderWidth = 1 },
        new(OverlayPresetId.Vibrant, 10, 700, 25, 8, 2, 10, 4, 12, 4, true, AccentStrategy.Fill)
        {
            BoxShadow = new(1, 2, BadgeColor.Rgba(0, 0, 0, 0.25)),
        },
        new(OverlayPresetId.Pill, 10, 600, 25, 10, 4, null, 4, 12, 4, true, AccentStrategy.Fill) { BorderWidth = 1 },
        new(OverlayPresetId.Square, 9, 700, 100, 6, 2, 8, 2, 10, 4, false, AccentStrategy.Border) { LeftBorderWidth = 2 },
        new(OverlayPresetId.Plate, 12, 800, 25, 7, 4, 6, 4, 13, 5, true, AccentStrategy.Border)
        {
            BorderWidth = 1,
            HasSourceChips = true,
            BoxShadow = Raised,
        },
        new(OverlayPresetId.Band, 12.5, 800, 25, 0, 1, 0, 7, 13, 3, false, AccentStrategy.Text)
        {
            IsBand = true,
            TextShadow = new(1, 3, BadgeColor.Rgba(0, 0, 0, 0.75)),
        },
    ];

    public static OverlayPreset Of(OverlayPresetId id) => All.First(preset => preset.Id == id);

    /// <summary>The style a profile's badges draw in, its own changes included.</summary>
    public static OverlayPreset Of(CardOverlayPrefs prefs)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        if (prefs.Style is not { } style)
        {
            return Of(prefs.Preset);
        }
        return _styled is { } known && known.Id == prefs.Preset && known.Style == style ? known : _styled = Of(prefs.Preset).With(style);
    }

    /// <summary>
    /// This style with a profile's changes in it, as the web's <c>applyOverlayStyle</c>. A solid fill without a text colour
    /// takes black or white text, since the style's own was for its own fill or the artwork; a see-through one leaves the
    /// text on the artwork, so it gets a shadow to stand off it, unless shadows are off.
    /// </summary>
    public OverlayPreset With(OverlayStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        double scale = style.Size ?? 1;
        double font = FontSize * scale;
        double paddingX = PaddingX * scale;
        double paddingY = PaddingY * scale;
        double fillAlpha = (BadgeColor.FromHexWithAlpha(style.Background)?.A ?? 0) / 255.0;
        if (fillAlpha > 0 || style.BorderWidth > 0)
        {
            paddingX = Math.Max(paddingX, font * FramedPaddingX);
            paddingY = Math.Max(paddingY, font * FramedPaddingY);
        }
        return this with
        {
            Style = style,
            FontSize = font,
            PaddingX = paddingX,
            PaddingY = paddingY,
            IconSize = IconSize * scale,
            IconGap = IconGap * scale,
            StackGap = StackGap * scale,
            FontWeight = style.FontWeight switch
            {
                OverlayFontWeight.Regular => 400,
                OverlayFontWeight.Semibold => 600,
                OverlayFontWeight.Extrabold => 800,
                _ => FontWeight,
            },
            IsUppercase = style.Uppercase ?? IsUppercase,
            CornerRadius = style.Shape switch
            {
                OverlayShape.Pill => null,
                OverlayShape.Rounded => 6,
                OverlayShape.Square => 2,
                _ => CornerRadius,
            },
            BorderWidth = style.BorderWidth ?? BorderWidth,
            BoxShadow = style.Shadow switch
            {
                false => null,
                true => BoxShadow ?? Raised,
                _ => BoxShadow,
            },
            TextShadow = fillAlpha >= SolidFill ? null
                : style.Background is not null && style.Shadow != false ? TextShadow ?? OffTheArtwork
                : TextShadow,
        };
    }

    /// <summary>A badge's colours in this style, with the badge's own colour ("#f5c518") or without one.</summary>
    public BadgeColors Colors(string? accent)
    {
        var color = BadgeColor.FromHex(accent);
        var own = OwnColors(color);
        if (Style is null or { Background: null, TextColor: null, BorderColor: null })
        {
            return own;
        }
        var fill = BadgeColor.FromHexWithAlpha(Style.Background);
        BadgeColor? solid = fill?.A / 255.0 >= SolidFill ? fill : null;
        bool accentIsText = AccentStrategy == AccentStrategy.Text && color is { } written
            && (solid is not { } under || BadgeColor.Contrast(written, under) >= AccentTextContrast);
        bool accentTints = color is not null && (AccentStrategy == AccentStrategy.Fill || (AccentStrategy == AccentStrategy.Text && !accentIsText));
        // On a see-through fill the text of a style that fills with the colour is on the artwork again, so white.
        var text = BadgeColor.FromHex(Style.TextColor)
            ?? solid?.ReadableText()
            ?? (AccentStrategy == AccentStrategy.Fill && fill is not null ? BadgeColor.White : null);
        return own with
        {
            Fill = fill is { } chosen ? accentTints ? BadgeColor.Mix(color!.Value, OwnFillTint, chosen) : chosen : own.Fill,
            Text = text is { } shown && !accentIsText ? shown : own.Text,
            Border = BadgeColor.FromHexWithAlpha(Style.BorderColor) is { } border && !(color is not null && AccentStrategy == AccentStrategy.Border)
                ? border
                : own.Border,
        };
    }

    private BadgeColors OwnColors(BadgeColor? accent)
    {
        switch (Id)
        {
            case OverlayPresetId.Minimal:
                return new(BadgeColor.Transparent, accent ?? BadgeColor.Rgba(255, 255, 255, 0.85), ThemeBorder);
            case OverlayPresetId.Classic:
                var black = BadgeColor.Rgba(0, 0, 0, 0.6);
                return new(accent is { } classic ? BadgeColor.Mix(classic, 0.28, black) : black, BadgeColor.White, WhiteBorder);
            case OverlayPresetId.Vibrant:
                return accent is { } vibrant
                    ? new(vibrant, vibrant.ReadableText(), ThemeBorder)
                    : new(BadgeColor.Rgba(220, 220, 220, 0.95), BadgeColor.Black, ThemeBorder);
            case OverlayPresetId.Pill:
                var night = BadgeColor.Rgba(20, 20, 30, 0.7);
                return new(accent is { } pill ? BadgeColor.Mix(pill, 0.2, night) : night, BadgeColor.White, WhiteBorder);
            case OverlayPresetId.Plate:
                return new(BadgeColor.Rgba(0, 0, 0, 0.72), BadgeColor.White,
                    accent is { } plate ? BadgeColor.Mix(plate, 0.45, BadgeColor.Transparent) : BadgeColor.Rgba(255, 255, 255, 0.1));
            case OverlayPresetId.Band:
                return new(BadgeColor.Transparent, accent ?? BadgeColor.White, ThemeBorder);
            default:
                return new(BadgeColor.Rgba(0, 0, 0, 0.8), accent ?? BadgeColor.White, ThemeBorder, accent);
        }
    }
}
