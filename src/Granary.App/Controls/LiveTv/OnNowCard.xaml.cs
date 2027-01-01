using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv;

/// <summary>One channel of On Now as a card; the button it sits in is what a click and the arrow keys reach.</summary>
public sealed partial class OnNowCard : UserControl, ITvCard
{
    public static readonly DependencyProperty CardProperty =
        DependencyProperty.Register(nameof(Card), typeof(OnNowCardViewModel), typeof(OnNowCard), new PropertyMetadata(null));

    // A card this narrow leaves the word off its Details button (the web's @max-[16rem]); the button takes at most this much.
    private const double NarrowWidth = 256;
    private const double DetailsShare = 0.45;

    private const double UnplayableOpacity = 0.4;

    // The play mark under the pointer.
    private const float HoverScale = 1.1f;

    private static readonly Brush QuietDisc = TvLook.Solid(Windows.UI.Color.FromArgb(0x99, 0, 0, 0));
    private static readonly Brush Ink = TvLook.Solid(Windows.UI.Color.FromArgb(0xFF, 0, 0, 0));

    private ButtonBase? _host;
    private bool _isHovered;

    public OnNowCard()
    {
        InitializeComponent();
        ShowPlay();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        // Its details open another page under the pointer, so the card never hears it leave.
        _ = new PageShows(this, shows =>
        {
            if (!shows)
            {
                _isHovered = false;
                ShowPlay();
            }
        });
    }

    public OnNowCardViewModel? Card
    {
        get => (OnNowCardViewModel?)GetValue(CardProperty);
        set => SetValue(CardProperty, value);
    }

    /// <summary>Keeps the room of a search's chip: a list that is a search's has cards with one.</summary>
    public bool ReservesMatch
    {
        get => MatchRoom.Visibility == Visibility.Visible;
        set => MatchRoom.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    bool ITvCard.ShowMenuFromKey() => OnNowMenu.Show(this, Card, new FlyoutShowOptions());

    bool ITvCard.WatchFromKey() => OnNowMenu.Watch(Card);

    // By the width it is measured at (AGENTS.md, "Items of an ItemsRepeater").
    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            DetailsWord.Visibility = availableSize.Width <= NarrowWidth ? Visibility.Collapsed : Visibility.Visible;
            DetailsButton.MaxWidth = availableSize.Width * DetailsShare;
        }
        return base.MeasureOverride(availableSize);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ForgetHost();
        _host = HostButton();
        if (_host is not null)
        {
            _host.GotFocus += OnHostFocusChanged;
            _host.LostFocus += OnHostFocusChanged;
        }
        ShowPlay();
    }

    // WinUI can raise Unloaded while the card is still in the tree (DetailExtraCard): such an Unloaded changes nothing.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            ForgetHost();
            _isHovered = false;
            ShowPlay();
        }
    }

    private void ForgetHost()
    {
        if (_host is not null)
        {
            _host.GotFocus -= OnHostFocusChanged;
            _host.LostFocus -= OnHostFocusChanged;
            _host = null;
        }
    }

    // The button around the card, which takes the focus.
    private ButtonBase? HostButton()
    {
        var parent = VisualTreeHelper.GetParent(this);
        for (int depth = 0; parent is not null && depth < 3; depth++, parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is ButtonBase button)
            {
                return button;
            }
        }
        return null;
    }

    private void OnHostFocusChanged(object sender, RoutedEventArgs e) => ShowPlay();

    private void OnPicturePointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isHovered = true;
        ShowPlay();
    }

    private void OnPicturePointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isHovered = false;
        ShowPlay();
    }

    // White under the pointer and with the keyboard on the card; it grows under the pointer alone, as the web's.
    private void ShowPlay()
    {
        bool isLit = _isHovered || _host?.FocusState == FocusState.Keyboard;
        PlayDisc.Background = isLit ? TvLook.White : QuietDisc;
        PlayMark.Foreground = isLit ? Ink : TvLook.White;
        PlayDisc.Scale = _isHovered ? new(HoverScale, HoverScale, 1) : new(1);
    }

    private void OnContextRequested(UIElement sender, ContextRequestedEventArgs args) => OnNowMenu.Show(this, Card, args);

    public double PictureOpacity(bool isUnplayable) => isUnplayable ? UnplayableOpacity : 1;

    /// <summary>Only a channel with nothing on has something to say here; every other card says by itself what it is.</summary>
    public string? Hint(bool isWaiting, string hint) => isWaiting ? hint : null;

    // No chip of a program that has just ended, nor of one nobody lists: neither has a time left to say.
    public Visibility HasChip(bool isUnplayable, OnNowText text) => Chip(isUnplayable, text).Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string Chip(bool isUnplayable, OnNowText text) => isUnplayable ? AppText.Get("web.tv.live.unplayable")
        : text.IsOffAir ? AppText.Get("web.tv.onNow.offAir") : text.TimeLeft;

    public string Star(bool isFavorite) => OnNowMenu.StarGlyph(isFavorite);

    public Brush StarBrush(bool isFavorite) => isFavorite ? (Brush)Application.Current.Resources["SiloWarningBrush"] : TvLook.White;

    public Brush Accent(TvChannelLook channel) => TvLook.Accent(channel.Color);

    public double HeadingSize(bool isUnlisted) => isUnlisted ? 14 : 16;

    public Brush HeadingBrush(bool isUnlisted, bool isUnplayable) =>
        (Brush)Application.Current.Resources[isUnlisted || isUnplayable ? "SiloMutedBrush" : "SiloForegroundBrush"];

    // A line without words keeps its height.
    public string OrBlank(string text) => text.Length > 0 ? text : "\u00A0";
}
