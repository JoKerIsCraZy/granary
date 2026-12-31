using System.ComponentModel;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// The channels of an <see cref="OnNowList"/>, as cards or as rows. It tells the list which of them are on screen, so that only
/// those are kept up to date, and has the next ones read as the end comes near.
/// </summary>
public sealed partial class OnNowChannels : UserControl
{
    public static readonly DependencyProperty ListProperty =
        DependencyProperty.Register(nameof(List), typeof(OnNowList), typeof(OnNowChannels),
            new PropertyMetadata(null, (sender, e) => ((OnNowChannels)sender).OnListChanged((OnNowList?)e.OldValue)));

    public static readonly DependencyProperty IsRowsProperty =
        DependencyProperty.Register(nameof(IsRows), typeof(bool), typeof(OnNowChannels),
            new PropertyMetadata(false, (sender, _) => ((OnNowChannels)sender).ShowItems()));

    // The next page is read when a card this near the end is made, about a screen below the visible ones.
    private const int CardsAhead = 12;

    private const int CardPlaceCount = 8;
    private const int SearchPlaceCount = 4;
    private const int RowPlaceCount = 10;

    // What is on screen is told at most this often while the page scrolls, and once more when it stops.
    private static readonly TimeSpan TellInterval = TimeSpan.FromMilliseconds(50);

    private readonly DispatcherQueueTimer _tellTimer;
    private Rect _viewport;
    private OnNowList? _followed;

    public OnNowChannels()
    {
        InitializeComponent();
        _tellTimer = DispatcherQueue.CreateTimer();
        _tellTimer.Interval = TellInterval;
        _tellTimer.IsRepeating = false;
        WeakTick.Subscribe(_tellTimer, this, static channels => channels.TellShown());
        Loaded += (_, _) =>
        {
            Follow(List);
            ShowState();
        };
        Unloaded += OnUnloaded;
    }

    public OnNowList? List
    {
        get => (OnNowList?)GetValue(ListProperty);
        set => SetValue(ListProperty, value);
    }

    /// <summary>The channels as rows instead of cards.</summary>
    public bool IsRows
    {
        get => (bool)GetValue(IsRowsProperty);
        set => SetValue(IsRowsProperty, value);
    }

    private ItemsRepeater Items => IsRows ? Rows : Cards;

    private void OnListChanged(OnNowList? old)
    {
        if (ReferenceEquals(_followed, old))
        {
            Follow(IsLoaded ? List : null);
        }
        ShowItems();
    }

    // Only while it shows: the list outlives the page's control.
    private void Follow(OnNowList? list)
    {
        if (ReferenceEquals(_followed, list))
        {
            return;
        }
        if (_followed is not null)
        {
            _followed.PropertyChanged -= OnListPropertyChanged;
        }
        _followed = list;
        if (list is not null)
        {
            list.PropertyChanged += OnListPropertyChanged;
            ShowState();
            QueueTell();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            Follow(null);
            _tellTimer.Stop();
        }
    }

    private void ShowItems()
    {
        Cards.ItemsSource = IsRows ? null : List?.Cards;
        Rows.ItemsSource = IsRows ? List?.Cards : null;
        ShowState();
        QueueTell();
    }

