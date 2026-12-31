using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>
/// For a table on a page: the scroller around it, as the web's <c>components/ui/table.tsx</c> (<c>overflow-x-auto</c>). The
/// table fills the page, but is never narrower than <see cref="LeastWidthProperty"/>: a narrow window scrolls it sideways
/// instead of squeezing its columns until headings and values are cut. The table gets that width itself: a sideways scroller
/// measures without a limit, and each row would then size its columns by its own texts. The mouse wheel keeps scrolling the
/// page (<see cref="WheelScrollsPage"/>).
/// </summary>
public static class SidewaysTable
{
    /// <summary>Room under the last row for the scroll bar, while there is one.</summary>
    private const double BarRoom = 12;

    /// <summary>
    /// Room round the table for the focus rectangle, which is drawn outside a button and would be cut at the scroller's
    /// edge. The scroller is that much larger, so the table stays where it would be without one.
    /// </summary>
    private const double FocusRoom = 4;

    public static readonly DependencyProperty LeastWidthProperty = DependencyProperty.RegisterAttached(
        "LeastWidth", typeof(double), typeof(SidewaysTable), new PropertyMetadata(0d, OnLeastWidthChanged));

    public static double GetLeastWidth(ScrollView scroller) => (double)scroller.GetValue(LeastWidthProperty);

    public static void SetLeastWidth(ScrollView scroller, double value) => scroller.SetValue(LeastWidthProperty, value);

    private static void OnLeastWidthChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not ScrollView scroller)
        {
            return;
        }
        scroller.ContentOrientation = ScrollingContentOrientation.Horizontal;
        scroller.HorizontalScrollMode = ScrollingScrollMode.Auto;
        scroller.HorizontalScrollBarVisibility = ScrollingScrollBarVisibility.Auto;
        scroller.VerticalScrollMode = ScrollingScrollMode.Disabled;
        scroller.VerticalScrollBarVisibility = ScrollingScrollBarVisibility.Hidden;
        scroller.IsTabStop = false;
        scroller.Margin = new Thickness(-FocusRoom);
        WheelScrollsPage.SetIsEnabled(scroller, true);
        scroller.SizeChanged -= OnSizeChanged;
        scroller.SizeChanged += OnSizeChanged;
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var scroller = (ScrollView)sender;
        if (scroller.Content is not FrameworkElement table || e.NewSize.Width <= 0 || e.NewSize.Width == e.PreviousSize.Width)
        {
            return;
        }
        double least = GetLeastWidth(scroller);
        double room = e.NewSize.Width - (2 * FocusRoom);
        table.Width = Math.Max(least, room);
        table.Margin = new Thickness(FocusRoom, FocusRoom, FocusRoom, FocusRoom + (room < least ? BarRoom : 0));
    }
}
