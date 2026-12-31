using Granary.Core.Overlays;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;

namespace Granary.App.Controls;

/// <summary>The side of the artwork a badge is a tab on: square and without a border there.</summary>
internal enum BadgeRail
{
    None,
    Left,
    Right,
}

/// <summary>How a badge is drawn apart from what it says.</summary>
/// <param name="TextScale">Windows' text size, within the web's limit.</param>
/// <param name="WordmarkScale">How far an icon that is a word shrinks to its room.</param>
internal readonly record struct BadgeForm(OverlayPreset Preset, double TextScale, BadgeRail Rail, BadgeFit Fit, double WordmarkScale = 1);

/// <summary>
/// Draws a card badge in the profile's style, at the web's 185 px reference poster (its <c>OverlayBadge.tsx</c>): the fill,
/// text, border and shadow the style gives the badge's colour, its icon, image or source chip, and its word. Icons that are
/// the word itself ("ATMOS", "HDR10") draw as a heavy word, as Silo writes them.
/// </summary>
internal static class CardBadgeViews
{
    /// <summary>The web's limit for the text size's part in a badge, so large text does not cover a small poster.</summary>
    public const double MostTextScale = 1.35;

    // The source chip's padding and corners, in its font's size.
    private const double ChipPaddingX = 0.35;
    private const double ChipPaddingY = 0.15;
    private const double ChipRadius = 0.2;
    // Plus Jakarta Sans in a line as high as its font: the space over its capitals, and under its baseline.
    private const double OverCapitals = 0.127;
    // Lucide's box and the weight the web draws its check with.
    private const double LucideBox = 24;
    private const double LucideStroke = 2;
    // Decoded a little larger than shown: a poster wider than the web's scales its badges up.
    private const double DecodeScale = 1.5;
    // Widths kept before they are measured anew; a library says the same few words on every card.
    private const int MostWidths = 2000;

    // The web's icon ids as Segoe Fluent glyphs; the marks below draw the others.
    private static readonly Dictionary<string, string> Glyphs = new(StringComparer.Ordinal)
    {
        ["monitor"] = "\uE7F4",
        ["tv"] = "\uE7F4",
        ["volume"] = "\uE767",
        ["film"] = "\uE8B2",
        ["layout"] = "\uE8A9",
        ["languages"] = "\uF2B7",
        ["subtitles"] = "\uE7F0",
        ["shield"] = "\uEA18",
        ["users"] = "\uE716",
        ["clock"] = "\uE823",
        ["globe"] = "\uE774",
        ["building"] = "\uE80F",
        ["calendar"] = "\uE787",
        ["download"] = "\uE896",
        ["hourglass"] = "\uE916",
        ["alert"] = "\uE7BA",
        ["star"] = "\uE734",
        ["award"] = "\uE734",
        ["ribbon"] = "\uE734",
    };

    // The words the web draws as marks, each in a box of its own shape: its width over its height, the text's size in the
    // height, and the space between the letters (XAML's thousandths of an em).
    private static readonly Dictionary<string, (double Aspect, double Font, int Spacing)> Wordmarks = new(StringComparer.Ordinal)
    {
        ["hdr"] = (26.0 / 12, 10.0 / 12, 0),
        ["hdr10"] = (40.0 / 12, 10.0 / 12, 0),
        ["atmos"] = (40.0 / 12, 9.0 / 12, 56),
        ["av1"] = (24.0 / 12, 10.0 / 12, 0),
    };

    // The web's marks are in the system's font, not the app's.
    private static readonly FontFamily SystemFont = new("Segoe UI");

    // A badge's brushes, shared by every badge of the same colour: a scrolled grid made three for each badge it showed. UI
    // thread only, as the two below.
    private static readonly Dictionary<BadgeColor, SolidColorBrush> Brushes = [];
    private static readonly Dictionary<(string Text, double Font, int Weight, int Spacing), double> Widths = [];
    private static TextBlock? _ruler;

