using System.ComponentModel;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// The seasons and episodes of a series' page (<see cref="ItemPageViewModel"/>). The row goes to
/// <see cref="ItemPageViewModel.LeadingSlide"/> when the view model says so, and stays where the viewer scrolled it otherwise.
/// </summary>
public sealed partial class EpisodesSection : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(nameof(ViewModel), typeof(ItemPageViewModel),
        typeof(EpisodesSection), new PropertyMetadata(null, (sender, e) => ((EpisodesSection)sender).OnViewModelChanged(e.OldValue as ItemPageViewModel)));

    // The web's card widths: clamp(14rem, 20vw, 22rem) from lg on, min(64vw, 17rem) below.
    private const double WideWindow = 1024;
    private const double Spacing = 16;
    private const int SkeletonCount = 5;

    // The ring round the current card stands 4 px outside it, and the row's view would cut it off.
    private const double RoomAbove = 8;

    // Layout passes the row waits for its cards to be laid out before it goes to one as well as it can and stops.
    private const int LeadingPasses = 20;

    private double _cardWidth;
    private bool _isFollowing;

    // The card to go to, the passes waited for it, and whether layout is followed for it.
    private int? _slideToLead;
    private int _leadingPasses;
    private bool _isLed;

    // How missing episodes were folded or unfolded, and that the card gone to takes the focus the same way.
    private FocusState _pressedBy;
    private FocusState? _focusToGive;
    private bool _followsLayout;

    public EpisodesSection()
    {
        InitializeComponent();
        RowBleed.Apply(RowBleed.PageGutter, Track, Scroller, Items, RoomAbove);
        for (int i = 0; i < SkeletonCount; i++)
        {
            Skeletons.Children.Add(new MediaCardSkeleton { IsLandscape = true });
        }
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += (_, _) => UpdateArrows();
    }

    /// <summary>An episode was picked in the row or the picker; true with the keyboard or a remote.</summary>
    public event EventHandler<bool>? EpisodePicked;

    public ItemPageViewModel? ViewModel
    {
        get => (ItemPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    // Static because x:Bind passes it the empty label of a range that is not there, whose button is only an arrow then.
    public static string RangeName(string label, string leftToRightKey, string rightToLeftKey) =>
        label.Length > 0 ? label : AppText.InReadingOrder(leftToRightKey, rightToLeftKey);

    // The page is followed while the section shows: a page left keeps no handler of it.
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ScrollMotion.Follow(Scroller);
        Follow(ViewModel);
        FollowLayout();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // An Unloaded that comes after the next Loaded, as when the page moves in the tree, changes nothing.
        if (!IsLoaded)
        {
            Unfollow(ViewModel);
            FollowLayout();
        }
    }

    private void OnViewModelChanged(ItemPageViewModel? last)
    {
        Unfollow(last);
        if (IsLoaded)
        {
            Follow(ViewModel);
        }
        else
        {
            ShowState();
        }
    }

    private void Follow(ItemPageViewModel? page)
    {
        if (page is null || _isFollowing)
        {
            return;
        }
        _isFollowing = true;
        page.PropertyChanged += OnPageChanged;
        page.Repositioned += OnRepositioned;
        page.Refolded += OnRefolded;
        // What the page did before the section followed it.
        ShowState();
        ShowPanel();
        ShowCurrent();
        LeadWith(page.LeadingSlide);
    }

    private void Unfollow(ItemPageViewModel? page)
    {
        if (page is null || !_isFollowing)
        {
            return;
        }
        _isFollowing = false;
        page.PropertyChanged -= OnPageChanged;
        page.Repositioned -= OnRepositioned;
        page.Refolded -= OnRefolded;
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ItemPageViewModel.EpisodesState):
                ShowState();
                break;
            case nameof(ItemPageViewModel.IsSeasonPanelOpen):
                ShowPanel();
                break;
            case nameof(ItemPageViewModel.CurrentSlideId):
                ShowCurrent();
                break;
            case nameof(ItemPageViewModel.Range):
                UpdateArrows();
                break;
            case nameof(ItemPageViewModel.SlideCount):
                ShowPlaces();
                break;
        }
    }

    // The cards, or what stands in their place.
    private void ShowState()
    {
        var state = ViewModel?.EpisodesState ?? EpisodesState.None;
        Visibility = Shows(state != EpisodesState.None);
        Track.Visibility = Shows(state == EpisodesState.Ready);
        Skeletons.Visibility = Shows(state is EpisodesState.LoadingSeasons or EpisodesState.LoadingEpisodes);
        string notice = state switch
        {
            EpisodesState.SeasonsFailed => AppText.Get("web.detail.page.itemLoadFailed"),
            EpisodesState.SeasonNotFound => AppText.Get("web.detail.seasons.notFound"),
            EpisodesState.EpisodesFailed => AppText.Get("detail.error.loadEpisodes"),
            EpisodesState.NoEpisodes => AppText.Get("web.detail.seasons.noEpisodes"),
            _ => "",
        };
        Notice.Visibility = Shows(notice.Length > 0);
        NoticeText.Text = notice;
        NoticeText.Foreground = (Brush)Application.Current.Resources[state == EpisodesState.NoEpisodes ? "SiloMutedBrush" : "SiloForegroundBrush"];
        NoticeButton.Visibility = Shows(state != EpisodesState.NoEpisodes);
        UpdateArrows();
    }

    private void OnNoticeClick(object sender, RoutedEventArgs e)
    {
        switch (ViewModel?.EpisodesState)
        {
            case EpisodesState.SeasonsFailed:
                ViewModel.RetrySeasonsCommand.Execute(null);
                break;
            case EpisodesState.EpisodesFailed:
                ViewModel.RetryEpisodesCommand.Execute(null);
                break;
            case EpisodesState.SeasonNotFound:
                ViewModel.RetryCommand.Execute(null);
                break;
        }
    }

    private void ShowPanel()
    {
        bool shows = ViewModel?.IsSeasonPanelOpen == true;
        if (shows && SeasonPanel is null)
        {
            FindName(nameof(SeasonPanel));
        }
        SeasonPanel?.Visibility = Shows(shows);
    }

    // The hero is another title's after a season was picked under an episode, and mostly of another height: the pill pressed
    // stays where it is on screen, as the web's page keeps it (SeasonAnchor in SeasonPicker.tsx).
    private void OnSeasonPicked(object? sender, SeasonPill pill)
    {
        var page = PageScroller();
        double? before = page is null ? null : Top(page);
        ViewModel?.SelectSeasonCommand.Execute(pill);
        if (page is null || before is not { } top)
        {
            return;
        }
        page.UpdateLayout();
        double moved = Top(page) - top;
        if (Math.Abs(moved) > 0.5)
        {
            page.ChangeView(null, page.VerticalOffset + moved, null, disableAnimation: true);
        }

        double Top(ScrollViewer scroller) => Seasons.TransformToVisual(scroller).TransformPoint(default).Y;
    }

    private void OnEpisodeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: DetailEpisodeCard { Episode: { } episode } } card)
        {
            Pick(card.FocusState == FocusState.Keyboard, () => ViewModel?.SelectEpisodeCommand.Execute(episode));
        }
    }

    // The page hears of it first, while it still shows what the episode was picked from.
    private void Pick(bool byKeyboard, Action pick)
    {
        EpisodePicked?.Invoke(this, byKeyboard);
        pick();
    }

    // The pressed button goes with its card. Its focus follows once the row has the cards that take their place.
    private void OnUnfoldPressed(object? sender, FocusState state)
    {
        _pressedBy = state;
        ViewModel?.UnfoldCommand.Execute(((MissingStackCard)sender!).Stack);
    }

    private void OnFoldPressed(object? sender, FocusState state)
    {
        _pressedBy = state;
        ViewModel?.FoldCommand.Execute(((DetailEpisodePlaceholderCard)sender!).Placeholder?.Run);
    }

    private void OnRangeClick(object sender, RoutedEventArgs e) => ShowPicker(RangeButton, searches: false);

    private void OnSearchClick(object sender, RoutedEventArgs e) => ShowPicker(SearchButton, searches: true);

    // "/" anywhere among the seasons and episodes opens their search, as on the web. By the character, not a key: which key
    // types it differs from keyboard to keyboard.
    private void OnCharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs args)
    {
        if (args.Character == '/' && !args.KeyStatus.WasKeyDown && ViewModel?.HasRanges == true)
        {
            args.Handled = true;
            ShowPicker(SearchButton, searches: true);
        }
    }

    private async void ShowPicker(Button opener, bool searches)
    {
        if (ViewModel is not { } page || XamlRoot is not { } root)
        {
            return;
        }
        bool byKeyboard = RowFocus.IsIn(this) && opener.FocusState != FocusState.Pointer;
        var picker = page.CreatePicker();
        // What was picked happens once the dialog is gone, which gives the focus back to its opener.
        if (await EpisodePickerPanel.ShowAsync(root, picker, searches) is not { } picked)
        {
            opener.Focus(byKeyboard ? FocusState.Keyboard : FocusState.Programmatic);
            return;
        }
        opener.Focus(byKeyboard ? FocusState.Keyboard : FocusState.Programmatic);
        if (picked.OpensEpisode)
        {
            Pick(picked.ByKeyboard, picked.Run);
        }
        else
        {
            picked.Run();
        }
    }

    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is FrameworkElement card)
        {
            card.Width = _cardWidth > 0 ? _cardWidth : CardWidth();
            ShowPlace(card, args.Index);
            if (card is Button { Content: DetailEpisodeCard view } button)
            {
                ShowCurrent(button, view, (sender.ItemsSourceView?.GetAt(args.Index) as DetailEpisode)?.Id);
            }
        }
    }

    private void OnElementIndexChanged(ItemsRepeater sender, ItemsRepeaterElementIndexChangedEventArgs args) => ShowPlace(args.Element, args.NewIndex);

    // "5 of 24", counted in the whole season.
    private void ShowPlace(UIElement card, int index)
    {
        if (ViewModel is { } page)
        {
            AutomationProperties.SetPositionInSet(card, page.FirstSlide + index + 1);
            AutomationProperties.SetSizeOfSet(card, page.SlideCount);
        }
    }

    // The cards that stay as the season gets more or fewer: "5 of 25" by now.
    private void ShowPlaces()
    {
        foreach (var card in Cards())
        {
            if (Items.GetElementIndex(card) is >= 0 and var index)
            {
                ShowPlace(card, index);
            }
        }
    }

    private void ShowCurrent()
    {
        foreach (var card in Cards())
        {
            if (card is Button { Content: DetailEpisodeCard { Episode: { } episode } view } button)
            {
                ShowCurrent(button, view, episode.Id);
            }
        }
    }

    private void ShowCurrent(Button button, DetailEpisodeCard view, string? id)
    {
        bool isCurrent = id is not null && id == ViewModel?.CurrentSlideId;
        view.IsCurrent = isCurrent;
        AutomationProperties.SetItemStatus(button, PlayerMenus.Status(isCurrent));
    }

    private IEnumerable<FrameworkElement> Cards() =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(Items)).Select(i => VisualTreeHelper.GetChild(Items, i)).OfType<FrameworkElement>();

    private double CardWidth()
    {
        double window = XamlRoot?.Size.Width ?? 0;
        return window <= 0 ? 272 : window < WideWindow ? Math.Min(window * 0.64, 272) : Math.Clamp(window * 0.2, 224, 352);
    }

    // The window's width, taken before the cards are laid out in it; the card at the row's start stays there.
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = CardWidth();
        if (width != _cardWidth)
        {
            if (_cardWidth > 0 && _slideToLead is null && Scroller.HorizontalOffset > 0)
            {
                LeadWith((int)Math.Round(Scroller.HorizontalOffset / (_cardWidth + Spacing)));
            }
            _cardWidth = width;
            foreach (var card in Cards().Concat(Skeletons.Children.OfType<FrameworkElement>()))
            {
                card.Width = width;
            }
        }
        return base.MeasureOverride(availableSize);
    }

    private void OnRepositioned(object? sender, EventArgs e) => LeadWith(((ItemPageViewModel)sender!).LeadingSlide);

    // A mouse press on "Show all" leaves no focus of its own.
    private void OnRefolded(object? sender, EventArgs e) => _focusToGive = _pressedBy == FocusState.Unfocused ? FocusState.Pointer : _pressedBy;

    private void LeadWith(int slide)
    {
        _slideToLead = slide;
        _leadingPasses = 0;
        _isLed = false;
        _focusToGive = null;
        FollowLayout();
        // A row already laid out may have no layout to come.
        InvalidateArrange();
    }

    // Layout is followed only while the section is in the tree and its row still to be moved.
    private void FollowLayout()
    {
        bool follows = IsLoaded && _slideToLead is not null;
        if (follows == _followsLayout)
        {
            return;
        }
        _followsLayout = follows;
        if (follows)
        {
            LayoutUpdated += OnLayoutUpdated;
        }
        else
        {
            LayoutUpdated -= OnLayoutUpdated;
        }
    }

    // Once the cards are laid out and the scroller has taken in enough of them (RowCentring), and at most LeadingPasses
    // passes. A season still being read keeps its card to go to until its cards come.
    private void OnLayoutUpdated(object? sender, object e)
    {
        if (_slideToLead is not { } slide || Track.Visibility == Visibility.Collapsed || Items.ItemsSourceView is not { Count: > 0 })
        {
            return;
        }
        bool lastTry = ++_leadingPasses >= LeadingPasses;
        _isLed = _isLed || RowBleed.Lead(Scroller, Items, slide, lastTry) || lastTry;
        if (_isLed && (_focusToGive is not { } state || GiveFocus(slide, state) || lastTry))
        {
            _slideToLead = null;
            _focusToGive = null;
            FollowLayout();
        }
    }

    // False while the card is not made yet: the row was scrolled to it only now.
    private bool GiveFocus(int slide, FocusState state) => Items.TryGetElement(slide) is Grid { Children: [var card, ..] } && card switch
    {
        MissingStackCard stack => stack.FocusFront(state),
        DetailEpisodePlaceholderCard place => place.FocusFold(state),
        _ => false,
    };

    // The marked card's place in the range, while it is in it.
    private int? CurrentIndex()
    {
        if (ViewModel is { CurrentSlideId: { } id } page)
        {
            for (int i = 0; i < page.Slides.Count; i++)
            {
                if (page.Slides[i] is DetailEpisode episode && episode.Id == id)
                {
                    return i;
                }
            }
        }
        return null;
    }

    private void OnItemsGettingFocus(UIElement sender, GettingFocusEventArgs args) => RowFocus.LandOn(Items, CurrentIndex(), args);

    private void OnPreviousClick(object sender, RoutedEventArgs e) => Move(-1);

    private void OnNextClick(object sender, RoutedEventArgs e) => Move(1);

    // By whole cards, as Granary's other rows; past the row's end into the next range, as the web's arrows.
    private void Move(int direction)
    {
        if (direction < 0 ? CanScrollBack : CanScrollOn)
        {
            RowBleed.Page(Scroller, Items, RowBleed.PageGutter, direction);
        }
        else
        {
            ViewModel?.ShowRange(ViewModel.Range + direction, atEnd: direction < 0);
        }
    }

    private bool CanScrollBack => Scroller.HorizontalOffset > 1;

    private bool CanScrollOn => Scroller.HorizontalOffset < Scroller.ScrollableWidth - 1;

    private void OnViewChanged(ScrollView sender, object args) => UpdateArrows();

    private void OnExtentChanged(ScrollView sender, object args) => UpdateArrows();

    private void UpdateArrows()
    {
        bool shows = ViewModel is { EpisodesState: EpisodesState.Ready, Slides.Count: > 1 };
        PreviousButton.Visibility = NextButton.Visibility = Shows(shows);
        if (shows)
        {
            PreviousButton.IsEnabled = CanScrollBack || ViewModel!.PreviousRangeLabel.Length > 0;
            NextButton.IsEnabled = CanScrollOn || ViewModel!.NextRangeLabel.Length > 0;
        }
    }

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

    private static Visibility Shows(bool shows) => shows ? Visibility.Visible : Visibility.Collapsed;
}
