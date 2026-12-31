using System.Windows.Input;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

public sealed partial class OnDeckRow : UserControl
{
    public static readonly DependencyProperty CardsProperty = DependencyProperty.Register(nameof(Cards), typeof(IReadOnlyList<MediaCard>),
        typeof(OnDeckRow), new PropertyMetadata(null));

    public static readonly DependencyProperty CardWidthProperty = DependencyProperty.Register(nameof(CardWidth), typeof(double), typeof(OnDeckRow),
        new PropertyMetadata(0d, (sender, _) => ((OnDeckRow)sender).SizeCards()));

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(nameof(Spacing), typeof(double), typeof(OnDeckRow),
        new PropertyMetadata(0d, (sender, e) => ((OnDeckRow)sender).RowLayout.Spacing = (double)e.NewValue));

    public static readonly DependencyProperty CardInvokedCommandProperty = DependencyProperty.Register(nameof(CardInvokedCommand), typeof(ICommand),
        typeof(OnDeckRow), new PropertyMetadata(null));

    public OnDeckRow()
    {
        InitializeComponent();
    }

    public IReadOnlyList<MediaCard>? Cards
    {
        get => (IReadOnlyList<MediaCard>?)GetValue(CardsProperty);
        set => SetValue(CardsProperty, value);
    }

    /// <summary>A card's width, which the page takes from its own (<see cref="Granary.Core.Playback.PlayingNextLayout"/>).</summary>
    public double CardWidth
    {
        get => (double)GetValue(CardWidthProperty);
        set => SetValue(CardWidthProperty, value);
    }

    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>Gets the <see cref="MediaCard"/> that was clicked.</summary>
    public ICommand? CardInvokedCommand
    {
        get => (ICommand?)GetValue(CardInvokedCommandProperty);
        set => SetValue(CardInvokedCommandProperty, value);
    }

    /// <summary>The web writes "On Deck" and shows it in capitals.</summary>
    public string Heading => AppText.Upper(AppText.Get("upNext.onDeck"));

    private void SizeCards()
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(Items); i++)
        {
            if (VisualTreeHelper.GetChild(Items, i) is Button card)
            {
                card.Width = CardWidth;
            }
        }
    }

    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is Button { Content: OnDeckCard card } button)
        {
            button.Width = CardWidth;
            // One used before may have gone from under the pointer without a word.
            card.IsPointedAt = false;
        }
    }

    private void OnCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: OnDeckCard { Card: { } card } } && CardInvokedCommand is { } command && command.CanExecute(card))
        {
            command.Execute(card);
        }
    }

    private void OnCardPointerEntered(object sender, PointerRoutedEventArgs e) => Point(sender, e.Pointer.PointerDeviceType == PointerDeviceType.Mouse);

    private void OnCardPointerExited(object sender, PointerRoutedEventArgs e) => Point(sender, false);

    private static void Point(object sender, bool isPointedAt)
    {
        if (sender is Button { Content: OnDeckCard card })
        {
            card.IsPointedAt = isPointedAt;
        }
    }

    private void OnPreviousClick(object sender, RoutedEventArgs e) => Page(-1);

    private void OnNextClick(object sender, RoutedEventArgs e) => Page(1);

    // As many cards as show, so one starts at the row's edge again.
    private void Page(int direction)
    {
        double pitch = CardWidth + Spacing;
        if (pitch <= 0)
        {
            return;
        }
        int shown = Math.Max(1, (int)Math.Floor((ActualWidth + Spacing + 1) / pitch));
        double target = (Math.Round(Scroller.HorizontalOffset / pitch) + (direction * shown)) * pitch;
        Scroller.ScrollTo(Math.Clamp(target, 0, Scroller.ScrollableWidth), 0);
    }

    private void OnViewChanged(ScrollView sender, object args) => ShowArrows();

    private void OnExtentChanged(ScrollView sender, object args) => ShowArrows();

    private void OnScrollerSizeChanged(object sender, SizeChangedEventArgs e) => ShowArrows();

    private void ShowArrows()
    {
        Arrows.Visibility = Scroller.ScrollableWidth > 1 ? Visibility.Visible : Visibility.Collapsed;
        PreviousButton.IsEnabled = Scroller.HorizontalOffset > 1;
        NextButton.IsEnabled = Scroller.HorizontalOffset < Scroller.ScrollableWidth - 1;
    }
}
