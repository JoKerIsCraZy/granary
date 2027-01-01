using Granary.Core.Overlays;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// One badge: its shape, a picture all badges of that shape share (<see cref="BadgePlate"/>), and on it the icon or image and
/// the word, side by side. A panel of its own, since a Border with a Grid and its columns in it took most of the time a page
/// of cards needs to show.
/// </summary>
/// <param name="left">The border's width on the left, in the web's pixels, and <paramref name="right"/> on the right.</param>
/// <param name="density">The screen's pixels in one of the web's.</param>
internal sealed partial class BadgePanel(OverlayPreset preset, BadgeColors colors, BadgeRail rail, double left, double right, double density) : Panel
{
    // What a size may be over a whole pixel and still take no other one.
    private const double Slack = 0.01;

    private static readonly Size Free = new(double.PositiveInfinity, double.PositiveInfinity);

    private FrameworkElement? _media;
    private IReadOnlyList<TextBlock> _words = [];
    private bool _wordsFill;
    private Image? _plate;
    private BadgePlate? _shape;
    // The badge's size in the screen's pixels, which its picture was last shown for.
    private (int Width, int Height) _pixels;

    /// <summary>Gets or sets the space between the border and what the badge says, on its left and right.</summary>
    public double PaddingX { get; set; }

    /// <summary>Gets or sets the space between the icon and the word.</summary>
    public double Gap { get; set; }

    /// <summary>Takes the badge's icon, image or stacked lines, and its word with the shadow's copies, which lie in one place.</summary>
    /// <param name="wordsFill">The word takes the width left and ends in an ellipsis when that is short.</param>
    public void Hold(FrameworkElement? media, IReadOnlyList<TextBlock> words, bool wordsFill)
    {
        (_media, _words, _wordsFill) = (media, words, wordsFill);
        if (media is not null)
        {
            Children.Add(media);
        }
        foreach (var word in words)
        {
            Children.Add(word);
        }
    }

    private double Sides => left + right + 2 * PaddingX;

    protected override Size MeasureOverride(Size availableSize)
    {
        double taken = Sides;
        double tallest = 0;
        if (_media is { } media)
        {
            media.Measure(Free);
            taken += media.DesiredSize.Width + (_words.Count > 0 ? Gap : 0);
            tallest = media.DesiredSize.Height;
        }
        var room = _wordsFill ? new Size(Math.Max(0, availableSize.Width - taken), double.PositiveInfinity) : Free;
        double widest = 0;
        foreach (var word in _words)
        {
            word.Measure(room);
            widest = Math.Max(widest, word.DesiredSize.Width);
            tallest = Math.Max(tallest, word.DesiredSize.Height);
        }
        // Whole pixels of the screen, which the picture's are: its edges stay sharp.
        double width = Math.Ceiling((taken + widest) * density - Slack);
        if (double.IsFinite(availableSize.Width))
        {
            width = Math.Min(width, Math.Floor(availableSize.Width * density + Slack));
        }
        double height = Math.Ceiling((tallest + 2 * (preset.PaddingY + preset.BorderWidth)) * density - Slack);
        ShowPlate((int)width, (int)height);
        return new Size(width / density, height / density);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_plate is { } plate && _shape is { } shape)
        {
            double spread = -shape.Spread / density;
            plate.Arrange(new Rect(spread, spread, plate.Width, plate.Height));
        }
        double x = left + PaddingX;
        if (_media is { } media)
        {
            Put(media, x);
            x += media.DesiredSize.Width + Gap;
        }
        foreach (var word in _words)
        {
            Put(word, x);
        }
        return finalSize;

        void Put(FrameworkElement part, double at) =>
            part.Arrange(new Rect(at, (finalSize.Height - part.DesiredSize.Height) / 2, part.DesiredSize.Width, part.DesiredSize.Height));
    }

    private void ShowPlate(int width, int height)
    {
        if (_pixels == (width, height))
        {
            _plate?.Measure(Free);
            return;
        }
        _pixels = (width, height);
        var shape = BadgePlate.Of(preset, colors, width, height, left, right, rail == BadgeRail.Left, rail == BadgeRail.Right, density);
        if (shape is not { } drawn)
        {
            // Bare text, or nothing to draw at no size at all.
            _plate?.Visibility = Visibility.Collapsed;
            return;
        }
        if (_plate is null)
        {
            _plate = new Image { Stretch = Stretch.Fill, RenderTransform = BadgePlates.PixelForPixel(density), UseLayoutRounding = false };
            AutomationProperties.SetAccessibilityView(_plate, AccessibilityView.Raw);
            Children.Insert(0, _plate);
        }
        if (_shape != drawn)
        {
            _shape = drawn;
            _plate.Source = BadgePlates.Picture(drawn);
            _plate.NineGrid = drawn.IsStretched ? new Thickness(drawn.LeftEnd, 0, drawn.RightEnd, 0) : default;
            _plate.Height = drawn.PixelHeight;
        }
        _plate.Visibility = Visibility.Visible;
        _plate.Width = width + 2 * drawn.Spread;
        _plate.Measure(Free);
    }
}
