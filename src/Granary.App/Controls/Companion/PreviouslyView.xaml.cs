using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.Companion;

/// <summary>The companion's "Previously on".</summary>
public sealed partial class PreviouslyView : UserControl
{
    public PreviouslyView() => InitializeComponent();

    public PreviouslyViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    public Visibility Shows(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility Hides(bool isShown) => isShown ? Visibility.Collapsed : Visibility.Visible;

    // The button that was pressed goes with its page: the focus moves to the way back, and from there to the button again.
    private void OnEarlierClick(object sender, RoutedEventArgs e)
    {
        var focus = ((Control)sender).FocusState;
        ViewModel?.ShowEarlierCommand.Execute(null);
        FocusLater(BackButton, focus);
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        var focus = ((Control)sender).FocusState;
        ViewModel?.BackToRecapCommand.Execute(null);
        FocusLater(EarlierButton, focus);
    }

    // Not through its command, which would turn the button off while the page is read, and take the focus from it.
    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.Earlier?.LoadMoreCommand is { IsRunning: false } more)
        {
            more.Execute(null);
        }
    }

    private void FocusLater(Control target, FocusState focus) =>
        DispatcherQueue.TryEnqueue(() => target.Focus(focus == FocusState.Unfocused ? FocusState.Programmatic : focus));
}
