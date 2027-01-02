using Granary.App.Services;
using Granary.App.Views;
using Granary.Core.Abstractions;
using Granary.Core.Navigation;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System.Diagnostics;
using Microsoft.UI.Xaml.Media;

namespace Granary.App;

// The player over the window (IPlayerOverlay): the whole window while it plays, title bar included, as the player page
// always had it, with the app hidden under it; minimized, the bar at the bottom of the page beside the sidebar, which
// goes on down to the window's edge, the page the title was played from still there and ending above the bar. A new
// title replaces the one that plays.
public sealed partial class MainWindow : IPlayerOverlay
{
    private const double DockNoticeGap = 12;

    // The settings and the admin area bring their own sidebar, as wide as the app's (SettingsPage, AdminPage).
    private const double SettingsSidebarWidth = 260;

    // As the rail opens over the page: the bar's edge moves aside with it, easing out.
    private static readonly TimeSpan DockSlide = TimeSpan.FromMilliseconds(250);

    private PlayerPage? _player;
    private double _dockLeft;
    private double _dockSlideFrom;
    private double _dockSlideTo;
    private long _dockSlideStart;
    private bool _isDockSliding;

    public bool IsPlayerOpen => _player is not null;

    public bool IsPlayerFull => _player is { IsDocked: false };

    public void Play(object? request)
    {
        if (request is not PlayRequest play)
        {
            return;
        }
        // A channel picked while another plays in the bar: the player is that TV set already.
        if (play.ChannelId is { } channelId && _player is { IsDocked: true } set && set.ViewModel.Channel is { } watched)
        {
            watched.Pick(channelId);
            Expand();
            return;
        }
        // A phone's title while the window is not in front (minimized, behind others, unfocused) changes nothing about the
        // window: no presenter is set or left, so it is neither restored nor raised (design 5.9).
        bool keepsWindow = IsFromPhone(play) && !_isInFront;
        if (_player is { } playing)
        {
            ClosePlayer(keepsWindow);
            // The engine's picture goes to one panel at a time: the new player takes it once the old one let it go.
            if (playing.IsLoaded)
            {
                // Meanwhile the next title counts as playing, so a page's theme does not start in between.
                BeginPlayerOpening();
                playing.Unloaded += OpenAfterUnloaded;
                return;

                void OpenAfterUnloaded(object sender, RoutedEventArgs e)
                {
                    playing.Unloaded -= OpenAfterUnloaded;
                    EndPlayerOpening();
                    try
                    {
                        Open(play, keepsWindow);
                    }
                    finally
                    {
                        ShowOtherMedia();
                    }
                }
            }
        }
        Open(play, keepsWindow);
    }

    private void Open(PlayRequest play, bool keepsWindow)
    {
        // A trailer in its own full screen would take the window out of full screen as it closes: the phone's title keeps
        // that full screen instead.
        if (keepsWindow && _modes.IsTrailerFullScreen)
        {
            _modes.SetFullScreen(true);
        }
        // A title that plays (from a Watch Party's room too) takes the window from a trailer.
        Trailers.Close();
        var page = new PlayerPage();
        page.MinimizeRequested += (_, _) => Dock();
        page.ExpandRequested += (_, _) => Expand();
        page.StopRequested += (_, _) => ClosePlayer();
        page.PadSeekReplaced += (_, _) => DropPadSeek();
        page.ViewModel.PropertyChanged += OnPlayerChanged;
        _player = page;
        ShowOtherMedia();
        PlayerHost.Child = page;
        PlayerHost.Visibility = Visibility.Visible;
        // Inside the window only: the player fills it again if it was the bar; the window itself is not touched.
        Expand();
        string? phone = TakeLaunch(play);
        page.Start(play, mayChangeWindow: !keepsWindow);
        // The viewer brought the window to the front while the player before unloaded, when no player was there to hear of
        // it: this one hears of it now, or its full screen would wait for the next time.
        if (keepsWindow && _isInFront)
        {
            page.WindowCameToFront();
        }
        if (phone is not null)
        {
            page.ViewModel.NoteStartedFromPhone(play, phone);
        }
    }