    /// <summary>
    /// <paramref name="shown"/> showing <paramref name="badge"/> when it is drawn the same way and only its word differs (a
    /// recycled card's "IMDB 7.4" becoming "IMDB 6.8"), else a new view. What a view draws is kept beside it, so a reuse
    /// asks the view nothing.
    /// </summary>
    /// <param name="imageLost">Told the reference of an image that could not be shown.</param>
    public static BadgeView Reuse(BadgeView? shown, CardBadge badge, BadgeForm form, Action<string> imageLost)
    {
        // A badge fitted to its room is sized for its word, and an image in the badge's place is named by it.
        var look = new BadgeLook(form, badge.IconId, badge.Accent, badge.Image?.Ref, badge.ValueImage?.Ref, badge.Chip, badge.Text.Length > 0,
            badge.IsScoreOnly, badge.ValueImage is null && form.Fit is { Kind: BadgeFitKind.Single, ScaleX: 1, TextRoom: null } ? null : badge.Text);
        if (shown is null || shown.Look != look)
        {
            return new Maker(badge, form, imageLost).Make(look);
        }
        if (shown.Text != badge.Text)
        {
            foreach (var label in shown.Labels)
            {
                label.Text = badge.Text;
            }
            shown.Text = badge.Text;
        }
        return shown;
    }

    /// <summary>
    /// A top left badge as it fits beside the watch status in <paramref name="room"/>: itself, perhaps tighter, the parts of a
    /// combined one each on its own line, or nothing (<see cref="TopBadgeFit"/>).
    /// </summary>
    public static IEnumerable<(CardBadge Badge, BadgeForm Form)> Fitted(CardBadge badge, OverlayPreset preset, double textScale, double room,
        bool isPart = false)
    {
        var parts = PartsOf(badge, preset, textScale) with
        {
            CanSplit = !isPart && badge.Lines.Count > 1,
            CanStackRating = !isPart && badge.Score is not null && (badge.Mark is not null || badge.Image is not null),
        };
        var fit = badge.ValueImage is not null ? new BadgeFit(BadgeFitKind.Single) : TopBadgeFit.Fit(parts, room);
        var form = new BadgeForm(preset, textScale, BadgeRail.None, fit);
        switch (fit.Kind)
        {
            case BadgeFitKind.Single when fit.ShrinksWordmark && parts.Text == 0:
                yield return (badge, form with { WordmarkScale = Math.Min(1, (room - parts.Border - parts.CompactPadding) / parts.Media) });
                break;
            case BadgeFitKind.Single:
                yield return (badge, form);
                break;
            case BadgeFitKind.Split:
                for (int i = 0; i < badge.Lines.Count; i++)
                {
                    foreach (var part in Fitted(badge.Line(i), preset, textScale, room, isPart: true))
                    {
                        yield return part;
                    }
                }
                break;
            case BadgeFitKind.StackRating:
                double font = preset.FontSize * textScale;
                double source = badge.Image is not null || badge.Chip is not null ? parts.Media : WordWidth(badge.Mark!, preset, font);
                double widest = Math.Max(source, WordWidth(badge.Score!, preset, font));
                if (TopBadgeFit.RatingScale(room, parts.Border + parts.CompactPadding, widest) is { } scale)
                {
                    yield return (badge, form with { Fit = fit with { ScaleX = scale } });
                }
                break;
        }
    }

    /// <summary>The style picker's "4K" in a style; Vibrant's in IMDb gold, as on the web.</summary>
    public static FrameworkElement Sample(OverlayPresetId id)
    {
        var badge = new CardBadge("sample", "4K", OverlayPosition.TopLeft, null, id == OverlayPresetId.Vibrant ? "#f5c518" : null);
        return Reuse(null, badge, new BadgeForm(OverlayPreset.Of(id), 1, BadgeRail.None, new BadgeFit(BadgeFitKind.Single)), _ => { }).View;
    }

    public static SolidColorBrush Brush(BadgeColor color)
    {
        if (!Brushes.TryGetValue(color, out var brush))
        {
            brush = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
            Brushes[color] = brush;
        }
        return brush;
    }

    private static BadgeParts PartsOf(CardBadge badge, OverlayPreset preset, double textScale)
    {
        double font = preset.FontSize * textScale;
        bool isWordmark = badge.IconId is { } icon && Wordmarks.ContainsKey(icon);
        double media = badge.Image is { } image ? preset.IconSize * image.AspectRatio
            : badge.Chip is { } chip ? ChipWidth(chip, preset, font)
            : IconWidth(badge.IconId, preset.IconSize);
        double text = badge.Text.Length > 0 ? WordWidth(badge.Text, preset, font) : 0;
        bool hasBoth = media > 0 && text > 0;
        var sides = SideBorders(badge, preset, BadgeRail.None);
        return new BadgeParts(sides.Left + sides.Right, preset.PaddingX * 2, Math.Min(TopBadgeFit.CompactPaddingX, preset.PaddingX) * 2, media, text,
            hasBoth ? preset.IconGap : 0, hasBoth ? Math.Min(TopBadgeFit.CompactIconGap, preset.IconGap) : 0, HasWordmark: isWordmark,
            HasChip: badge.Chip is not null);
    }

