using System.Windows.Input;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// A titled row of cards, as wide as the web's for the profile's poster size at the window's breakpoint.
/// <see cref="CardInvokedCommand"/> gets the <see cref="MediaCard"/>; "Explore all" shows only when
/// <see cref="ExploreAllCommand"/> is set. The cards' artwork is prefetched, so scrolling the row shows images at once. Among
/// an episode's More Episodes stand the places of its season's missing and upcoming episodes
/// (<see cref="DetailEpisodePlaceholder"/>), as wide as its cards and passed by the keyboard.
/// </summary>
public sealed partial class MediaRow : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(MediaRow), new PropertyMetadata(""));

    public static readonly DependencyProperty NoteProperty =
        DependencyProperty.Register(nameof(Note), typeof(string), typeof(MediaRow),
            new PropertyMetadata("", (sender, e) => ((MediaRow)sender).NoteText.Visibility =
                string.IsNullOrEmpty(e.NewValue as string) ? Visibility.Collapsed : Visibility.Visible));

    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(nameof(ItemsSource), typeof(object), typeof(MediaRow),
            new PropertyMetadata(null, (sender, _) => ((MediaRow)sender).OnItemsChanged()));

    public static readonly DependencyProperty CardInvokedCommandProperty =
        DependencyProperty.Register(nameof(CardInvokedCommand), typeof(ICommand), typeof(MediaRow), new PropertyMetadata(null));

    public static readonly DependencyProperty TitleStyleProperty =
        DependencyProperty.Register(nameof(TitleStyle), typeof(Style), typeof(MediaRow),
            new PropertyMetadata(null, (sender, e) => ((MediaRow)sender).TitleText.Style = e.NewValue as Style ?? (Style)Application.Current.Resources["SiloRowTitleTextStyle"]));

    public static readonly DependencyProperty ExploreAllCommandProperty =
        DependencyProperty.Register(nameof(ExploreAllCommand), typeof(ICommand), typeof(MediaRow),
            new PropertyMetadata(null, (sender, _) => ((MediaRow)sender).ApplyExploreAll()));

    public static readonly DependencyProperty CardPointedCommandProperty =
        DependencyProperty.Register(nameof(CardPointedCommand), typeof(ICommand), typeof(MediaRow), new PropertyMetadata(null));

    public static readonly DependencyProperty CardRemoveCommandProperty =
        DependencyProperty.Register(nameof(CardRemoveCommand), typeof(ICommand), typeof(MediaRow), new PropertyMetadata(null));

    public static readonly DependencyProperty CardRemoveLabelProperty =
        DependencyProperty.Register(nameof(CardRemoveLabel), typeof(string), typeof(MediaRow), new PropertyMetadata(""));

    /// <summary>How far the row reaches past its own edges to the window's (RowBleed); the page's gutter.</summary>
    public static readonly DependencyProperty BleedProperty =
        DependencyProperty.Register(nameof(Bleed), typeof(double), typeof(MediaRow), new PropertyMetadata(RowBleed.PageGutter, (sender, _) => ((MediaRow)sender).ApplyBleed()));

    private readonly CardArtworkPrefetch _prefetch = new();
    private readonly CardLook _look;
    private bool _isPointerInside;

    public MediaRow()
    {
        InitializeComponent();
        _look = new CardLook(this);
        ApplyBleed();
        Loaded += (_, _) =>
        {
            FollowItems();
            // The row's cards wait for it and for the page to stop before their artwork shows.
            ScrollMotion.Follow(Scroller);
            if (PageScroller() is { } page)
            {
                ScrollMotion.Follow(page);
            }
            FollowLayout(loaded: true);
        };
        Unloaded += (_, _) =>
        {
            _prefetch.Follow(null);
            FollowLayout(loaded: false);
        };
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>A few quiet words after the title, such as "Not in your library"; empty for none.</summary>
    public string Note
    {
        get => (string)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    /// <summary>How far the row reaches past its own edges to the window's: the gutter of the page it is on.</summary>
    public double Bleed
    {
        get => (double)GetValue(BleedProperty);
        set => SetValue(BleedProperty, value);
    }

    /// <summary>The title's text style; the row title's (20 px semibold) when none is set.</summary>
    public Style? TitleStyle
    {
        get => (Style?)GetValue(TitleStyleProperty);
        set => SetValue(TitleStyleProperty, value);
    }

    /// <summary>The cards: any enumerable of <see cref="MediaCard"/>, with <see cref="DetailEpisodePlaceholder"/> places among them.</summary>
    public object? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public ICommand? CardInvokedCommand
    {
        get => (ICommand?)GetValue(CardInvokedCommandProperty);
        set => SetValue(CardInvokedCommandProperty, value);
    }

    public ICommand? ExploreAllCommand
    {
        get => (ICommand?)GetValue(ExploreAllCommandProperty);
        set => SetValue(ExploreAllCommandProperty, value);
    }

    /// <summary>Gets the <see cref="MediaCard"/> the pointer or the keyboard came to (Home's hero follows it); null for none.</summary>
    public ICommand? CardPointedCommand
    {
        get => (ICommand?)GetValue(CardPointedCommandProperty);
        set => SetValue(CardPointedCommandProperty, value);
    }

    /// <summary>Takes a card (the parameter) off the row, for Continue Watching and Next Up; the cards' menus offer it.</summary>
    public ICommand? CardRemoveCommand
    {
        get => (ICommand?)GetValue(CardRemoveCommandProperty);
        set => SetValue(CardRemoveCommandProperty, value);
    }

    /// <summary>The menu entry for <see cref="CardRemoveCommand"/>: "Remove from Continue Watching".</summary>
    public string CardRemoveLabel
    {
        get => (string)GetValue(CardRemoveLabelProperty);
        set => SetValue(CardRemoveLabelProperty, value);
    }

    // Explore all and the title's link show only while the row opens something. Set here, not by x:Bind functions: those
    // are skipped when their argument is null, and a repeater hands a row on to another that may have no Explore all.
    private void ApplyExploreAll()
    {
        bool explores = ExploreAllCommand is not null;
        ExploreAllLink.Visibility = explores ? Visibility.Visible : Visibility.Collapsed;
        TitleLink.IsHitTestVisible = explores;
        if (!explores)
        {
            TitleText.ClearValue(TextBlock.ForegroundProperty);
        }
    }

    // The accent under the pointer, as the web's title link (hover:text-primary); the style's colour again once it leaves.
    private void OnTitlePointerEntered(object sender, PointerRoutedEventArgs e) =>
        TitleText.Foreground = (Brush)Application.Current.Resources["SiloPrimaryBrush"];

    private void OnTitlePointerExited(object sender, PointerRoutedEventArgs e) => TitleText.ClearValue(TextBlock.ForegroundProperty);

    // Instance helpers because x:Bind function bindings call them.
    public string ExploreAllName(string title) => AppText.Get("web.catalog.carousel.exploreAllLabel", ("title", title));

    /// <summary>The web's "Explore all", in capitals as Granary's row shows it.</summary>
    public string ExploreAllText => AppText.Upper(AppText.Get("web.catalog.carousel.exploreAll"));

    public Visibility HasText(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    private void ApplyBleed() => RowBleed.Apply(Bleed, Track, Scroller, Items, PreviousButton, NextButton);

    // The profile's choice and the window's breakpoint, taken before the cards are laid out in them.
    protected override Size MeasureOverride(Size availableSize)
    {
        if (_look.Update())
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(Items); i++)
            {
                switch (VisualTreeHelper.GetChild(Items, i))
                {
                    case Button { Content: MediaCardView view } button:
                        ShowLook(button, view, view.Card?.Shape ?? MediaCardShape.Poster);
                        break;
                    case Grid { Children: [DetailEpisodePlaceholderCard] } place:
                        ShowPlaceLook(place);
                        break;
                }
            }
        }
        return base.MeasureOverride(availableSize);
    }

    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is Button { Content: MediaCardView view } button)
        {
            var shape = sender.ItemsSourceView?.GetAt(args.Index) is MediaCard card ? card.Shape : MediaCardShape.Poster;
            ShowLook(button, view, shape);
            view.IsParked = false;
        }
        else if (args.Element is Grid { Children: [DetailEpisodePlaceholderCard] } place)
        {
            ShowPlaceLook(place);
        }
    }

    // A card scrolled away waits in the repeater, still in the tree, for its next title.
    private void OnElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is Button { Content: MediaCardView view })
        {
            view.IsParked = true;
        }
    }

    // The web's card width for the shape (carouselCardWidthPx), and the caption.
    private void ShowLook(Button button, MediaCardView view, MediaCardShape shape)
    {
        button.Width = _look.Presentation.RowCardWidth(shape, _look.Breakpoint);
        view.Caption = _look.Presentation.Caption;
    }

    // A place is as wide as the episode cards around it, which centring and paging the row count on (RowBleed).
    private void ShowPlaceLook(Grid place) => place.Width = _look.Presentation.RowCardWidth(MediaCardShape.Landscape, _look.Breakpoint);

    private ScrollViewer? PageScroller()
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

    private void OnItemsChanged()
    {
        FindCurrent();
        FollowItems();
    }

    private void FollowItems()
    {
        if (IsLoaded)
        {
            _prefetch.Follow(ItemsSource);
        }
    }

    private void OnCardClick(object sender, RoutedEventArgs e)
    {
        // The card comes from the button's content: x:Bind templates in an ItemsRepeater set no DataContext.
        // A click that ends a press on an episode card's title line opens the series instead (MediaCardView.TryOpenHeading).
        if (sender is Button { Content: MediaCardView { Card: { } card } view })
        {
            CardClick.Run(card, view.TryOpenHeading(), CardInvokedCommand);
        }
    }

    // Each card's own: a card's PointerEntered does not reach the row (it does not bubble), and a row without
    // CardPointedCommand does nothing more than the check.
    private void OnCardPointerEntered(object sender, PointerRoutedEventArgs e) => TellPointed(sender);

    private void OnCardGotFocus(object sender, RoutedEventArgs e) => TellPointed(sender);

    private void TellPointed(object sender)
    {
        if (CardPointedCommand is { } command && sender is Button { Content: MediaCardView { Card: { } card } } && command.CanExecute(card))
        {
            command.Execute(card);
        }
    }

    private void OnPreviousClick(object sender, RoutedEventArgs e) => ScrollBy(-1);

    private void OnNextClick(object sender, RoutedEventArgs e) => ScrollBy(1);

    private void ScrollBy(int direction) => RowBleed.Page(Scroller, Items, Bleed, direction);

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isPointerInside = e.Pointer.PointerDeviceType == PointerDeviceType.Mouse;
        UpdateArrows();
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isPointerInside = false;
        UpdateArrows();
    }

    private void OnViewChanged(ScrollView sender, object args) => UpdateArrows();

    private void UpdateArrows()
    {
        PreviousButton.Visibility = _isPointerInside && Scroller.HorizontalOffset > 1 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Visibility = _isPointerInside && Scroller.HorizontalOffset < Scroller.ScrollableWidth - 1
            ? Visibility.Visible
            : Visibility.Collapsed;
    }
}
