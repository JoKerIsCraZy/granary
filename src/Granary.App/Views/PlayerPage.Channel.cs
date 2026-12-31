using System.ComponentModel;
using Granary.App.Controls;
using Granary.App.Controls.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.LiveTv;
using Granary.Core.ViewModels.Player;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.System;

namespace Granary.App.Views;

// A Live TV channel in the player, as the web's pages/tv/TVWatch.tsx: what is on it above the seek bar, or above the timeline of a
// live channel, its own buttons at the top right, a cover while there is no picture, and the channel keys. A channel's program
// from the library keeps the title's controls, with the way to live beside its seek bar.
public sealed partial class PlayerPage
{
    // What a skip that leads nowhere right now has. It stays a button: one that went dead would lose the remote's focus.
    private const double DimmedOpacity = 0.42;

    private ChannelWatchViewModel? _followed;
    private FlyoutBase _subtitleFlyout = null!;
    private string _saidOfChannel = "";

    private void InitializeChannel() => _subtitleFlyout = SubtitleButton.Flyout;

    // The channel starts before the page is loaded, and is followed from there on.
    private void FollowChannel()
    {
        if (_followed == ViewModel.Channel || !IsLoaded)
        {
            return;
        }
        StopChannel();
        _followed = ViewModel.Channel;
        if (_followed is { } channel)
        {
            channel.PropertyChanged += OnChannelPropertyChanged;
        }
        ShowChannelList();
        ArrangeHud();
        ShowCaptionSwitch();
        ShowLiveSkips();
        ShowCovered();
        ShowScreenLogo();
    }

    private void StopChannel()
    {
        if (_followed is { } channel)
        {
            channel.PropertyChanged -= OnChannelPropertyChanged;
            _followed = null;
        }
    }