    private void ShowState()
    {
        if (List is not { } list)
        {
            // Not even what to list is known yet: a screenful of places.
            Items.Visibility = MoreRing.Visibility = Failure.Visibility = Visibility.Collapsed;
            MoreRing.IsActive = false;
            ShowPlaces(CardPlaces, IsRows ? 0 : CardPlaceCount);
            ShowPlaces(RowPlaces, IsRows ? RowPlaceCount : 0);
            return;
        }
        bool isLoading = list.IsLoading;
        Items.Visibility = isLoading ? Visibility.Collapsed : Visibility.Visible;
        (IsRows ? Cards : Rows).Visibility = Visibility.Collapsed;
        ShowPlaces(CardPlaces, isLoading && !IsRows ? list.Filter.Search is { Length: > 0 } ? SearchPlaceCount : CardPlaceCount : 0);
        ShowPlaces(RowPlaces, isLoading && IsRows ? RowPlaceCount : 0);
        bool readsMore = !isLoading && list.IsReading;
        MoreRing.IsActive = readsMore;
        MoreRing.Visibility = readsMore ? Visibility.Visible : Visibility.Collapsed;
        // A search the server refused has a panel of the page's own.
        Failure.Text = list.Error;
        Failure.Command = list.RetryCommand;
        Failure.Visibility = list.HasError && !list.IsSearchRefused ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void ShowPlaces(ItemsRepeater places, int count)
    {
        places.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if ((places.ItemsSourceView?.Count ?? 0) != count)
        {
            places.ItemsSource = count > 0 ? Enumerable.Range(0, count).ToList() : null;
        }
    }

    private void OnListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(OnNowList.HasNumbers):
                ShowNumberPlaces();
                break;
            case nameof(OnNowList.CanLoadMore):
                QueueTell();
                break;
            case nameof(OnNowList.IsLoading) or nameof(OnNowList.State) or nameof(OnNowList.IsReading) or nameof(OnNowList.Error)
                or nameof(OnNowList.IsSearchRefused):
                ShowState();
                QueueTell();
                break;
        }
    }

    private void OnCardPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is Button { Content: OnNowCard card })
        {
            card.ReservesMatch = List?.Filter.Search is { Length: > 0 };
        }
    }

    private void OnRowPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        ShowLine(args.Element, args.Index);
        ShowNumberPlace(args.Element);
    }

    private void OnRowIndexChanged(ItemsRepeater sender, ItemsRepeaterElementIndexChangedEventArgs args) => ShowLine(args.Element, args.NewIndex);

    private static void ShowLine(UIElement element, int index)
    {
        if (element is Grid { Children: [_, Border line] })
        {
            line.Opacity = index == 0 ? 0 : 1;
        }
    }

    private void ShowNumberPlaces()
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(Rows); i++)
        {
            ShowNumberPlace(VisualTreeHelper.GetChild(Rows, i));
        }
    }

    private void ShowNumberPlace(DependencyObject element)
    {
        if (element is Grid { Children: [Button { Content: OnNowRow row }, ..] })
        {
            row.KeepsNumberPlace = List?.HasNumbers == true;
        }
    }

    private void OnEffectiveViewportChanged(FrameworkElement sender, EffectiveViewportChangedEventArgs args)
    {
        if (ReferenceEquals(sender, Items))
        {
            _viewport = args.EffectiveViewport;
            QueueTell();
        }
    }

    // Channels that came, another layout or another window width move the cards under the same viewport.
    private void OnItemsSizeChanged(object sender, SizeChangedEventArgs e) => QueueTell();

    private void QueueTell()
    {
        if (IsLoaded && !_tellTimer.IsRunning)
        {
            _tellTimer.Start();
        }
    }

    private void TellShown()
    {
        if (List is not { } list || _viewport.Height <= 0)
        {
            return;
        }
        var items = Items;
        int first = int.MaxValue;
        int last = -1;
        int made = -1;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(items); i++)
        {
            // Parked (recycled) elements have no index.
            if (VisualTreeHelper.GetChild(items, i) is not UIElement element || items.GetElementIndex(element) is not (>= 0 and var index))
            {
                continue;
            }
            made = Math.Max(made, index);
            double top = element.ActualOffset.Y;
            if (top < _viewport.Bottom && top + element.ActualSize.Y > _viewport.Top)
            {
                first = Math.Min(first, index);
                last = Math.Max(last, index);
            }
        }
        if (last >= 0)
        {
            list.SetShown(first, last);
        }
        if (made >= list.Cards.Count - CardsAhead && list.CanLoadMore)
        {
            list.LoadMoreCommand.Execute(null);
        }
    }
}