    private static double IconWidth(string? icon, double size) =>
        icon is null ? 0
        : Wordmarks.TryGetValue(icon, out var mark) ? size * mark.Aspect
        : Glyphs.ContainsKey(icon) || icon is "dolby-vision" or "check" ? size
        : 0;

    private static double ChipWidth(string chip, OverlayPreset preset, double font) => WordWidth(chip, preset, font) + font * ChipPaddingX * 2;

    // The border's widths at the badge's two sides: a coloured one of Square's is marked on its left, and a tab has none at the
    // artwork's edge.
    private static (double Left, double Right) SideBorders(CardBadge badge, OverlayPreset preset, BadgeRail rail) =>
        (rail == BadgeRail.Left ? 0 : badge.Accent is not null && preset.LeftBorderWidth > 0 ? preset.LeftBorderWidth : preset.BorderWidth,
            rail == BadgeRail.Right ? 0 : preset.BorderWidth);

    // Its width in one line, measured beside the tree: a badge is fitted before it is made.
    private static double WordWidth(string text, OverlayPreset preset, double font)
    {
        var key = (text, font, preset.FontWeight, preset.CharacterSpacing);
        if (Widths.TryGetValue(key, out double width))
        {
            return width;
        }
        _ruler ??= new TextBlock { IsTextScaleFactorEnabled = false, UseLayoutRounding = false, TextWrapping = TextWrapping.NoWrap };
        Write(_ruler, text, preset, font);
        _ruler.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (Widths.Count >= MostWidths)
        {
            Widths.Clear();
        }
        return Widths[key] = _ruler.DesiredSize.Width;
    }

    private static void Write(TextBlock word, string text, OverlayPreset preset, double font)
    {
        word.Text = text;
        word.FontSize = font;
        word.CharacterSpacing = preset.CharacterSpacing;
        (string family, FontWeight weight) = preset.FontWeight switch
        {
            >= 800 => ("SiloFontExtraBold", FontWeights.ExtraBold),
            >= 700 => ("SiloFontBold", FontWeights.Bold),
            >= 600 => ("SiloFontSemiBold", FontWeights.SemiBold),
            _ => ("SiloFontRegular", FontWeights.Normal),
        };
        word.FontFamily = (FontFamily)Application.Current.Resources[family];
        word.FontWeight = weight;
    }

    // Makes one badge's view.
    private sealed class Maker(CardBadge badge, BadgeForm form, Action<string> imageLost)
    {
        private readonly OverlayPreset _preset = form.Preset;
        private readonly BadgeColors _colors = form.Preset.Colors(badge.Accent);
        private readonly List<TextBlock> _labels = [];
        // A stacked rating's lines shrink together; any other badge's letters are only drawn narrower.
        private readonly double _contentScale = form.Fit.Kind == BadgeFitKind.StackRating ? form.Fit.ScaleX : 1;
        private readonly double _condensed = form.Fit.Kind == BadgeFitKind.StackRating ? 1 : form.Fit.ScaleX;

        private double Font => _preset.FontSize * form.TextScale * _contentScale;

        private double IconSize => _preset.IconSize * _contentScale;

        public BadgeView Make(BadgeLook look) =>
            new(badge.ValueImage is { } whole ? Picture(whole, _preset.ValueImageHeight, badge.Text) : Framed(), look, _labels, badge.Text);

