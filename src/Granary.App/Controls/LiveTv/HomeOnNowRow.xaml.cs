using System.ComponentModel;
using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// A row of Home with what Live TV has on now. It takes no room until it has something to draw; the page tells the row when it is
/// near the screen (<see cref="HomeOnNowRowViewModel.SetNear"/>).
/// </summary>
public sealed partial class HomeOnNowRow : UserControl
{
    public static readonly DependencyProperty RowProperty =
        DependencyProperty.Register(nameof(Row), typeof(HomeOnNowRowViewModel), typeof(HomeOnNowRow),
            new PropertyMetadata(null, (sender, _) => ((HomeOnNowRow)sender).OnRowChanged()));

    // The web's 18.5rem, and its row's gap.
    private const double CardWidth = 296;
    private const double CardSpacing = 20;
    private const int PlaceCount = 4;

    private HomeOnNowRowViewModel? _followed;
    private bool _isPointerInside;

    public HomeOnNowRow()
    {
        InitializeComponent();
        RowBleed.Apply(RowBleed.PageGutter, Track, Scroller, Items, PreviousButton, NextButton);
        Loaded += (_, _) => Follow(Row);
        Unloaded += OnUnloaded;
    }

    public HomeOnNowRowViewModel? Row
    {
        get => (HomeOnNowRowViewModel?)GetValue(RowProperty);
        set => SetValue(RowProperty, value);
    }

    // Instance methods because x:Bind function bindings call them.
    public Visibility HasText(string text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>"Favorites, See all 34": several rows can have one.</summary>
    public string SeeAllName(string title, string seeAll) => string.Join(", ", new[] { title, seeAll }.Where(part => !string.IsNullOrEmpty(part)));

    private void OnRowChanged()
    {
        // The page's repeater hands a row that scrolled away on to another one.
        Scroller.ScrollTo(0, 0, new ScrollingScrollOptions(ScrollingAnimationMode.Disabled));
        ShowState();
        if (IsLoaded)
        {
            Follow(Row);
        }
    }

    private void Follow(HomeOnNowRowViewModel? row)
    {
        if (ReferenceEquals(_followed, row))
        {
            return;
        }
        if (_followed is not null)
        {
            _followed.PropertyChanged -= OnRowPropertyChanged;
        }
        _followed = row;
        if (row is not null)
        {
            row.PropertyChanged += OnRowPropertyChanged;
            ShowState();
            TellShown();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            Follow(null);
        }
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HomeOnNowRowViewModel.State) or nameof(HomeOnNowRowViewModel.List) or nameof(HomeOnNowRowViewModel.Title))
        {
            ShowState();
            TellShown();
        }
    }

    private void ShowState()
    {
        var state = Row?.State ?? HomeOnNowState.Nothing;
        var cards = Row?.List?.Cards;
        if (!ReferenceEquals(Items.ItemsSource, cards))
        {
            Items.ItemsSource = cards;
        }
        while (state == HomeOnNowState.Places && Places.Children.Count < PlaceCount)
        {
            Places.Children.Add(new TvSkeleton { Width = CardWidth });
        }
        Visibility = Shown(state != HomeOnNowState.Nothing);
        Track.Visibility = Shown(state is HomeOnNowState.Places or HomeOnNowState.Cards);
        Places.Visibility = Shown(state == HomeOnNowState.Places);
        TitlePlace.Visibility = Shown(state == HomeOnNowState.Places && string.IsNullOrEmpty(Row?.Title));
        Scroller.Visibility = Shown(state == HomeOnNowState.Cards);
        Failure.Visibility = Shown(state == HomeOnNowState.Failure);
        UpdateArrows();
    }

    private static Visibility Shown(bool isShown) => isShown ? Visibility.Visible : Visibility.Collapsed;

    // Which cards are in view, for the list to count them on.
    private void TellShown()
    {
        if (Row?.List is not { Cards.Count: > 0 } list || Scroller.ViewportWidth <= 0)
        {
            return;
        }
        const double Pitch = CardWidth + CardSpacing;
        int first = (int)(Scroller.HorizontalOffset / Pitch);
        int last = (int)((Scroller.HorizontalOffset + Scroller.ViewportWidth) / Pitch);
        list.SetShown(Math.Min(first, list.Cards.Count - 1), Math.Min(last, list.Cards.Count - 1));
    }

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

    private void UpdateArrows()
    {
        bool scrolls = _isPointerInside && Scroller.Visibility == Visibility.Visible;
        PreviousButton.Visibility = Shown(scrolls && Scroller.HorizontalOffset > 1);
        NextButton.Visibility = Shown(scrolls && Scroller.HorizontalOffset < Scroller.ScrollableWidth - 1);
    }

    private void OnViewChanged(ScrollView sender, object args)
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
