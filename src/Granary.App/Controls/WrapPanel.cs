using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// A row of children of its own that starts a new line when one is full, each child centred in its line, as CSS flex-wrap
/// with <c>align-items: center</c>. <see cref="WrapLayout"/> does the same for an <see cref="ItemsRepeater"/>'s items; this
/// is for a text with something after it, such as a title's facts with its quality badges.
/// </summary>
internal sealed partial class WrapPanel : Panel
{
    public double HorizontalSpacing { get; set; } = 8;

    public double VerticalSpacing { get; set; } = 8;

    /// <summary>Each line stands in the middle of the panel, as CSS <c>justify-content: center</c>; otherwise at its start.</summary>
    public bool CentresLines
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                InvalidateArrange();
            }
        }
    }

    /// <summary>The last child stands at the end of its line, as with CSS <c>margin-inline-start: auto</c>.</summary>
    public bool PushesLastToEnd
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                InvalidateArrange();
            }
        }
    }

    // The widest line as last measured.
    private double _measuredWidth;

    // Each child may take the whole width, so a long text wraps by itself before anything is cut.
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        }
        var size = Place(availableSize.Width, arrange: false);
        _measuredWidth = size.Width;
        return size;
    }

    // The lines break as they were measured: the width given can be the measured one rounded down a fraction of a pixel,
    // and a child that then no longer fitted its line would land under the measured height.
    protected override Size ArrangeOverride(Size finalSize)
    {
        Place(Math.Max(finalSize.Width, _measuredWidth), arrange: true, finalSize.Width);
        return finalSize;
    }

    private Size Place(double width, bool arrange, double room = 0)
    {
        double x = 0, y = 0, lineHeight = 0, used = 0;
        int lineStart = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }
            var size = child.DesiredSize;
            if (x > 0 && x + size.Width > width)
            {
                ArrangeLine(lineStart, i, y, lineHeight, arrange, Start(x), room);
                lineStart = i;
                x = 0;
                y += lineHeight + VerticalSpacing;
                lineHeight = 0;
            }
            used = Math.Max(used, x + size.Width);
            x += size.Width + HorizontalSpacing;
            lineHeight = Math.Max(lineHeight, size.Height);
        }
        ArrangeLine(lineStart, Children.Count, y, lineHeight, arrange, Start(x), room);
        return new Size(used, y + lineHeight);

        // Where a line begins that ends at x, the space after its last child included.
        double Start(double end) => CentresLines ? Math.Max(0, (room - (end - HorizontalSpacing)) / 2) : 0;
    }

    // The children from start up to end stand on one line: its height is known only once the last of them is.
    private void ArrangeLine(int start, int end, double y, double lineHeight, bool arrange, double x, double room)
    {
        if (!arrange)
        {
            return;
        }
        for (int i = start; i < end; i++)
        {
            var child = Children[i];
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }
            var size = child.DesiredSize;
            if (PushesLastToEnd && i == Children.Count - 1)
            {
                x = Math.Max(x, room - size.Width);
            }
            child.Arrange(new Rect(x, y + ((lineHeight - size.Height) / 2), size.Width, size.Height));
            x += size.Width + HorizontalSpacing;
        }
    }
}
