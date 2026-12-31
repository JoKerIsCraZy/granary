using System.Windows.Input;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// A program's details over the page. The panel holds the focus while it is open, the arrow keys included, and gives it back
/// to what opened it.
/// </summary>
public sealed partial class ProgramSheet : UserControl
{
    public static readonly DependencyProperty DetailsProperty =
        DependencyProperty.Register(nameof(Details), typeof(ProgramPanelViewModel), typeof(ProgramSheet),
            new PropertyMetadata(null, (sender, _) => ((ProgramSheet)sender).OnDetailsChanged()));

    public static readonly DependencyProperty CloseCommandProperty =
        DependencyProperty.Register(nameof(CloseCommand), typeof(ICommand), typeof(ProgramSheet), new PropertyMetadata(null));

    private const double ScrollStep = 80;

    private Control? _opener;

    public ProgramSheet() => InitializeComponent();

    /// <summary>The details to show; null closes the panel.</summary>
    public ProgramPanelViewModel? Details
    {
        get => (ProgramPanelViewModel?)GetValue(DetailsProperty);
        set => SetValue(DetailsProperty, value);
    }

    public ICommand? CloseCommand
    {
        get => (ICommand?)GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    public bool IsOpen => Details is not null;

    /// <summary>It opened, closed, or shows another program.</summary>
    public event EventHandler? OpenChanged;

    /// <summary>Where the focus goes when what opened the details is gone (a favorite turned off leaves its shelf).</summary>
    public event EventHandler? FocusLost;

    private void OnDetailsChanged()
    {
        OpenChanged?.Invoke(this, EventArgs.Empty);
        if (Details is null)
        {
            Close();
            return;
        }
        Scroller.ChangeView(null, 0, null, disableAnimation: true);
        if (Visibility == Visibility.Collapsed)
        {
            Open();
        }
    }

    private void Open()
    {
        _opener = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as Control : null;
        var state = _opener?.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
        // In from the right edge: the first place without a transition, the second with it.
        var transition = Panel.TranslationTransition;
        Panel.TranslationTransition = null;
        Panel.Translation = new((float)Panel.Width, 0, 0);
        Visibility = Visibility.Visible;
        Panel.TranslationTransition = transition;
        DispatcherQueue.TryEnqueue(() =>
        {
            Panel.Translation = default;
            Program.FocusClose(state);
        });
    }

    private void Close()
    {
        if (Visibility == Visibility.Collapsed)
        {
            return;
        }
        var focused = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
        bool hadFocus = focused is not null && Holds(focused);
        var state = (focused as Control)?.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
        Visibility = Visibility.Collapsed;
        var opener = _opener;
        _opener = null;
        // Only a focus the panel held goes back: a page that is left puts it where it belongs itself.
        if (hadFocus && !(opener is { IsLoaded: true } && opener.Focus(state)))
        {
            FocusLost?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool Holds(DependencyObject element)
    {
        for (var at = element; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (ReferenceEquals(at, this))
            {
                return true;
            }
        }
        return false;
    }

    // Taps on the panel are its own: only the page beside it closes it.
    private void OnScrimTapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Scrim))
        {
            CloseCommand?.Execute(null);
        }
    }

    // The arrow keys stay in the panel; where nothing takes the focus that way, up and down scroll its text.
    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        FocusNavigationDirection? direction = e.Key switch
        {
            VirtualKey.Up => FocusNavigationDirection.Up,
            VirtualKey.Down => FocusNavigationDirection.Down,
            VirtualKey.Left => FocusNavigationDirection.Left,
            VirtualKey.Right => FocusNavigationDirection.Right,
            _ => null,
        };
        if (direction is not { } towards)
        {
            return;
        }
        e.Handled = true;
        if (!FocusManager.TryMoveFocus(towards, new FindNextElementOptions { SearchRoot = Panel }) && towards is FocusNavigationDirection.Up or FocusNavigationDirection.Down)
        {
            Scroller.ChangeView(null, Scroller.VerticalOffset + (towards == FocusNavigationDirection.Up ? -ScrollStep : ScrollStep), null);
        }
    }
}
