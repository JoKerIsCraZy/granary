using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace Granary.App.Controls;

/// <summary>
/// Shows a sidebar's scroll bar while the mouse is over the sidebar and fades it out as the mouse leaves, as the web's
/// sidebars do (<c>.sidebar-scroll</c> in <c>app.css</c>). WinUI goes by time instead: its bar stays for seconds after the
/// mouse has left, and goes under a mouse that rests. With Windows' "Always show scrollbars" on, the bar always shows.
/// </summary>
public static class HoverScrollBar
{
    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached("IsEnabled", typeof(bool), typeof(HoverScrollBar), new PropertyMetadata(false, OnIsEnabledChanged));

    // The web's transition.
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(200);

    private static readonly UISettings WindowsSettings = new();

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    /// <summary>Turns it on for a <see cref="ScrollViewer"/>, for as long as that lives.</summary>
    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        // Its template is there with its first size at the latest, and nothing has been drawn yet.
        if (sender is ScrollViewer scroller && (bool)e.NewValue && !Follow(scroller))
        {
            scroller.SizeChanged += OnSizeChanged;
        }
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var scroller = (ScrollViewer)sender;
        if (Follow(scroller))
        {
            scroller.SizeChanged -= OnSizeChanged;
        }
    }

    // False while there is no template yet.
    private static bool Follow(ScrollViewer scroller)
    {
        if (FindBar(scroller) is not { } bar)
        {
            return false;
        }
        bool isOver = false;
        bool isDragged = false;
        Show();
        bar.OpacityTransition = new ScalarTransition { Duration = Fade };

        // Handled ones too: a button under the mouse (a section's header) marks its own pointer events handled.
        scroller.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, e) =>
        {
            // A drag that began here reports its moves here wherever the mouse is.
            var point = e.GetCurrentPoint(scroller).Position;
            isOver = e.Pointer.PointerDeviceType is not PointerDeviceType.Touch
                && point.X >= 0 && point.X < scroller.ActualWidth && point.Y >= 0 && point.Y < scroller.ActualHeight;
            Show();
        }), handledEventsToo: true);
        // Not by its position: a mouse that leaves the window is last seen inside. An entry can report the mouse gone while it
        // is still over the sidebar; the move that comes with it shows the bar again before anything is drawn.
        scroller.AddHandler(UIElement.PointerExitedEvent, new PointerEventHandler((_, _) =>
        {
            isOver = false;
            Show();
        }), handledEventsToo: true);
        // A dragged bar stays until it is let go, wherever the mouse is by then.
        bar.Scroll += (_, e) =>
        {
            isDragged = e.ScrollEventType is ScrollEventType.ThumbTrack;
            Show();
        };
        // Windows' setting can change while the bar is hidden. The event is raised off the UI thread, and its handler would keep
        // the page in memory, so it is followed only while the sidebar is loaded.
        TypedEventHandler<UISettings, UISettingsAutoHideScrollBarsChangedEventArgs> onSettingChanged =
            (_, _) => scroller.DispatcherQueue.TryEnqueue(Show);
        if (scroller.IsLoaded)
        {
            WindowsSettings.AutoHideScrollBarsChanged += onSettingChanged;
        }
        scroller.Loaded += (_, _) =>
        {
            // Once, also when its first load is still to be reported.
            WindowsSettings.AutoHideScrollBarsChanged -= onSettingChanged;
            WindowsSettings.AutoHideScrollBarsChanged += onSettingChanged;
            Show();
        };
        scroller.Unloaded += (_, _) =>
        {
            WindowsSettings.AutoHideScrollBarsChanged -= onSettingChanged;
            isOver = false;
            isDragged = false;
            Show();
        };
        return true;

        void Show()
        {
            bool shows = isOver || isDragged || !WindowsSettings.AutoHideScrollBars;
            bar.Opacity = shows ? 1 : 0;
            // What WinUI falls back to when its own time is up: the bar then stays under a mouse that rests, and an unseen one
            // is out of a finger's way.
            bar.IndicatorMode = shows ? ScrollingIndicatorMode.MouseIndicator : ScrollingIndicatorMode.None;
        }
    }

    private static ScrollBar? FindBar(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            // Not in what it scrolls, which can have scrollers of its own.
            if (child is ScrollContentPresenter)
            {
                continue;
            }
            if ((child is ScrollBar { Name: "VerticalScrollBar" } bar ? bar : FindBar(child)) is { } found)
            {
                return found;
            }
        }
        return null;
    }
}
