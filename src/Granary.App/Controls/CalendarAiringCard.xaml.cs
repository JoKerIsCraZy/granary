using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

public sealed partial class CalendarAiringCard : UserControl
{
    public static readonly DependencyProperty AiringProperty =
        DependencyProperty.Register(nameof(Airing), typeof(CalendarAiring), typeof(CalendarAiringCard), new PropertyMetadata(null, OnAiringChanged));

    public static readonly DependencyProperty CardsInColumnProperty =
        DependencyProperty.Register(nameof(CardsInColumn), typeof(int), typeof(CalendarAiringCard), new PropertyMetadata(0, OnCardsInColumnChanged));

    // A width change of more than this part decodes the poster again (a window resized past a few pixels).
    private const double RedecodeChange = 0.1;

    // The badge's room: the still's width less its 6 px margins, and less the 20 px check and a gap while it shows.
    private const double BadgeMargins = 12;
    private const double CheckRoom = 26;

    // The gap between the still and the lines under it, the card's RowSpacing.
    private const double CaptionGap = 8;

    private static readonly Brush Shade = new SolidColorBrush(Windows.UI.Color.FromArgb(0xCC, 0x0E, 0x0E, 0x10));
    private static readonly Brush PlainRing = new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0xE8, 0xE8, 0xEC));
    private static readonly Brush Transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    // Cancelled when the container is recycled for another airing, so the old poster stays out, and when the card leaves the
    // tree before its poster is in. Null while no poster is loading or in.
    private CancellationTokenSource? _artwork;

    // The scroller of the day's column, watched while the card may show its whole poster: its height says whether that fits.
    private ScrollViewer? _column;
    private double _width;
    private double _decodedWidth;
    private bool _loadQueued;
    private bool _opened;

    public CalendarAiringCard()
    {
        InitializeComponent();
        AutomationProperties.SetName(WatchedIcon, AppText.Get("web.item.card.watched"));
    }

    public CalendarAiring? Airing
    {
        get => (CalendarAiring?)GetValue(AiringProperty);
        set => SetValue(AiringProperty, value);
    }

    /// <summary>
    /// How many cards the day's column has, which the week grid says: the still is the whole 2:3 poster while that many
    /// posters fit the column, so a day shows all its covers or none. 0, as the narrow list leaves it, keeps the 16:9 still.
    /// </summary>
    public int CardsInColumn
    {
        get => (int)GetValue(CardsInColumnProperty);
        set => SetValue(CardsInColumnProperty, value);
    }

    private static void OnAiringChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((CalendarAiringCard)sender).Show((CalendarAiring?)e.NewValue);

    private static void OnCardsInColumnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((CalendarAiringCard)sender).InvalidateMeasure();

    // Every part is set for every airing, here rather than by x:Bind functions: containers are recycled.
    private void Show(CalendarAiring? airing)
    {
        StopArtwork();
        ArtImage.Source = null;
        _opened = false;
        _decodedWidth = 0;
        BlurImage.Source = Thumbhashes.Get(airing?.ImageThumbhash);
        TitleText.Text = airing?.Title ?? "";
        // A card without a code keeps the code's line, so cards laid out at the first one's height never cut a later code off.
        CodeText.Text = airing?.HasCode == true ? airing.Code : " ";
        TimeText.Text = airing?.Time ?? "";
        TimeChip.Visibility = Visible(airing?.HasTime == true);
        WatchedMark.Visibility = Visible(airing?.IsWatched == true);
        ShowBadge(airing);
        FitBadge();
        QueueArtwork();
    }

    // As the mockup the user chose: PREMIERE in the accent with its label colour, FINALE outlined in the accent, the others
    // outlined in the text colour, both over a dark shade. The brushes carry the server's accent (AccentPainter).
    private void ShowBadge(CalendarAiring? airing)
    {
        BadgeBox.Visibility = Visible(airing?.HasBadge == true);
        BadgeText.Text = airing?.Badge ?? "";
        var kind = airing?.BadgeKind ?? CalendarBadgeKind.None;
        BadgeBox.Background = kind == CalendarBadgeKind.Premiere ? Resource("SiloPrimaryBrush") : Shade;
        BadgeBox.BorderBrush = kind switch
        {
            CalendarBadgeKind.Premiere => Transparent,
            CalendarBadgeKind.Finale => Resource("SiloPrimaryBrush"),
            _ => PlainRing,
        };
        BadgeText.Foreground = kind switch
        {
            CalendarBadgeKind.Premiere => Resource("SiloOnPrimaryBrush"),
            CalendarBadgeKind.Finale => Resource("SiloPrimaryBrush"),
            _ => Resource("SiloForegroundBrush"),
        };
    }

    // The still's height follows the width the card is measured at, as MediaCardView sizes it: from the measure, never after
    // arrange, or a column's repeater would not settle (AGENTS.md, "Items of an ItemsRepeater").
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = availableSize.Width;
        if (!double.IsFinite(width) || width <= 0)
        {
            return base.MeasureOverride(availableSize);
        }
        if (width != _width)
        {
            _width = width;
            FitBadge();
            QueueArtwork();
        }
        int cards = CardsInColumn;
        if (cards <= 0)
        {
            WatchColumn(null);
        }
        Still.Height = cards > 0 && PostersFit(width, cards) ? width * 3 / 2 : width * 9 / 16;
        return base.MeasureOverride(availableSize);
    }

    // Posters higher than their column would be cut again, by the column's scrolling: then every card of the day keeps
    // the 16:9 still. Each card reckons with the same numbers (the cards are as wide and their captions as high as one
    // another), so a day's cards agree. The height is the column's scroller's, which the cards in it do not change, so the
    // answer settles (a card's own arranged size would not do: AGENTS.md, "Items of an ItemsRepeater"). Until the column
    // is laid out a single poster is taken to fit, and several are not.
    private bool PostersFit(double width, int cards)
    {
        WatchColumn(FindColumn());
        if (_column is null || _column.ActualHeight <= 0)
        {
            return cards == 1;
        }
        Caption.Measure(new Size(width, double.PositiveInfinity));
        var around = (_column.Content as FrameworkElement)?.Margin ?? new Thickness(0);
        double room = _column.ActualHeight - around.Top - around.Bottom;
        double card = (width * 3 / 2) + CaptionGap + Caption.DesiredSize.Height;
        double between = ((_column.Content as ItemsRepeater)?.Layout as StackLayout)?.Spacing ?? 0;
        return (cards * card) + ((cards - 1) * between) <= room;
    }

    private ScrollViewer? FindColumn()
    {
        for (var parent = VisualTreeHelper.GetParent(this); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is ScrollViewer scroller)
            {
                return scroller;
            }
        }
        return null;
    }

    // Looked up at every measure: a recycled card can come back in another day's column.
    private void WatchColumn(ScrollViewer? column)
    {
        if (ReferenceEquals(column, _column))
        {
            return;
        }
        if (_column is not null)
        {
            _column.SizeChanged -= OnColumnSizeChanged;
        }
        _column = column;
        if (_column is not null)
        {
            _column.SizeChanged += OnColumnSizeChanged;
        }
    }

    private void OnColumnSizeChanged(object sender, SizeChangedEventArgs e) => InvalidateMeasure();

    // A narrow column cuts a long badge ("NEW SEASON") short rather than run it under the check.
    private void FitBadge()
    {
        if (_width > 0)
        {
            BadgeBox.MaxWidth = Math.Max(0, _width - BadgeMargins - (Airing?.IsWatched == true ? CheckRoom : 0));
        }
    }

    // Loaded once the card has its width, after the layout pass: a source set while measuring would start another one.
    private void QueueArtwork()
    {
        if (_loadQueued || _width <= 0 || Airing?.ImageUrl is null)
        {
            return;
        }
        if (_decodedWidth > 0 && Math.Abs(_width - _decodedWidth) <= _decodedWidth * RedecodeChange)
        {
            return;
        }
        _loadQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _loadQueued = false;
            LoadArtwork();
        });
    }

    // The poster decoded as wide as the card shows it: its middle fills the 16:9 still, all of it the 2:3 one.
    private void LoadArtwork()
    {
        if (Airing?.ImageUrl is not { } url || _width <= 0 || !IsLoaded)
        {
            return;
        }
        StopArtwork();
        _artwork = new CancellationTokenSource();
        _opened = false;
        _decodedWidth = _width;
        ArtImage.Source = Artwork.Load(url, (int)Math.Ceiling(_width), _artwork.Token);
    }

    private void StopArtwork()
    {
        _artwork?.Cancel();
        _artwork = null;
    }

    private void OnImageOpened(object sender, RoutedEventArgs e) => _opened = true;

    // An expired or broken poster leaves the blur, or the plain still, in place.
    private void OnImageFailed(object sender, ExceptionRoutedEventArgs e) => ArtImage.Source = null;

    // Back in the tree with its poster stopped on the way: it loads again.
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ArtImage.Source is null)
        {
            _decodedWidth = 0;
            QueueArtwork();
        }
        // The column was let go of on the way out: the next measure finds it again.
        if (CardsInColumn > 0)
        {
            InvalidateMeasure();
        }
    }

    // A poster on its way when the card leaves the tree (the page left) stops loading; one that is in stays, so Back to the
    // cached page shows it at once.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // WinUI can raise Unloaded while the card is still in the tree (DetailExtraCard): such an Unloaded changes nothing.
        if (IsLoaded)
        {
            return;
        }
        WatchColumn(null);
        if (_artwork is not null && !_opened)
        {
            StopArtwork();
            ArtImage.Source = null;
        }
    }

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];

    private static Visibility Visible(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
}
