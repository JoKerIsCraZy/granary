using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv;

/// <summary>One channel of On Now as a line of a list; the button it sits in is what a click and the arrow keys reach.</summary>
public sealed partial class OnNowRow : UserControl, ITvCard
{
    public static readonly DependencyProperty CardProperty =
        DependencyProperty.Register(nameof(Card), typeof(OnNowCardViewModel), typeof(OnNowRow), new PropertyMetadata(null));

    // The web's breakpoints: the time column from 50rem of the list's width, what follows from its xl window, and the channel's
    // wider column from its lg one.
    private const double TimeColumnFrom = 800;
    private const double NextColumnFrom = 1280;
    // The other columns and the gaps take 944 of it: from here on the program keeps a readable part.
    private const double NextColumnRowFrom = 1120;
    private const double WideChannelFrom = 1024;
    private const double ChannelWidth = 240;
    private const double WideChannelWidth = 256;

    // Five figures of the number's 14 px bold.
    private const double NumberWidth = 44;

    private const double UnplayablePicture = 0.4;
    private const double UnplayableBadge = 0.5;

    public OnNowRow() => InitializeComponent();

    public OnNowCardViewModel? Card
    {
        get => (OnNowCardViewModel?)GetValue(CardProperty);
        set => SetValue(CardProperty, value);
    }

    /// <summary>The list has numbered channels: a channel without a number keeps the number's place empty.</summary>
    public bool KeepsNumberPlace
    {
        set => NumberColumn.MinWidth = value ? NumberWidth : 0;
    }

    bool ITvCard.ShowMenuFromKey() => OnNowMenu.Show(this, Card, new FlyoutShowOptions());

    bool ITvCard.WatchFromKey() => OnNowMenu.Watch(Card);

    // By the width it is measured at (AGENTS.md, "Items of an ItemsRepeater").
    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            double window = XamlRoot?.Size.Width ?? 0;
            bool hasTime = availableSize.Width >= TimeColumnFrom;
            ChannelColumn.Width = window >= WideChannelFrom ? WideChannelWidth : ChannelWidth;
            TimeColumn.Visibility = hasTime ? Visibility.Visible : Visibility.Collapsed;
            NextColumn.Visibility = window >= NextColumnFrom && availableSize.Width >= NextColumnRowFrom ? Visibility.Visible : Visibility.Collapsed;
            NarrowLeft.Visibility = NarrowBar.Visibility = hasTime ? Visibility.Collapsed : Visibility.Visible;
        }
        return base.MeasureOverride(availableSize);
    }

    private void OnContextRequested(UIElement sender, ContextRequestedEventArgs args) => OnNowMenu.Show(this, Card, args);

    public double PictureOpacity(bool isUnplayable) => isUnplayable ? UnplayablePicture : 1;

    public double BadgeOpacity(bool isUnplayable) => isUnplayable ? UnplayableBadge : 1;

    public string Star(bool isFavorite) => OnNowMenu.StarGlyph(isFavorite);

    // A channel with nothing on now waits for its next program.
    public string WatchGlyph(bool plays) => plays ? "\uF5B0" : "\uE823";

    public Brush StarBrush(bool isFavorite) => isFavorite ? (Brush)Application.Current.Resources["SiloWarningBrush"] : TvLook.SecondaryInk;

    public Brush Accent(TvChannelLook channel) => TvLook.Accent(channel.Color);

    public Brush HeadingBrush(bool isUnlisted, bool isUnplayable) =>
        (Brush)Application.Current.Resources[isUnlisted || isUnplayable ? "SiloMutedBrush" : "SiloForegroundBrush"];
}
