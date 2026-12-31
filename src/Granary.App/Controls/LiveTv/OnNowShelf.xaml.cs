using System.ComponentModel;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// One shelf of On Now. Its cards are read once it is made, a little before it comes into view; the second page once the row
/// scrolls, or at once in a window wide enough to show past the first.
/// </summary>
public sealed partial class OnNowShelf : UserControl
{
    public static readonly DependencyProperty ShelfProperty =
        DependencyProperty.Register(nameof(Shelf), typeof(OnNowShelfViewModel), typeof(OnNowShelf),
            new PropertyMetadata(null, (sender, _) => ((OnNowShelf)sender).OnShelfChanged()));

    // The web's 18.5rem, and its row's gap.
    private const double CardWidth = 296;
    private const double CardSpacing = 20;
    private const int MostPlaces = 4;

    private OnNowList? _followed;

    public OnNowShelf()
    {
        InitializeComponent();
        RowBleed.Apply(RowBleed.PageGutter, Track, Scroller, Items);
        Loaded += (_, _) => Follow(Shelf?.List);
        Unloaded += OnUnloaded;
    }

    public OnNowShelfViewModel? Shelf
    {
        get => (OnNowShelfViewModel?)GetValue(ShelfProperty);
        set => SetValue(ShelfProperty, value);
    }

    private void OnShelfChanged()
    {
        // The shelves' repeater hands a shelf that scrolled away on to another one.
        Scroller.ScrollTo(0, 0, new ScrollingScrollOptions(ScrollingAnimationMode.Disabled));
        Items.ItemsSource = Shelf?.List.Cards;
        if (IsLoaded)
        {
            Follow(Shelf?.List);
        }
    }

    private void Follow(OnNowList? list)
    {
        if (ReferenceEquals(_followed, list))
        {
            return;
        }
        if (_followed is not null)
        {
            _followed.PropertyChanged -= OnListPropertyChanged;
            _followed.SetInView(false);
        }
        _followed = list;
        if (list is not null)
        {
            list.PropertyChanged += OnListPropertyChanged;
            ShowState();
            TellShown();
            list.SetInView(true);
            // Its failure shows as the list's own error.
            _ = Shelf?.ShowAsync();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            Follow(null);
        }
    }

    private void OnListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        ShowState();
        if (e.PropertyName == nameof(OnNowList.State))
        {
            TellShown();
        }
    }

    private void ShowState()
    {
        if (Shelf is not { } shelf)
        {
            return;
        }
        int places = shelf.List.IsLoading ? Math.Min(shelf.Count, MostPlaces) : 0;
        while (Places.Children.Count > places)
        {
            Places.Children.RemoveAt(Places.Children.Count - 1);
        }
        while (Places.Children.Count < places)
        {
            Places.Children.Add(new TvSkeleton { Width = CardWidth });
        }
        Places.Visibility = places > 0 ? Visibility.Visible : Visibility.Collapsed;
        Scroller.Visibility = shelf.List.Cards.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Failure.Text = shelf.List.Error;
        Failure.Command = shelf.List.RetryCommand;
        Failure.Visibility = shelf.List.HasError ? Visibility.Visible : Visibility.Collapsed;
    }

    // Which cards are in view, for the list to keep up to date. The second page comes with the first step along the row, or
    // when the window shows past the first page.
    private void TellShown()
    {
        if (Shelf?.List is not { Cards.Count: > 0 } list || Scroller.ViewportWidth <= 0)
        {
            return;
        }
        const double Pitch = CardWidth + CardSpacing;
        int first = (int)(Scroller.HorizontalOffset / Pitch);
        int last = (int)((Scroller.HorizontalOffset + Scroller.ViewportWidth) / Pitch);
        list.SetShown(Math.Min(first, list.Cards.Count - 1), Math.Min(last, list.Cards.Count - 1));
        if ((first > 0 || last >= OnNowShelfViewModel.PageSize) && list.CanLoadMore)
        {
            list.LoadMoreCommand.Execute(null);
        }
    }

    private void UpdateArrows()
    {
        Arrows.Visibility = Scroller.ScrollableWidth > 1 ? Visibility.Visible : Visibility.Collapsed;
        PreviousButton.IsEnabled = Scroller.HorizontalOffset > 1;
        NextButton.IsEnabled = Scroller.HorizontalOffset < Scroller.ScrollableWidth - 1;
    }

    private void OnViewChanged(ScrollView sender, object args)
    {
        UpdateArrows();
        TellShown();
    }

    private void OnExtentChanged(ScrollView sender, object args)
    {
        UpdateArrows();
        TellShown();
    }

    private void OnScrollerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateArrows();
        TellShown();
    }

    private void OnPreviousClick(object sender, RoutedEventArgs e) => RowBleed.Page(Scroller, Items, RowBleed.PageGutter, -1);

    private void OnNextClick(object sender, RoutedEventArgs e) => RowBleed.Page(Scroller, Items, RowBleed.PageGutter, 1);
}