    private void OnChannelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ChannelWatchViewModel.Timeline):
                ShowLiveSkips();
                break;
            case nameof(ChannelWatchViewModel.NowPlaying):
                Say(ViewModel.Channel?.NowPlaying);
                break;
            case nameof(ChannelWatchViewModel.Cover):
                ShowCovered();
                break;
            case nameof(ChannelWatchViewModel.List):
                ShowChannelList();
                break;
            case nameof(ChannelWatchViewModel.ScreenLogo) or nameof(ChannelWatchViewModel.IsScreenLogoUp) or nameof(ChannelWatchViewModel.ScreenLogoStep):
                ShowScreenLogo();
                break;
        }
    }

    // Without a picture the viewer is told what is being waited for, or what went wrong, and lands on the way out of it.
    private void ShowCovered()
    {
        if (ViewModel.Channel?.Cover is not { } cover)
        {
            // The next channel's "Tuning…" is news again.
            _saidOfChannel = "";
            return;
        }
        ShowControls();
        Say(cover.Spoken);
        if (cover.CanRetry && !IsDocked)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                // A viewer going through the channels keeps the focus on the bar's buttons.
                if (IsLoaded && !IsPanelOpen && !HasFocusInControls())
                {
                    ChannelCover.FocusRetry(_lastInputWasKey ? FocusState.Keyboard : FocusState.Programmatic);
                }
            });
        }
    }

    private void FocusCovered(FocusState state)
    {
        if (!ChannelCover.FocusRetry(state))
        {
            ChannelBar.FocusUp(state);
        }
    }

    private void Say(string? text)
    {
        if (!string.IsNullOrEmpty(text) && text != _saidOfChannel)
        {
            _saidOfChannel = text;
            Announcer.Announce(this, text, "channel");
        }
    }

    // Over the picture and nothing else of the player: the channel knows when, the view where.
    private void ShowScreenLogo()
    {
        // The bar's picture is too small for it.
        var channel = IsDocked ? null : ViewModel.Channel;
        ScreenLogo.Show(channel?.ScreenLogo, channel is { IsScreenLogoUp: true }, channel?.ScreenLogoStep ?? default, ViewModel.PictureAspect,
            ViewModel.IsFillingScreen);
    }

    private void ShowLiveSkips()
    {
        var timeline = Hud.IsLive ? ViewModel.Channel?.Timeline : null;
        SkipBackFace.Opacity = timeline is { CanBack: false } ? DimmedOpacity : 1;
        SkipForwardFace.Opacity = timeline is { CanForward: false } ? DimmedOpacity : 1;
    }

    // With one track of captions there is nothing to choose: the button turns them on and off (the web's CaptionControl).
    private void ShowCaptionSwitch() => SubtitleButton.Flyout = ViewModel.IsCaptionSwitch ? null : _subtitleFlyout;

    private void OnSubtitleButtonClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsCaptionSwitch)
        {
            ViewModel.ToggleSubtitles();
        }
    }

    private void OnBehindRequested(LiveTimelineBar sender, double behind)
    {
        if (behind <= 0)
        {
            GoLive();
        }
        else
        {
            ViewModel.Channel?.GoBehind(behind);
        }
    }

    private void OnLiveSkipRequested(LiveTimelineBar sender, bool isForward) => ViewModel.Channel?.Skip(isForward);

    private void OnGoLiveRequested(object? sender, EventArgs e) => GoLive();

    private void GoLive()
    {
        if (ViewModel.Channel is { } channel && channel.GoLiveCommand.CanExecute(null))
        {
            channel.GoLiveCommand.Execute(null);
        }
    }

    // The web's keys on a channel: Page Up and Page Down (a remote's channel keys) for the channels beside, L and End for live, on a
    // live one Left and Right for its skips, and a digit for the list of channels, at that number.
    private bool TakesChannelKey(VirtualKey key, bool isRepeat)
    {
        if (ViewModel.Channel is not { } channel)
        {
            return false;
        }
        switch (key)
        {
            case VirtualKey.PageUp or VirtualKey.PageDown:
                channel.Step(isUp: key == VirtualKey.PageUp, isRepeat);
                return true;
            case VirtualKey.L or VirtualKey.End:
                if (!isRepeat && !ViewModel.IsCovered)
                {
                    GoLive();
                }
                return true;
            case VirtualKey.Left or VirtualKey.Right when ViewModel.IsLiveChannel:
                if (!ViewModel.IsCovered)
                {
                    channel.Skip(isForward: key == VirtualKey.Right);
                }
                return true;
            default:
                return !IsCompact && !isRepeat && ChannelTray.DigitOf(key) is { } digit && channel.OpenListAt(digit);
        }
    }

    /// <summary>The Channel up or Channel down key of a remote, in the bar too; false when no channel plays.</summary>
    public bool StepChannel(bool isUp)
    {
        if (ViewModel.Channel is not { } channel || IsPanelOpen || HasOpenMenu())
        {
            return false;
        }
        ShowControls();
        channel.Step(isUp);
        return true;
    }

    // Instance methods because x:Bind function bindings call them on the page; one per target type.

    public Thickness ExitPadding(bool isNarrow, bool isChannel) => isNarrow && isChannel ? new(0) : new(14, 0, 18, 0);

    public Visibility ShowsExitWord(bool isNarrow, bool isChannel) => Not(isNarrow && isChannel);

    // On the line of Exit.
    public Thickness ChannelBarMargin(bool isTight) => new(0, TitleBarHeight + 4, isTight ? 16 : 32, 0);

    public Visibility ShowsDock(PlayerPhase phase, bool isNextUpScreenShown, bool isCompact, bool isCovered) =>
        isCovered ? Visibility.Collapsed : ShowsTransport(phase, isNextUpScreenShown, isCompact);

    public Visibility ShowsBehind(LiveTimelineView timeline, bool isTight) => Not(!timeline.IsSeekable || isTight);

    // Under a second behind is live itself: no "−0:00".
    public double BehindOpacity(LiveTimelineView timeline) => timeline.IsAtLive || timeline.Behind < 1 ? 0 : 1;

    public Visibility ShowsRemaining(bool isCompact, bool isChannel) => Not(!isCompact || isChannel);

    public bool CanSkip(bool canSeek, bool isLiveChannel) => canSeek || isLiveChannel;

    public Visibility ShowsSubtitleAi(bool isAvailable, bool isChannel) => Not(!isAvailable || isChannel);

    private static string CaptionSwitchText(bool isOn) => AppText.Get(isOn ? "web.tv.live.captions.off" : "web.tv.live.captions.on");
}