        private FrameworkElement Framed()
        {
            bool isStacked = form.Fit.Kind == BadgeFitKind.StackRating;
            double gap = form.Fit.IsCompact || isStacked ? Math.Min(TopBadgeFit.CompactIconGap, _preset.IconGap) : _preset.IconGap;
            var (content, height) = isStacked ? Stacked(gap) : InOneLine(gap);
            double paddingX = form.Fit.IsCompact || isStacked ? Math.Min(TopBadgeFit.CompactPaddingX, _preset.PaddingX) : _preset.PaddingX;
            var (left, right) = SideBorders(badge, _preset, form.Rail);
            // As the web, whose fill lies under the border too: a see-through white edge lightens it.
            height += (_preset.PaddingY + _preset.BorderWidth) * 2;
            double radius = Math.Min(_preset.CornerRadius ?? height, height / 2);
            var frame = new Border
            {
                Child = content,
                Background = Brush(_colors.Fill),
                BackgroundSizing = BackgroundSizing.OuterBorderEdge,
                BorderBrush = EdgeBrush(left),
                BorderThickness = new Thickness(left, _preset.BorderWidth, right, _preset.BorderWidth),
                Padding = new Thickness(paddingX, _preset.PaddingY, paddingX, _preset.PaddingY),
                CornerRadius = Corners(radius),
                UseLayoutRounding = false,
            };
            return _preset.BoxShadow is { } shadow ? Raised(frame, shadow, radius) : frame;
        }

        private CornerRadius Corners(double radius) =>
            new(form.Rail == BadgeRail.Left ? 0 : radius, form.Rail == BadgeRail.Right ? 0 : radius, form.Rail == BadgeRail.Right ? 0 : radius,
                form.Rail == BadgeRail.Left ? 0 : radius);

        // One colour all round; with both a mark on the left and a border of the profile's own, the mark's up to its width.
        private Brush EdgeBrush(double left)
        {
            if (_colors.LeftBorder is not { } mark || form.Rail == BadgeRail.Left)
            {
                return Brush(_colors.Border);
            }
            if (_preset.BorderWidth == 0)
            {
                return Brush(mark);
            }
            var color = Brush(mark).Color;
            var rest = Brush(_colors.Border).Color;
            var brush = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(left * 2, 0) };
            brush.GradientStops.Add(new GradientStop { Color = color, Offset = 0.5 });
            brush.GradientStops.Add(new GradientStop { Color = rest, Offset = 0.5 });
            return brush;
        }

        // The shadow as three rings round the badge, each as dark as the web's blur is in its middle: cards show badges by the
        // hundred, and a blur of its own for each would have to be drawn again on every frame a grid scrolls.
        private static Grid Raised(Border frame, BadgeShadow shadow, double radius)
        {
            const int Rings = 3;
            double width = (shadow.Blur + shadow.Down) / Rings;
            var raised = new Grid { UseLayoutRounding = false };
            for (int i = 0; i < Rings; i++)
            {
                double outer = -shadow.Down + width * (i + 1);
                raised.Children.Add(new Border
                {
                    Margin = new Thickness(-outer, shadow.Down - outer, -outer, -shadow.Down - outer),
                    BorderThickness = new Thickness(width),
                    BorderBrush = Brush(shadow.Color with { A = (byte)(shadow.Color.A * Falloff((outer - width / 2) / (shadow.Blur / 2))) }),
                    CornerRadius = new CornerRadius(Math.Max(0, radius + outer)),
                    UseLayoutRounding = false,
                });
            }
            raised.Children.Add(frame);
            return raised;
        }

        // How much of a blurred edge's darkness is left this many deviations outside it: a half on the edge itself.
        private static double Falloff(double deviations) => 1 / (1 + Math.Exp(1.7 * deviations));

        // The icon, image or chip, then the word, which takes the width left and ends in an ellipsis when that is short.
        private (FrameworkElement Content, double Height) InOneLine(double gap)
        {
            var line = new Grid { ColumnSpacing = gap, VerticalAlignment = VerticalAlignment.Center, UseLayoutRounding = false };
            double height = 0;
            if (Media(out double mediaHeight) is { } media)
            {
                Add(GridLength.Auto, media);
                height = mediaHeight;
            }
            if (badge.Text.Length > 0)
            {
                Add(badge.IsScoreOnly || _condensed < 1 ? GridLength.Auto : new GridLength(1, GridUnitType.Star), [.. Label()]);
                height = Math.Max(height, Font);
            }
            return (line, height);

            void Add(GridLength width, params UIElement[] parts)
            {
                int column = line.ColumnDefinitions.Count;
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
                foreach (var part in parts)
                {
                    Grid.SetColumn((FrameworkElement)part, column);
                    line.Children.Add(part);
                }
            }
        }

