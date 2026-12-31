using Granary.App.Controls;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Views;

// The controls take the shape the player's width allows (PlayerHudLayout), as the web's PlayerControls: labels beside the
// buttons on a wide player, and below 1024 pixels the compact layout, whose More menu holds what no longer fits.
public sealed partial class PlayerPage
{
    public static readonly DependencyProperty HudProperty = DependencyProperty.Register(nameof(Hud), typeof(PlayerHudLayout),
        typeof(PlayerPage), new PropertyMetadata(PlayerHudLayout.For(double.MaxValue)));

    // The dark behind the controls, as the web's scrims: a share of the player's height, and never less than the controls need.
    private const double TopScrimShare = 0.18;
    private const double TopScrimMin = 128;
    private const double BottomScrimShare = 0.46;
    private const double BottomScrimMin = 272;

    // The menu that is open, and the button it stands over, which keeps its highlight meanwhile.
    private FlyoutBase? _openMenu;
    private Button? _menuButton;

    /// <summary>How the controls sit at the player's width.</summary>
    public PlayerHudLayout Hud
    {
        get => (PlayerHudLayout)GetValue(HudProperty);
        private set => SetValue(HudProperty, value);
    }

    private FlyoutBase[] Menus => [RemoteMenu, SleepTimerMenu, AudioMenu, SubtitleMenu, ChaptersMenu, SettingsMenu, MoreMenu];

    private void InitializeHud()
    {
        foreach (var menu in Menus)
        {
            menu.Opening += OnMenuOpening;
            menu.Closed += OnMenuClosed;
        }
        SizeChanged += (_, e) => ArrangeHud(e.NewSize);
        ApplyHud();
    }

    // At the size the page has, when what plays asks for other controls.
    private void ArrangeHud() => ArrangeHud(new Size(ActualWidth, ActualHeight));

    private void ArrangeHud(Size page)
    {
        var size = PlaceChannelList(page);
        // The web's 16vw.
        ChannelBar.WidestWord = page.Width * 0.16;
        TopScrim.Height = Math.Min(size.Height, Math.Max(TopScrimMin, size.Height * TopScrimShare));
        BottomScrim.Height = Math.Min(size.Height, Math.Max(BottomScrimMin, size.Height * BottomScrimShare));
        var hud = PlayerHudLayout.For(size.Width, ViewModel.IsLiveChannel);
        if (!hud.Equals(Hud))
        {
            // A menu would stay over a button that has moved or gone into More.
            CloseMenus();
            Hud = hud;
            ApplyHud();
        }
        DockRow.PictureMiddle = size.Height / 2 - DockPadding(hud.IsTight).Bottom;
        LiftSubtitles();
    }

    private void ApplyHud()
    {
        ArrangeBarButtons();
        ArrangeTransport();
        PlaceVolumeSlider();
        AudioMenu.FlyoutPresenterStyle = (Style)Resources[Hud.IsCompact ? "SiloHudFixedMenuStyle" : "SiloHudAudioMenuStyle"];
        SubtitleMenu.FlyoutPresenterStyle = (Style)Resources[Hud.IsCompact ? "SiloHudFixedMenuStyle" : "SiloHudSubtitleMenuStyle"];
        // From the seek bar the arrows go to Play/Pause, not to whatever sits nearest the bar's left end: down to it in the
        // row, up to it over the picture.
        SeekBar.XYFocusDown = Hud.IsTransportOverPicture ? null : PlayPauseButton;
        SeekBar.XYFocusUp = Hud.IsTransportOverPicture ? PlayPauseButton : null;
        LiveTimeline.XYFocusDown = PlayPauseButton;
    }

    // A live channel's transport is three plain icons at the left, Play first, as the web's LiveControls.tsx; a title's stands
    // in the middle with Play between the skips.
    private void ArrangeTransport()
    {
        var buttons = Transport.Children;
        int place = Hud.IsLive ? 1 : 2;
        int at = buttons.IndexOf(PlayPauseButton);
        if (at != place)
        {
            buttons.Move((uint)at, (uint)place);
        }
        PlayPauseButton.Style = (Style)Resources[Hud.IsLive ? "SiloHudIconButtonStyle" : "SiloHudPlayButtonStyle"];
        SkipBackButton.Style = SkipForwardButton.Style = (Style)Resources[Hud.IsLive ? "SiloHudIconButtonStyle" : "SiloHudTransportButtonStyle"];
        ShowLiveSkips();
    }