    public void ClosePlayer() => ClosePlayer(keepsWindow: false);

    // With keepsWindow (a phone's title takes its place while the window is not in front), a mini view stays: leaving it
    // would set another presenter and bring the window back.
    private void ClosePlayer(bool keepsWindow)
    {
        // A title still on its way counts as playing no longer: the player's own close is what the viewer asked for.
        EndPlayerOpening();
        if (_player is not { } page)
        {
            return;
        }
        _player = null;
        ShowOtherMedia();
        page.ViewModel.PropertyChanged -= OnPlayerChanged;
        StopDockSlide();
        page.Leave(keepsWindow);
        // Unloaded, the page lets go of its view model, its indicator and the engine's picture; one never loaded lets go of
        // the first two here.
        if (!page.IsLoaded)
        {
            page.DisposeOwn();
        }
        PlayerHost.Child = null;
        PlayerHost.Visibility = Visibility.Collapsed;
        ShowApp(true);
        ShowDockSpace();
        ShowDockNotice();
        ShowWindowButtons();
        ReturnFocusToPage();
    }

    private void Dock()
    {
        if (_player is not { } page)
        {
            return;
        }
        page.IsDocked = true;
        Grid.SetRow(PlayerHost, 1);
        Grid.SetRowSpan(PlayerHost, 1);
        PlayerHost.VerticalAlignment = VerticalAlignment.Bottom;
        PlayerHost.Height = PlayerDockLayout.Height;
        ShowDockSpace();
        ShowApp(true);
        PlaceDock(animate: false);
        ShowDockNotice();
        ShowWindowButtons();
        // Played from the start (--play), nothing is under the player yet.
        if (ShownPage is null)
        {
            _navigation.ShowSection(AppRoute.Home);
        }
        else
        {
            // Then to where it was on the page; the mark is read before the first element below takes focus.
            ReturnFocusToPage();
        }
        // The keyboard goes back to the page at once: the player's keys were its own.
        if (FocusManager.FindFirstFocusableElement(Stage) is UIElement first)
        {
            first.Focus(FocusState.Programmatic);
        }
    }

    private void Expand()
    {
        if (_player is not { } page)
        {
            return;
        }
        Grid.SetRow(PlayerHost, 0);
        Grid.SetRowSpan(PlayerHost, 2);
        StopDockSlide();
        PlayerHost.VerticalAlignment = VerticalAlignment.Stretch;
        PlayerHost.Height = double.NaN;
        PlayerHost.Margin = default;
        ShowApp(false);
        page.IsDocked = false;
        ShowDockSpace();
        ShowDockNotice();
        ShowWindowButtons();
    }

