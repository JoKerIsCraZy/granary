using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// A text with one of <see cref="HudIcons"/> before it, as the web's <c>flex items-center gap-1.5</c> with an icon: both stand
/// in the middle of the line, and the text gets the room the icon leaves, so a long one is trimmed or wraps there. A
/// horizontal StackPanel would let it run on behind the edge.
/// </summary>
public sealed partial class IconLine : Panel
{
    // Without a shape from the start it takes no room: setting the property to its default says nothing.
    private readonly HudIcon _icon = new() { Size = DefaultSize, Visibility = Visibility.Collapsed };

    private const double DefaultSize = 14;

    public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register(nameof(Shape), typeof(string),
        typeof(IconLine), new PropertyMetadata("", (sender, e) => ((IconLine)sender).Draw((string)e.NewValue)));

    public static readonly DependencyProperty IconBrushProperty = DependencyProperty.Register(nameof(IconBrush), typeof(Brush),
        typeof(IconLine), new PropertyMetadata(null, (sender, e) => ((IconLine)sender).Paint((Brush?)e.NewValue)));

    public IconLine() => Children.Add(_icon);

    /// <summary>The icon's name in <see cref="HudIcons"/>; an empty one leaves the text alone in the line.</summary>
    public string Shape
    {
        get => (string)GetValue(ShapeProperty);
        set => SetValue(ShapeProperty, value);
    }

    /// <summary>The icon's colour; without one it takes the colour of the text around it, as a button's.</summary>
    public Brush? IconBrush
    {
        get => (Brush?)GetValue(IconBrushProperty);
        set => SetValue(IconBrushProperty, value);
    }

    /// <summary>The icon's width and height.</summary>
    public double Size
    {
        get => _icon.Size;
        set => _icon.Size = value;
    }

    /// <summary>How strongly the icon shows beside the text, as the web's <c>opacity-75</c>.</summary>
    public double IconOpacity
    {
        get => _icon.Opacity;
        set => _icon.Opacity = value;
    }

    /// <summary>The room between the icon and the text.</summary>
    public double Spacing { get; set; } = 6;

    /// <summary>The icon stands after the text, as the arrow of a link.</summary>
    public bool IsTrailing { get; set; }

    /// <summary>The icon keeps to the first line of a text that wraps, this far below its top; otherwise it is centred.</summary>
    public double IconTop { get; set; } = double.NaN;

    protected override Size MeasureOverride(Size availableSize)
    {
        _icon.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double taken = Taken();
        double room = Math.Max(0, availableSize.Width - taken);
        double width = 0, height = 0;
        foreach (var child in Texts())
        {
            child.Measure(new Size(room, availableSize.Height));
            width = Math.Max(width, child.DesiredSize.Width);
            height = Math.Max(height, child.DesiredSize.Height);
        }
        double top = double.IsNaN(IconTop) ? 0 : IconTop;
        return new Size(taken + width, Math.Max(height, top + _icon.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var icon = _icon.DesiredSize;
        double taken = Taken();
        double room = Math.Max(0, finalSize.Width - taken);
        double text = 0;
        foreach (var child in Texts())
        {
            // Beside a trailing icon the text keeps to its own width, so the icon follows it.
            double width = IsTrailing ? Math.Min(room, child.DesiredSize.Width) : room;
            double height = Math.Min(finalSize.Height, child.DesiredSize.Height);
            child.Arrange(new Rect(IsTrailing ? 0 : taken, (finalSize.Height - height) / 2, width, height));
            text = Math.Max(text, width);
        }
        double y = double.IsNaN(IconTop) ? (finalSize.Height - icon.Height) / 2 : IconTop;
        _icon.Arrange(new Rect(IsTrailing ? text + Spacing : 0, y, icon.Width, icon.Height));
        return finalSize;
    }

    /// <summary>What the icon and the room beside it take of the line.</summary>
    private double Taken() => _icon.Visibility == Visibility.Visible ? _icon.DesiredSize.Width + Spacing : 0;

    private void Draw(string shape)
    {
        _icon.Shape = shape;
        _icon.Visibility = shape.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        InvalidateMeasure();
    }

    private void Paint(Brush? brush)
    {
        if (brush is null)
        {
            _icon.ClearValue(IconElement.ForegroundProperty);
        }
        else
        {
            _icon.Foreground = brush;
        }
    }

    private IEnumerable<UIElement> Texts() => Children.Where(child => !ReferenceEquals(child, _icon));
}