    private void OnMenuOpening(object? sender, object e)
    {
        ReleaseMenuButton();
        if (sender is FlyoutBase { Target: Button button } menu)
        {
            _openMenu = menu;
            _menuButton = button;
            button.Background = ThemeBrush("SiloHudHoverBrush");
        }
    }

    private void OnMenuClosed(object? sender, object e)
    {
        // One opened from More's own rows has taken the button over by now.
        if (ReferenceEquals(sender, _openMenu))
        {
            ReleaseMenuButton();
        }
    }

    private void ReleaseMenuButton()
    {
        _menuButton?.ClearValue(BackgroundProperty);
        _menuButton = null;
        _openMenu = null;
    }

    // Settings → Playback → Player buttons orders both the bar and More, each button moved only where it is not in its
    // place yet. Tab and a remote's arrows follow it.
    private void ArrangeBarButtons()
    {
        // The hairlines and the phone remote's icon lead the bar's right side.
        Arrange(RightControls.Children, RemoteButton, ViewModel.Bar.Rail(Hud.IsCompact).Select(RailElement));
        Arrange(MoreRows.Children, MoreHeading, ViewModel.Bar.More(Hud.IsCompact).Select(MoreRow));
    }

    private static void Arrange(UIElementCollection children, UIElement first, IEnumerable<UIElement> elements)
    {
        int index = children.IndexOf(first) + 1;
        foreach (var element in elements)
        {
            int at = children.IndexOf(element);
            if (at != index)
            {
                children.Move((uint)at, (uint)index);
            }
            index++;
        }
    }

    // Without a button, More.
    private UIElement RailElement(PlayerButton? button) => button switch
    {
        null => MoreButton,
        PlayerButton.Volume => VolumeSlot,
        PlayerButton.SleepTimer => SleepTimerButton,
        PlayerButton.Audio => AudioSlot,
        PlayerButton.Subtitles => SubtitleButton,
        PlayerButton.Chapters => ChaptersButton,
        PlayerButton.Settings => SettingsButton,
        PlayerButton.FullScreen => FullScreenButton,
        _ => throw new ArgumentOutOfRangeException(nameof(button), button, "Always in More"),
    };

    private UIElement MoreRow(PlayerButton button) => button switch
    {
        PlayerButton.Volume => MoreVolumeRow,
        PlayerButton.SleepTimer => MoreSleepRow,
        PlayerButton.Audio => MoreAudioRow,
        PlayerButton.Chapters => MoreChaptersRow,
        PlayerButton.Fill => MoreFillRow,
        PlayerButton.PlaybackInfo => MorePlaybackInfoRow,
        PlayerButton.EditMarkers => MoreEditMarkersRow,
        PlayerButton.MiniView => MoreMiniViewRow,
        _ => throw new ArgumentOutOfRangeException(nameof(button), button, "Always in the bar"),
    };

    // The compact layout's entries: More goes, and the menu they name takes its place.
    private void OnMoreSleepClick(object sender, RoutedEventArgs e) => OpenFromMore(SleepTimerMenu);

    private void OnMoreAudioClick(object sender, RoutedEventArgs e) => OpenFromMore(AudioMenu);

    private void OnMoreChaptersClick(object sender, RoutedEventArgs e) => OpenFromMore(ChaptersMenu);

    private void OpenFromMore(FlyoutBase menu)
    {
        MoreMenu.Hide();
        menu.ShowAt(MoreButton);
    }

    private void OnMorePlaybackInfoClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.Hide();
        ViewModel.TogglePlaybackInfoCommand.Execute(null);
    }

    private void OnMoreEditMarkersClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.Hide();
        ViewModel.ToggleMarkerEditCommand.Execute(null);
    }

    private void OnMoreMiniViewClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.Hide();
        SetMiniView(!_modes.IsMiniView);
    }

    // Instance methods because x:Bind function bindings call them on the page; one per target type.

    // Below the title bar's strip, and as far from the side as the dock.
    public Thickness TopBarPadding(bool isTight) => new(isTight ? 16 : 32, TitleBarHeight + 8, 16, 0);

    public Thickness DockPadding(bool isTight) => isTight ? new(16, 16, 16, 12) : new(32, 16, 32, 32);

    public Thickness DockRowMargin(bool isCompact, bool isLive) => new(0, isLive ? 0 : isCompact ? 4 : 12, 0, 0);

    public double TimesGap(bool isCompact, bool isTight, bool isChannel) => !isCompact && !isChannel ? 0 : isTight ? 8 : 12;

    public double TransportGap(bool isCompact, bool isTight, bool isLive) => isLive ? isTight ? 4 : 6 : isCompact && !isTight ? 20 : 12;

    public double TitleSize(bool isCompact) => isCompact ? 20 : 18;

    // A round button becomes a pill where it has a word beside its icon.
    public Thickness LabelledPadding(bool hasLabel) => hasLabel ? new(14, 0, 14, 0) : new(0);

    public Thickness SettingsPadding(string label, string speedBadge, bool showsLabel) =>
        LabelledPadding((showsLabel && label.Length > 0) || speedBadge.Length > 0);

    public Visibility ShowsSettingsLabel(string label, bool showsLabel) =>
        showsLabel && label.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public double PlayPauseSize(bool isLive) => isLive ? 22 : 26;

    public Geometry PlayPauseIcon(bool isPaused, bool isLive) => HudIcons.Draw(isPaused ? "Play" : "Pause", PlayPauseSize(isLive));

    // The play triangle's weight sits left of its box; one pixel to the right it looks centred in the disc.
    public Thickness PlayPauseIconMargin(bool isPaused, bool isLive) => isPaused && !isLive ? new(2, 0, 0, 0) : new(0);

    public Geometry SubtitleIcon(bool isOn) => HudIcons.Draw(isOn ? "Captions" : "CaptionsOff", 22);

    public Geometry FullScreenIcon(bool isFullScreen) => HudIcons.Draw(isFullScreen ? "ExitFullScreen" : "FullScreen", 22);

    // The times beside the seek bar in the compact layout.
    public string ElapsedText(double position, double duration) => PlayerTime.Format(position, duration);

    public string RemainingText(double position, double duration) =>
        AppText.Get("web.player.controls.remainingTime", ("time", PlayerTime.Format(duration - position, duration)));

    public string RemainingName(double position, double duration) =>
        AppText.Get("web.player.controls.remainingTimeLabel", ("time", PlayerTime.Format(duration - position, duration)));

    // The line under the title: the episode and the chapter, and in the compact layout the end clock behind them.
    public Visibility ShowsMetaLine(string subtitle, string chapter, string endsAt, bool isCompact) =>
        subtitle.Length > 0 || chapter.Length > 0 || (isCompact && endsAt.Length > 0) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsEndInMeta(string endsAt, bool isCompact) =>
        isCompact && endsAt.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsEndDot(string subtitle, string chapter) =>
        subtitle.Length > 0 || chapter.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    // "Audio tracks, English 5.1" and "Subtitles, German", as the web names the buttons by what is on.
    public string AudioName(string track) =>
        track.Length > 0 ? AppText.Get("web.player.audioMenu.triggerWithTrack", ("track", track)) : AppText.Get("web.player.audioMenu.trigger");

    public string AudioToolTip(bool canChoose) =>
        AppText.Get(canChoose ? "web.player.audioMenu.trigger" : "web.player.audioMenu.onlyOneTrack");

    public string SubtitleName(string value, bool isSwitch, bool isOn) =>
        isSwitch ? CaptionSwitchText(isOn) : AppText.Get("web.subtitles.menu.triggerWithValue", ("value", value));

    public string SubtitleTip(bool isSwitch, bool isOn) =>
        isSwitch ? CaptionSwitchText(isOn) : AppText.Get("granary.player.subtitlesTooltip");

    public string SubtitleHeading(bool isLiveChannel) =>
        isLiveChannel ? AppText.Get("web.subtitles.menu.tracksLabel") : AppText.Get("web.subtitles.menu.heading");

    public string MoreSleepText(bool isOn, string timer) => isOn ? timer : AppText.Get("web.player.sleepTimer.trigger");

    // What the compact layout moves into More: in the bar without it, a row of More with it; for a button that needs
    // something, such as chapters, while there is that.
    public Visibility ShowsInRail(bool shown, bool isCompact) => shown && !isCompact ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsInRailWith(bool has, bool shown, bool isCompact) => ShowsInRail(has && shown, isCompact);

    public Visibility ShowsInMore(bool shown, bool isCompact) => shown && isCompact ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsInMoreWith(bool has, bool shown, bool isCompact) => ShowsInMore(has && shown, isCompact);

    public Visibility ShowsMore(PlayerBar bar, bool isCompact, bool canEditMarkers, bool offersReport, bool hasSleepTimer, bool hasAudio,
        bool hasChapters) =>
        offersReport || bar.HasMore(isCompact, canEditMarkers, hasSleepTimer, hasAudio, hasChapters)
            ? Visibility.Visible
            : Visibility.Collapsed;
}
