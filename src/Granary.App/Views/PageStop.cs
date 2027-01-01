using Granary.App.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>A page that stays in the window while another one shows (<see cref="PageStop"/>).</summary>
public interface IKeptPage
{
    /// <summary>
    /// The page shows now, as <see cref="Page.OnNavigatedTo"/> says to others. <paramref name="window"/> gives the window's size
    /// and scale: the page's own root is not there yet on its first visit.
    /// </summary>
    void Arrive(NavigationMode mode, object? parameter, XamlRoot? window);

    /// <summary>Another page shows now: the page stays in the window unseen, so nothing of it is unloaded.</summary>
    void Leave();
}

/// <summary>
/// The frame's place for a page full of cards: the stop is empty and comes and goes, the page lies beside the frame and is
/// only hidden. Taking such a page out of the window and putting it back was most of the wait on the way back to it.
/// The window puts the page beside the frame (MainWindow.KeepInWindow).
/// </summary>
public abstract partial class PageStop : Page
{
    private Page? _kept;

    /// <summary>The page the viewer sees at this stop.</summary>
    public Page Kept => _kept ??= Make();

    protected abstract Page Make();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        Kept.Visibility = Visibility.Visible;
        ((IKeptPage)Kept).Arrive(e.NavigationMode, e.Parameter, Frame?.XamlRoot);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ((IKeptPage)Kept).Leave();
        Kept.Visibility = Visibility.Collapsed;
        MediaCardView.ForgetPointer();
        CloseMenus();
        base.OnNavigatedFrom(e);
    }

    // WinUI closes a menu or flyout when what it opened from leaves the window, which nothing on a hidden page does: one open
    // as the app itself goes to another page would stay over that one. Which page it belongs to is not said, and a page
    // change closes the window's own as well. A moment later, as WinUI does: the click that led here may still be closing it.
    private void CloseMenus()
    {
        if (Kept.XamlRoot is not { } root)
        {
            return;
        }
        var open = VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Where(popup => popup.Child is FlyoutPresenter or MenuFlyoutPresenter).ToList();
        if (open.Count > 0)
        {
            DispatcherQueue.TryEnqueue(() => open.ForEach(popup => popup.IsOpen = false));
        }
    }
}