    // A notice the server or an administrator sent while the player is the bar shows above the bar, so it is seen there
    // too; the full player shows its own.
    private void OnPlayerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlayerViewModel.Notice))
        {
            ShowDockNotice();
        }
    }

    private void ShowDockNotice()
    {
        if (_player is not { IsDocked: true, ViewModel: { Notice: { } notice } })
        {
            DockNotice.Visibility = Visibility.Collapsed;
            return;
        }
        DockNotice.NoticeTitle = notice.Title;
        DockNotice.Message = notice.Message;
        DockNotice.IsWarning = notice.IsWarning;
        DockNotice.Visibility = Visibility.Visible;
        PlaceDockNotice();
    }

    // Its left edge is the bar's, as the bar slides; its foot a little above the bar's top.
    private void PlaceDockNotice() =>
        DockNotice.Margin = new Thickness(_dockLeft, 0, PlayerDockLayout.Inset, PlayerDockLayout.Height + PlayerDockLayout.Inset + DockNoticeGap);

    // The page ends above the bar, so nothing hides under it. Settings and Admin bring a sidebar of their own, which runs
    // to the window's foot beside the bar as the app's does: they keep their whole height and end their own page above it.
    private void ShowDockSpace()
    {
        var dock = new PlayerDockLayout(_player is { IsDocked: true });
        // The notice is a sibling of the player, outside both Stage and pages that reserve their own space.
        UpdateNotice.Margin = new Thickness(0, 0, PlayerDockLayout.UpdateInset, dock.UpdateBottom);
        if (ShownPage is IDockSpace page)
        {
            Stage.Margin = default;
            page.ReserveBottom(dock.Reserved);
        }
        else
        {
            Stage.Margin = new Thickness(0, 0, 0, dock.Reserved);
        }
    }

    // The bar starts right of the sidebar, as wide as the sidebar is: open, the rail of a title's page, or the settings'
    // own. Read from the sidebar's state rather than the page's layout, which lags behind a change of the sidebar's mode
    // (Back from a title's page to Home left the bar on the rail's edge, over the open sidebar). The rail opens over the
    // page: the bar moves aside with it, so the pane (Settings and the profile at its foot) is reached and the picture
    // still plays beside it, and comes back as the rail closes; a sidebar that opens or narrows takes the bar along too.
    private void PlaceDock(bool animate) => PlaceDock(animate, Navigation.IsPaneOpen);

    private void PlaceDock(bool animate, bool paneOpen)
    {
        if (_player is not { IsDocked: true })
        {
            return;
        }
        double left = !Navigation.IsPaneVisible ? (_navigation.Current is AppRoute.Settings or AppRoute.Admin ? SettingsSidebarWidth : 0)
            : paneOpen && Navigation.PaneDisplayMode is NavigationViewPaneDisplayMode.Left or NavigationViewPaneDisplayMode.LeftCompact
                ? Navigation.OpenPaneLength
            : Navigation.PaneDisplayMode is NavigationViewPaneDisplayMode.LeftCompact or NavigationViewPaneDisplayMode.Left
                ? Navigation.CompactPaneLength
            : 0;
        double target = left + PlayerDockLayout.Inset;
        if (!animate || Math.Abs(target - _dockLeft) < 0.5)
        {
            StopDockSlide();
            SetDockLeft(target);
            return;
        }
        if (_isDockSliding && Math.Abs(_dockSlideTo - target) < 0.5)
        {
            // Asked again on the way there: the slide goes on.
            return;
        }
        _dockSlideFrom = _dockLeft;
        _dockSlideTo = target;
        _dockSlideStart = Stopwatch.GetTimestamp();
        if (!_isDockSliding)
        {
            _isDockSliding = true;
            CompositionTarget.Rendering += OnDockSlideFrame;
        }
    }

    private void OnDockSlideFrame(object? sender, object e)
    {
        double t = Math.Clamp(Stopwatch.GetElapsedTime(_dockSlideStart) / DockSlide, 0, 1);
        double eased = 1 - Math.Pow(1 - t, 3);
        SetDockLeft(_dockSlideFrom + ((_dockSlideTo - _dockSlideFrom) * eased));
        if (t >= 1)
        {
            StopDockSlide();
        }
    }

    private void StopDockSlide()
    {
        if (_isDockSliding)
        {
            _isDockSliding = false;
            CompositionTarget.Rendering -= OnDockSlideFrame;
        }
    }

    private void SetDockLeft(double left)
    {
        _dockLeft = left;
        PlayerHost.Margin = new Thickness(left, 0, PlayerDockLayout.Inset, PlayerDockLayout.Inset);
        PlaceDockNotice();
    }

    // Under the full player the app is neither drawn nor reached, by the pointer, Tab or a screen reader; collapsed, it
    // keeps its pages, scroll positions and all.
    private void ShowApp(bool shown)
    {
        Navigation.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        PageBackButton.Opacity = shown ? 1 : 0;
        PageBackButton.IsHitTestVisible = shown;
        ShowActivity();
        ShowRemoteIndicator();
    }
}
