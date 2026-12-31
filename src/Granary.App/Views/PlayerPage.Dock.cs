using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views;

// Minimized: the player as the bar at the bottom of the window while the viewer browses (MainWindow.Player.cs). The
// picture plays on in a 160 × 90 box at the bar's left; everything of the full player is hidden, and it neither hides
// the pointer nor keeps the keyboard.
public sealed partial class PlayerPage
{
    public static readonly DependencyProperty IsDockedProperty =
        DependencyProperty.Register(nameof(IsDocked), typeof(bool), typeof(PlayerPage), new PropertyMetadata(false));

    public static readonly DependencyProperty IsCompactProperty =
        DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(PlayerPage), new PropertyMetadata(false));

    private const double DockVideoWidth = 160;
    private const double DockVideoInset = 8;

    private static readonly SolidColorBrush PlayerBackground = new(Colors.Black);
    private static readonly SolidColorBrush NoBackground = new(Colors.Transparent);

    /// <summary>Minimize asked for the bar.</summary>
    public event EventHandler? MinimizeRequested;

    /// <summary>The bar's picture, or its button, asked for the full player again.</summary>
    public event EventHandler? ExpandRequested;

    /// <summary>The bar's Stop asked to end playback.</summary>
    public event EventHandler? StopRequested;

    /// <summary>The player is the bar at the bottom of the window; the window sets it.</summary>
    public bool IsDocked
    {
        get => (bool)GetValue(IsDockedProperty);
        set => SetValue(IsDockedProperty, value);
    }

    /// <summary>A remote's way into the bar: its picture, which brings the player back.</summary>
    public bool FocusDock() => IsDocked && DockVideoButton.Focus(FocusState.Keyboard);

    /// <summary>The full player's controls are away: in the mini view, or as the bar.</summary>
    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        private set => SetValue(IsCompactProperty, value);
    }

    private void InitializeDock()
    {
        RegisterPropertyChangedCallback(IsDockedProperty, (_, _) => OnDockedChanged());
        RegisterPropertyChangedCallback(IsMiniViewProperty, (_, _) => IsCompact = IsMiniView || IsDocked);
        // There is no room for the channels in the mini view.
        RegisterPropertyChangedCallback(IsCompactProperty, (_, _) => CloseChannelList());
    }

    private void OnDockedChanged()
    {
        IsCompact = IsMiniView || IsDocked;
        // The bar's picture is a button: no shield over it.
        KeepShield();
        Root.Background = IsDocked ? NoBackground : PlayerBackground;
        if (IsDocked)
        {
            // The bar belongs to the window as the viewer set it, full screen or not, never to the mini view: leaving that
            // returns to where it was opened from.
            SetMiniView(false);
            CloseMenus();
            // Minimized after an Esc out of full screen: that Esc was not on the way out.
            _fullScreen.ForgetEscape();
        }
        ShowNextUpScreen();
        ShowScreenLogo();
        ShowControls();
        LiftSubtitles();
        if (!IsDocked)
        {
            Focus(FocusState.Programmatic);
        }
    }

    // The picture's place: in the bar's box, its part of the Playing Next screen, or the whole page.
    private void PlaceVideoFrame()
    {
        if (IsDocked)
        {
            VideoFrame.Width = DockVideoWidth;
            VideoFrame.Height = DockVideoWidth * 9 / 16;
            VideoFrame.HorizontalAlignment = HorizontalAlignment.Left;
            VideoFrame.VerticalAlignment = VerticalAlignment.Center;
            VideoFrame.Margin = new Thickness(DockVideoInset, 0, 0, 0);
            VideoFrame.CornerRadius = new CornerRadius(8);
            VideoFrame.BorderThickness = default;
            Canvas.SetZIndex(VideoFrame, 2);
        }
        else if (ShowsNextUpScreen)
        {
            PlaceMiniPlayer();
            VideoFrame.CornerRadius = new CornerRadius(16);
            VideoFrame.BorderThickness = new Thickness(1);
            VideoFrame.BorderBrush = MiniPlayerEdge;
            Canvas.SetZIndex(VideoFrame, 2);
        }
        else
        {
            VideoFrame.Width = double.NaN;
            VideoFrame.Height = double.NaN;
            VideoFrame.HorizontalAlignment = HorizontalAlignment.Stretch;
            VideoFrame.VerticalAlignment = VerticalAlignment.Stretch;
            VideoFrame.Margin = default;
            VideoFrame.CornerRadius = default;
            VideoFrame.BorderThickness = default;
            Canvas.SetZIndex(VideoFrame, 0);
        }
    }

    // A menu or panel left open would float over the pages.
    private void CloseMenus()
    {
        foreach (var menu in Menus)
        {
            menu.Hide();
        }
    }

    private bool _isPointerOverDockVideo;

    private void OnDockVideoPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOverDockVideo = true;
        ShowDockVideoHover();
    }

    private void OnDockVideoPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOverDockVideo = false;
        ShowDockVideoHover();
    }

    private void OnDockVideoFocusChanged(object sender, RoutedEventArgs e) => ShowDockVideoHover();

    private void ShowDockVideoHover() =>
        DockVideoHover.Opacity = _isPointerOverDockVideo || DockVideoButton.FocusState == FocusState.Keyboard ? 1 : 0;

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => MinimizeRequested?.Invoke(this, EventArgs.Empty);

    private void OnMinimizeAsked(object? sender, EventArgs e) => MinimizeRequested?.Invoke(this, EventArgs.Empty);

    // With a key (a remote's OK on the picture), the player comes back as OK shows its controls: focus on Play/Pause.
    private void OnExpandClick(object sender, RoutedEventArgs e)
    {
        ExpandRequested?.Invoke(this, EventArgs.Empty);
        if (_lastInputWasKey)
        {
            // Once the full player's controls are back in the layout.
            DispatcherQueue.TryEnqueue(() =>
            {
                ShowControls();
                FocusTransport();
            });
        }
    }

    private void OnDockStopClick(object sender, RoutedEventArgs e) => StopRequested?.Invoke(this, EventArgs.Empty);

    // Instance methods because x:Bind function bindings call them on the page.
    public Visibility ShowsDockSeekBar(bool isDocked, bool isChannel) => isDocked && !isChannel ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsDockCover(bool isDocked, bool isCovered) => isDocked && isCovered ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsUndocked(bool isDocked) => isDocked ? Visibility.Collapsed : Visibility.Visible;
}
