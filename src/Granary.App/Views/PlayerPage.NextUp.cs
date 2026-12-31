using System.Numerics;
using Granary.App.Controls;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Views;

// The Playing Next screen (docs/ui-design.md, Player): the video moves to the left of what comes next, or into the top left
// corner of a narrow player, above the screen, and fades out once the episode has ended (PlayingNextLayout).
public sealed partial class PlayerPage
{
    public static readonly DependencyProperty NextUpLayoutProperty = DependencyProperty.Register(nameof(NextUpLayout), typeof(PlayingNextLayout),
        typeof(PlayerPage), new PropertyMetadata(PlayingNextLayout.For(0, 0)));

    // The large video's distance from the left edge.
    private const double MiniPlayerStart = 48;

    private static readonly SolidColorBrush MiniPlayerEdge = new(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));

    // An unwatched episode's still the profile hides: the web's scale-110 over its blur.
    private const float HiddenStillScale = 1.1f;

    // The blur of a hidden still on its way; another still, or a shown one, drops it.
    private CancellationTokenSource? _hiddenStill;
    // The still and whether it is blurred change together: they are shown once, after both, and not again while the same.
    private bool _stillQueued;
    private (Uri? Url, bool Hidden) _stillShown;

    /// <summary>Where things stand on the Playing Next screen at the player's size.</summary>
    public PlayingNextLayout NextUpLayout
    {
        get => (PlayingNextLayout)GetValue(NextUpLayoutProperty);
        private set => SetValue(NextUpLayoutProperty, value);
    }

    // The screen is not for the mini view nor the bar: there the picture stays as it is, and the countdown runs on behind it.
    private bool ShowsNextUpScreen => ViewModel.IsNextUpScreenShown && !IsCompact;

    private void ShowNextUpScreen()
    {
        MeasureNextUp();
        PlaceVideoFrame();
        ShowCornerButton();
        if (ShowsNextUpScreen)
        {
            FocusNextUpAction();
        }
        else
        {
            KeepFocusInPage();
        }
        FadeMiniPlayer();
    }

    // A shuffle can finish or find a new pick while its prompt is still open. Enter follows the action now shown.
    private void FocusNextUpAction() => DispatcherQueue.TryEnqueue(() =>
    {
        if (IsLoaded && ShowsNextUpScreen)
        {
            (ViewModel.HasNextItem ? (Control)PlayNowButton : FinishedBackButton).Focus(FocusState.Programmatic);
        }
    });

    private void FadeMiniPlayer() =>
        VideoFrame.Opacity = ShowsNextUpScreen && ViewModel.Phase == PlayerPhase.Ended ? 0 : 1;

    // The window whose scale the still's width follows while the page shows.
    private XamlRoot? _stillRoot;

    // The server sends the next episode's still as wide as the screen can draw it, in device pixels at the window's scale.
    private void TellNextUpStillWidth(XamlRoot? root) => ViewModel.NextUpStillWidth = PlayingNextLayout.WidestColumn * (root?.RasterizationScale ?? 1);

    // The page shows: the still's width follows the window, also onto a display of another scale (for the next title's read).
    private void FollowNextUpStillWidth()
    {
        _stillRoot = XamlRoot;
        TellNextUpStillWidth(_stillRoot);
        if (_stillRoot is not null)
        {
            _stillRoot.Changed += OnXamlRootChangedForStill;
        }
    }

    private void StopNextUpStillWidth()
    {
        if (_stillRoot is not null)
        {
            _stillRoot.Changed -= OnXamlRootChangedForStill;
            _stillRoot = null;
        }
    }

    private void OnXamlRootChangedForStill(XamlRoot sender, XamlRootChangedEventArgs e) => TellNextUpStillWidth(sender);

    // The player's size changed: the screen, if it shows, and the video on it follow.
    private void ArrangeNextUp()
    {
        if (ShowsNextUpScreen)
        {
            MeasureNextUp();
            PlaceVideoFrame();
        }
    }

    private void MeasureNextUp()
    {
        if (ShowsNextUpScreen && ActualWidth > 0)
        {
            NextUpLayout = PlayingNextLayout.For(ActualWidth, ActualHeight);
        }
    }

    // The video, and over it the button that returns to it.
    private void PlaceMiniPlayer()
    {
        var layout = NextUpLayout;
        foreach (var element in new FrameworkElement[] { VideoFrame, MiniPlayerButton })
        {
            element.Width = layout.VideoWidth;
            element.Height = layout.VideoWidth * 9 / 16;
            element.HorizontalAlignment = HorizontalAlignment.Left;
            element.VerticalAlignment = layout.IsBeside ? VerticalAlignment.Center : VerticalAlignment.Top;
            element.Margin = layout.IsBeside ? new Thickness(MiniPlayerStart, 0, 0, 0) : CornerInset(24);
        }
    }

    // A hidden still grows about its middle.
    private void OnNextUpStillSizeChanged(object sender, SizeChangedEventArgs e) =>
        NextUpStillImage.CenterPoint = new Vector3((float)(e.NewSize.Width / 2), (float)(e.NewSize.Height / 2), 0);

    // Said once as the countdown starts: a reader has no use for every second of it.
    private void AnnounceNextUpCountdown() => Announcer.Announce(this, ViewModel.NextUpCountdownText, "NextUpCountdown");

    // The background is the web's: the still blurred and darkened, also for an episode not started. The still itself is blurred
    // for such an episode while the profile hides them (PlayerViewModel.NextUpBlursStill), never shown sharp first.
    private void QueueNextUpStill()
    {
        if (!_stillQueued)
        {
            _stillQueued = true;
            DispatcherQueue.TryEnqueue(() =>
            {
                _stillQueued = false;
                ShowNextUpStill();
            });
        }
    }

    // The page left: a blur on its way is dropped, and the still shown again when it comes back.
    private void StopNextUpStill()
    {
        _hiddenStill?.Cancel();
        _hiddenStill?.Dispose();
        _hiddenStill = null;
        _stillShown = default;
    }

    private void ShowNextUpStill()
    {
        NextUpNoPreview.Visibility = ViewModel.NextUpStill is null ? Visibility.Visible : Visibility.Collapsed;
        bool hidden = ViewModel.NextUpBlursStill && ViewModel.NextUpStill is not null;
        if ((ViewModel.NextUpStill, hidden) == _stillShown)
        {
            return;
        }
        _stillShown = (ViewModel.NextUpStill, hidden);
        _hiddenStill?.Cancel();
        _hiddenStill?.Dispose();
        _hiddenStill = null;
        NextUpBackdrop.Source = Artwork.Load(ViewModel.NextUpStill, 48);
        NextUpStillImage.Scale = hidden ? new Vector3(HiddenStillScale, HiddenStillScale, 1) : Vector3.One;
        if (hidden)
        {
            NextUpStillImage.Source = null;
            _hiddenStill = new CancellationTokenSource();
            _ = ShowHiddenStillAsync(ViewModel.NextUpStill!, _hiddenStill.Token);
            return;
        }
        // At the widest the column gets, so it stays sharp in a window made larger.
        NextUpStillImage.Source = Artwork.Load(ViewModel.NextUpStill, (int)PlayingNextLayout.WidestColumn);
    }

    // As wide as the column at this size; the widest there is until the page has one.
    private int StillWidth => NextUpLayout.ColumnWidth > 0 ? (int)Math.Ceiling(NextUpLayout.ColumnWidth) : (int)PlayingNextLayout.WidestColumn;

    private async Task ShowHiddenStillAsync(Uri url, CancellationToken cancellationToken)
    {
        var picture = await SpoilerArtwork.LoadAsync(url, StillWidth, cancellationToken);
        if (!cancellationToken.IsCancellationRequested && picture is not null)
        {
            NextUpStillImage.Source = picture;
        }
    }

    // Instance methods because x:Bind function bindings call them on the page.
    // The ring's dash is its circumference (2π·20 px) in stroke widths of 3 px; the offset hides what has run out.
    public double RingOffset(double left) => (1 - left) * 41.89;

    public Thickness NextUpColumnMargin(PlayingNextLayout layout) => new(layout.ColumnStart, 0, layout.ColumnEnd, 0);

    // Beside the video the column reads from its left edge, in the middle of the player from its middle.
    public HorizontalAlignment NextUpSide(bool isBeside) => isBeside ? HorizontalAlignment.Left : HorizontalAlignment.Center;

    public TextAlignment NextUpTextSide(bool isBeside) => isBeside ? TextAlignment.Left : TextAlignment.Center;

    public bool NextUpCentres(bool isBeside) => !isBeside;

    public Visibility ShowsBoth(string first, string second) => first.Length > 0 && second.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility HasCards(IReadOnlyList<MediaCard> cards) => cards.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    // A corner's distance, and below the title bar's strip: the drag area in a window, Exit full screen's in full screen.
    public Thickness CornerInset(double inset) => new(inset, TitleBarHeight + 8, inset, 0);

    public Visibility ShowsMiniPlayer(bool isScreenShown, PlayerPhase phase, bool isCompact) =>
        isScreenShown && phase != PlayerPhase.Ended && !isCompact ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;
}