        // A rating's source over its score.
        private (FrameworkElement Content, double Height) Stacked(double gap)
        {
            var lines = new StackPanel { Spacing = gap, UseLayoutRounding = false };
            double height = Font;
            FrameworkElement? source = Media(out double sourceHeight);
            if (source is null && badge.Mark is { } mark)
            {
                source = InOneCell(Words(mark));
                sourceHeight = Font;
            }
            if (source is not null)
            {
                source.HorizontalAlignment = HorizontalAlignment.Center;
                lines.Children.Add(source);
                height += gap + sourceHeight;
            }
            var score = InOneCell(Words(badge.Score!));
            score.HorizontalAlignment = HorizontalAlignment.Center;
            lines.Children.Add(score);
            return (lines, height);
        }

        private static Grid InOneCell(IEnumerable<TextBlock> words)
        {
            var cell = new Grid { UseLayoutRounding = false };
            foreach (var word in words)
            {
                cell.Children.Add(word);
            }
            return cell;
        }

        private FrameworkElement? Media(out double height)
        {
            height = IconSize;
            if (badge.Image is { } image)
            {
                return Picture(image, IconSize, "");
            }
            if (badge.Chip is { } chip)
            {
                height = Font * (1 + ChipPaddingY * 2);
                return Chip(chip);
            }
            var icon = badge.IconId is { } id ? Icon(id) : null;
            height = icon is null ? 0 : height;
            return icon;
        }

        private Border Chip(string source)
        {
            var fill = BadgeColor.FromHex(badge.Accent) ?? BadgeColor.White;
            double width = ChipWidth(source, _preset, Font);
            var chip = new Border
            {
                Child = Word(source, Brush(fill.ReadableText())),
                Background = Brush(fill),
                Padding = new Thickness(Font * ChipPaddingX, Font * ChipPaddingY, Font * ChipPaddingX, Font * ChipPaddingY),
                CornerRadius = new CornerRadius(Font * ChipRadius),
                VerticalAlignment = VerticalAlignment.Center,
                UseLayoutRounding = false,
            };
            Condense(chip, width);
            return chip;
        }

