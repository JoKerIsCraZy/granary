using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// Rows of one height that are a stretch of a longer list: each stands where its place in the whole list puts it, and the view
/// is as long as that list. Rows read before the first one held then move nothing, and the scroll bar tells where in the list
/// the viewer is. Only the rows near the view are made.
/// </summary>
/// <remarks>It holds where its rows go, so each <see cref="ItemsRepeater"/> has one of its own.</remarks>
public sealed partial class PlacedRowsLayout : VirtualizingLayout
{
    private int _first;
    private int _total;
    private (int From, int To) _made = (0, -1);

    public double RowHeight { get; init; } = 64;

    /// <summary>The items are the rows from place <paramref name="first"/> on, of <paramref name="total"/>.</summary>
    public void Place(int first, int total)
    {
        if ((first, total) != (_first, _total))
        {
            (_first, _total) = (first, total);
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(VirtualizingLayoutContext context, Size availableSize)
    {
        var near = context.RealizationRect;
        int from = Math.Max(0, PlaceAt(near.Top) - _first);
        int to = Math.Min(context.ItemCount - 1, PlaceAt(near.Bottom) - _first);
        _made = near.Height > 0 ? (from, to) : (0, -1);
        for (int index = _made.From; index <= _made.To; index++)
        {
            context.GetOrCreateElementAt(index).Measure(new Size(availableSize.Width, RowHeight));
        }
        return new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : 0, _total * RowHeight);
    }

    protected override Size ArrangeOverride(VirtualizingLayoutContext context, Size finalSize)
    {
        for (int index = _made.From; index <= Math.Min(_made.To, context.ItemCount - 1); index++)
        {
            context.GetOrCreateElementAt(index).Arrange(new Rect(0, (_first + index) * RowHeight, finalSize.Width, RowHeight));
        }
        return finalSize;
    }

    // The realization rectangle can be endless while the repeater is not in a view yet: no row is made for that.
    private int PlaceAt(double y) => double.IsFinite(y) ? (int)Math.Clamp(Math.Floor(y / RowHeight), 0, _total) : 0;
}
