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

    public OnNowCard() => InitializeComponent();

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

    private void OnContextRequested(UIElement sender, ContextRequestedEventArgs args) => OnNowMenu.Show(this, Card, args);

    public double PictureOpacity(bool isUnplayable) => isUnplayable ? UnplayableOpacity : 1;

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
