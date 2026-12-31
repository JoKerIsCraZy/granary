using Granary.Core.ViewModels;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// Keeps a panel in sight while the page scrolls through the column it stands in (<see cref="StickyPlace"/>). The composition
/// moves it with the page, so it never trails the scroll. Pointer input still goes by where layout put it: only for a panel
/// that takes none.
/// </summary>
internal sealed class StickyInScroll
{
    private readonly FrameworkElement _panel;
    private readonly FrameworkElement _column;
    private ScrollViewer? _scroller;
    private FrameworkElement? _content;
    private CompositionPropertySet? _place;

    private StickyInScroll(FrameworkElement panel, FrameworkElement column)
    {
        _panel = panel;
        _column = column;
        panel.Loaded += (_, _) => Follow();
        panel.Unloaded += (_, _) => LetGo();
    }

    /// <summary>Keeps <paramref name="panel"/> in sight within <paramref name="column"/>, in the scroller they are in.</summary>
    public static void Keep(FrameworkElement panel, FrameworkElement column) => _ = new StickyInScroll(panel, column);

    private void Follow()
    {
        if (_scroller is not null || ScrollerOf(_panel) is not { Content: FrameworkElement content } scroller)
        {
            return;
        }
        _scroller = scroller;
        _content = content;
        var scroll = ElementCompositionPreview.GetScrollViewerManipulationPropertySet(scroller);
        _place = scroll.Compositor.CreatePropertySet();
        Place();
        // Whatever moves the panel or gives it more way down changes one of these.
        scroller.SizeChanged += OnSizeChanged;
        content.SizeChanged += OnSizeChanged;
        _column.SizeChanged += OnSizeChanged;
        _panel.SizeChanged += OnSizeChanged;

        ElementCompositionPreview.SetIsTranslationEnabled(_panel, true);
        var way = scroll.Compositor.CreateExpressionAnimation(StickyPlace.Expression);
        way.SetReferenceParameter("scroll", scroll);
        way.SetReferenceParameter("p", _place);
        ElementCompositionPreview.GetElementVisual(_panel).StartAnimation("Translation.Y", way);
    }

    private void LetGo()
    {
        if (_scroller is not { } scroller)
        {
            return;
        }
        ElementCompositionPreview.GetElementVisual(_panel).StopAnimation("Translation.Y");
        scroller.SizeChanged -= OnSizeChanged;
        _content!.SizeChanged -= OnSizeChanged;
        _column.SizeChanged -= OnSizeChanged;
        _panel.SizeChanged -= OnSizeChanged;
        _scroller = null;
        _content = null;
        _place = null;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Place();

    // The panel's own place is its parent's and its offset in it: its transform would hold the way it has already gone.
    private void Place()
    {
        if (_place is not { } place || VisualTreeHelper.GetParent(_panel) is not UIElement parent)
        {
            return;
        }
        double top = TopOf(parent) + _panel.ActualOffset.Y;
        var sticky = StickyPlace.Of(top, _panel.ActualHeight, TopOf(_column) + _column.ActualHeight, _scroller!.ActualHeight);
        place.InsertScalar("start", (float)(sticky.Start - StickyPlace.Gap));
        place.InsertScalar("room", (float)sticky.Room);
    }

    private double TopOf(UIElement element) => element.TransformToVisual(_content).TransformPoint(new Point(0, 0)).Y;

    private static ScrollViewer? ScrollerOf(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is ScrollViewer scroller)
            {
                return scroller;
            }
        }
        return null;
    }
}
