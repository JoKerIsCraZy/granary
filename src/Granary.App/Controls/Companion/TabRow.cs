using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Controls.Companion;

/// <summary>Tabs side by side, each as wide as its word, with the room that is left shared evenly (the web's <c>flex-[1_0_auto]</c>).</summary>
public sealed partial class TabRow : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0;
        double height = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            width += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int shown = 0;
        double width = 0;
        foreach (var child in Children)
        {
            shown += child.Visibility == Visibility.Visible ? 1 : 0;
            width += child.DesiredSize.Width;
        }
        double share = shown == 0 ? 0 : Math.Max(0, finalSize.Width - width) / shown;
        double left = 0;
        foreach (var child in Children)
        {
            double own = child.Visibility == Visibility.Visible ? child.DesiredSize.Width + share : 0;
            child.Arrange(new Rect(left, 0, own, finalSize.Height));
            left += own;
        }
        return finalSize;
    }
}