        private FrameworkElement? Icon(string icon)
        {
            var ink = Brush(_colors.Text);
            double size = IconSize;
            if (Glyphs.TryGetValue(icon, out string? glyph))
            {
                return new FontIcon
                {
                    Glyph = glyph,
                    FontSize = size,
                    Foreground = ink,
                    IsTextScaleFactorEnabled = false,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            }
            if (Wordmarks.TryGetValue(icon, out var mark) && CardBadges.WordmarkOf(icon) is { } word)
            {
                size *= form.WordmarkScale;
                var cell = InOneCell(Shaded(ink, brush => new TextBlock
                {
                    Text = word,
                    FontFamily = SystemFont,
                    FontWeight = FontWeights.Black,
                    FontSize = size * mark.Font,
                    CharacterSpacing = mark.Spacing,
                    Foreground = brush,
                    IsTextScaleFactorEnabled = false,
                    TextLineBounds = TextLineBounds.Tight,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    // The web's baseline is a quarter over the box's foot.
                    Margin = new Thickness(0, 0, 0, size / 12),
                    UseLayoutRounding = false,
                }));
                cell.Width = size * mark.Aspect;
                cell.Height = size;
                cell.VerticalAlignment = VerticalAlignment.Center;
                return cell;
            }
            return icon switch
            {
                "dolby-vision" => DolbyVision(size, ink),
                "check" => new Polyline
                {
                    Points = [At(20, 6), At(9, 17), At(4, 12)],
                    Width = size,
                    Height = size,
                    Stroke = ink,
                    StrokeThickness = LucideStroke * size / LucideBox,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    VerticalAlignment = VerticalAlignment.Center,
                },
                _ => null,
            };

            Point At(double x, double y) => new(x * size / LucideBox, y * size / LucideBox);
        }

        // The web's mark, in a box of 16: a ring 12 across and 1.5 wide, its right half filled.
        private static Grid DolbyVision(double size, Brush ink)
        {
            double unit = size / 16;
            double half = 4.5 * unit;
            var mark = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, UseLayoutRounding = false };
            mark.Children.Add(new Ellipse { Width = 12 * unit, Height = 12 * unit, Stroke = ink, StrokeThickness = 1.5 * unit });
            mark.Children.Add(new Border
            {
                Width = half,
                Height = half * 2,
                Margin = new Thickness(half, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = ink,
                CornerRadius = new CornerRadius(0, half, half, 0),
                UseLayoutRounding = false,
            });
            return mark;
        }

        // As wide as its shape makes it, known before it is read; in less room it is smaller, whole.
        private Image Picture(OverlayImage image, double height, string name)
        {
            var picture = new Image
            {
                Source = Artwork.LoadAtHeight(image.Url, (int)Math.Ceiling(height * DecodeScale)),
                Height = height,
                Width = height * image.AspectRatio,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                UseLayoutRounding = false,
            };
            if (name.Length > 0)
            {
                AutomationProperties.SetName(picture, name);
            }
            else
            {
                AutomationProperties.SetAccessibilityView(picture, AccessibilityView.Raw);
            }
            picture.ImageFailed += (_, _) => imageLost(image.Ref);
            return picture;
        }

        private IEnumerable<TextBlock> Label()
        {
            double natural = _condensed < 1 ? WordWidth(badge.Text, _preset, Font) : 0;
            foreach (var word in Words(badge.Text))
            {
                if (form.Fit.TextRoom is { } room)
                {
                    word.TextTrimming = TextTrimming.CharacterEllipsis;
                    Condense(word, room / _condensed);
                }
                else if (_condensed < 1)
                {
                    Condense(word, natural);
                }
                else if (!badge.IsScoreOnly)
                {
                    word.TextTrimming = TextTrimming.CharacterEllipsis;
                }
                _labels.Add(word);
                yield return word;
            }
        }

        private IEnumerable<TextBlock> Words(string text) => Shaded(Brush(_colors.Text), brush => Word(text, brush));

        // The text, over its shadow where the style has one: the word twice in the shadow's colour, a little to each side, which
        // at a badge's size looks as the web's blur does.
        private IEnumerable<TextBlock> Shaded(Brush ink, Func<Brush, TextBlock> word)
        {
            if (_preset.TextShadow is { } shadow)
            {
                var shade = Brush(shadow.Color with { A = (byte)(shadow.Color.A / 2) });
                foreach (double side in new[] { -0.3, 0.3 })
                {
                    var copy = word(shade);
                    copy.RenderTransform = new CompositeTransform { TranslateX = side * shadow.Blur, TranslateY = shadow.Down };
                    AutomationProperties.SetAccessibilityView(copy, AccessibilityView.Raw);
                    yield return copy;
                }
            }
            yield return word(ink);
        }

        private TextBlock Word(string text, Brush ink)
        {
            var word = new TextBlock
            {
                Foreground = ink,
                MaxLines = 1,
                TextWrapping = TextWrapping.NoWrap,
                IsTextScaleFactorEnabled = false,
                // A line as high as its font, as the web's leading-none.
                TextLineBounds = TextLineBounds.Tight,
                Margin = new Thickness(0, Font * OverCapitals, 0, Font * OverCapitals),
                VerticalAlignment = VerticalAlignment.Center,
                UseLayoutRounding = false,
            };
            Write(word, text, _preset, Font);
            return word;
        }

        // Draws a part this wide narrower: it keeps its own width in the layout, and the space it no longer fills is taken back
        // by its margin, so nothing of it is cut.
        private void Condense(FrameworkElement part, double width)
        {
            if (_condensed >= 1)
            {
                return;
            }
            part.Width = width;
            part.HorizontalAlignment = HorizontalAlignment.Left;
            part.Margin = part.Margin with { Right = -width * (1 - _condensed) };
            if (part.RenderTransform is not CompositeTransform transform)
            {
                part.RenderTransform = transform = new CompositeTransform();
            }
            transform.ScaleX = _condensed;
        }
    }
}

/// <summary>What a badge's view draws apart from its word; of a badge fitted to its room, its word too.</summary>
internal sealed record BadgeLook(BadgeForm Form, string? IconId, string? Accent, string? Image, string? ValueImage, string? Chip, bool HasText,
    bool IsScoreOnly, string? FittedText);

/// <summary>A badge's view as <see cref="CardBadgeViews"/> made it, with what it draws, for a recycled card to reuse.</summary>
internal sealed class BadgeView(FrameworkElement view, BadgeLook look, IReadOnlyList<TextBlock> labels, string text)
{
    public FrameworkElement View { get; } = view;

    public BadgeLook Look { get; } = look;

    /// <summary>The badge's word, where it has one, after its shadow's copies.</summary>
    public IReadOnlyList<TextBlock> Labels { get; } = labels;

    public string Text { get; set; } = text;
}
