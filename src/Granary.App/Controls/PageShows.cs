using Granary.App.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>
/// Whether the page a control is on shows. A page kept in the window (<see cref="IKeptPage"/>) is only hidden when the viewer
/// leaves, so nothing on it is unloaded: a control that stops something then asks here as well.
/// </summary>
internal sealed class PageShows
{
    private readonly FrameworkElement _owner;
    private readonly Action<bool> _changed;
    private Page? _page;
    private long _token;

    /// <summary><paramref name="changed"/> hears of each time the page is hidden at once, and of its return once it is drawn.</summary>
    public PageShows(FrameworkElement owner, Action<bool> changed)
    {
        _owner = owner;
        _changed = changed;
        owner.Loaded += (_, _) => Follow(KeptPageOf(owner));
        owner.Unloaded += (_, _) =>
        {
            // WinUI can raise Unloaded while the control is in the tree again.
            if (!owner.IsLoaded)
            {
                Follow(null);
            }
        };
    }

    /// <summary>False only on a kept page that is hidden.</summary>
    public bool IsTrue => _page is not { Visibility: Visibility.Collapsed };

    // Not for longer than the control is loaded: the page would hold it.
    private void Follow(Page? page)
    {
        if (ReferenceEquals(page, _page))
        {
            return;
        }
        _page?.UnregisterPropertyChangedCallback(UIElement.VisibilityProperty, _token);
        _page = page;
        if (page is not null)
        {
            _token = page.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, OnVisibilityChanged);
        }
    }

    private void OnVisibilityChanged(DependencyObject sender, DependencyProperty property)
    {
        if (!IsTrue)
        {
            _changed(false);
            return;
        }
        _owner.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_owner.IsLoaded && IsTrue)
            {
                _changed(true);
            }
        });
    }

    private static Page? KeptPageOf(FrameworkElement owner)
    {
        for (var at = VisualTreeHelper.GetParent(owner); at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is Page page)
            {
                return page is IKeptPage ? page : null;
            }
        }
        return null;
    }
}
