using Granary.App.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>A page that stays in the window while another one shows (<see cref="PageStop"/>).</summary>
public interface IKeptPage
{
    /// <summary>The page shows now, as <see cref="Page.OnNavigatedTo"/> says to others.</summary>
    void Arrive(NavigationMode mode, object? parameter);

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
        ((IKeptPage)Kept).Arrive(e.NavigationMode, e.Parameter);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ((IKeptPage)Kept).Leave();
        Kept.Visibility = Visibility.Collapsed;
        MediaCardView.ForgetPointer();
        base.OnNavigatedFrom(e);
    }
}
