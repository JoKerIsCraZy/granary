using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Views.Admin;

/// <summary>
/// A heading and its actions, or a label and its value. Long translations and larger text can push the
/// second part onto its own line. Measure the actions first so a long hint cannot take their space.
/// </summary>
internal sealed partial class InsightPair : Panel
{
    private readonly double _minimum;
    private readonly bool _center;

    public InsightPair(UIElement first, UIElement last, double minimum = 160, bool center = false)
    {
        Children.Add(first);
        Children.Add(last);
        _minimum = minimum;
        _center = center;
    }

    private double Space(double width) => Children[1].DesiredSize.Width > 0 ? width - Children[1].DesiredSize.Width - 8 : width;

    protected override Size MeasureOverride(Size availableSize)
    {
        var right = Children[1];
        right.Measure(availableSize);
        double width = availableSize.Width;
        bool wrap = Space(width) < _minimum && right.DesiredSize.Width > 0;
        var left = Children[0];
        left.Measure(new Size(wrap ? width : Math.Max(0, Space(width)), availableSize.Height));
        double height = wrap ? left.DesiredSize.Height + 4 + right.DesiredSize.Height
            : Math.Max(left.DesiredSize.Height, right.DesiredSize.Height);
        return new Size(double.IsFinite(width) ? width : left.DesiredSize.Width + 8 + right.DesiredSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double width = finalSize.Width;
        var left = Children[0].DesiredSize;
        var right = Children[1].DesiredSize;
        bool wrap = Space(width) < _minimum && right.Width > 0;
        double Offset(double height) => !wrap && _center ? Math.Max(0, (finalSize.Height - height) / 2) : 0;
        Children[0].Arrange(new Rect(0, Offset(left.Height), wrap ? width : Math.Max(0, Space(width)), left.Height));
        Children[1].Arrange(new Rect(Math.Max(0, width - right.Width), wrap ? left.Height + 4 : Offset(right.Height),
            Math.Min(right.Width, width), right.Height));
        return finalSize;
    }
}
