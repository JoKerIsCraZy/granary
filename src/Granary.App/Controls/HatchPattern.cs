using Granary.Core.Artwork;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Granary.App.Controls;

/// <summary>
/// Slanting lines over the whole of what it lies on, as the web's <c>repeating-linear-gradient(135deg, …)</c>. Drawn as lines:
/// a brush with <c>SpreadMethod="Repeat"</c> has WinUI draw everything over it at half its strength.
/// </summary>
public sealed partial class HatchPattern : Grid
{
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(HatchPattern),
        new PropertyMetadata(null, (sender, e) => ((HatchPattern)sender)._lines.Stroke = (Brush?)e.NewValue));

    private readonly Path _lines = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly RectangleGeometry _slot = new();
    private Size _drawn;

    public HatchPattern()
    {
        IsHitTestVisible = false;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Children.Add(_lines);
        Clip = _slot;
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>Where a line starts within each period, in pixels across the lines.</summary>
    public double From { get; set; }

    /// <summary>Where it ends.</summary>
    public double To { get; set; } = 1;

    public double Period { get; set; } = 10;

    // From the measure, as every card's parts (AGENTS.md, "Items of an ItemsRepeater"). It asks for no room of its own. A
    // picture whose height is not known yet is no higher than wide, and the room it then gets cuts what stands over.
    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            var size = new Size(availableSize.Width, double.IsFinite(availableSize.Height) ? availableSize.Height : availableSize.Width);
            if (size != _drawn)
            {
                _drawn = size;
                Draw(size);
            }
        }
        base.MeasureOverride(availableSize);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _slot.Rect = new Rect(0, 0, finalSize.Width, finalSize.Height);
        return base.ArrangeOverride(finalSize);
    }

    private void Draw(Size size)
    {
        var shape = new GeometryGroup();
        foreach (var line in HatchLines.Of(size.Width, size.Height, From, To, Period))
        {
            shape.Children.Add(new LineGeometry { StartPoint = new Point(line.X1, line.Y1), EndPoint = new Point(line.X2, line.Y2) });
        }
        _lines.StrokeThickness = To - From;
        _lines.Data = shape;
    }
}
