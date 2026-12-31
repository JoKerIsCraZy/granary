using System.ComponentModel;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// The list of channels beside the player's picture, from opening it until it closes. The player says where it stands and gives
/// it the focus back; its keys are in ChannelTray.Keys.cs.
/// </summary>
public sealed partial class ChannelTray : UserControl
{
    private const double RowHeight = 64;

    // The web's window widths: the groups beside the list, and its narrower edges and larger type below them.
    private const double WideFrom = 1200;
    private const double RoomyFrom = 640;

    // The groups' column, less its line and its edges.
    private const double GroupColumn = 208;
    private const double GroupLine = GroupColumn - 17;

    // Two lines of pills; a window lower than this has one that scrolls sideways.
    private const double GroupLinesHeight = 76;
    private const double GroupLinesFrom = 544;

    // Of the list's width, for the way to the sources' groups.
    private const double PickerShare = 0.43;

    // Which rows are on screen is told at most this often while the list scrolls, and once more when it stops.
    private static readonly TimeSpan TellInterval = TimeSpan.FromMilliseconds(50);

    private readonly PlacedRowsLayout _layout = new() { RowHeight = RowHeight };
    private readonly DispatcherQueueTimer _tellTimer;
    private readonly Func<FocusState> _focusState;
    private ChannelListMove? _waiting;
    private double? _goingTo;
    private double _top;
    private int? _focusPlace;
    private bool _isWide;
    private bool _isClosed;

    /// <param name="focusState">How focus set in code shows: as the keyboard's after a key, else quietly.</param>
    public ChannelTray(ChannelTrayViewModel viewModel, Func<FocusState> focusState)
    {
        ViewModel = viewModel;
        _focusState = focusState;
        InitializeComponent();
        Rows.Layout = _layout;
        // Only the list itself moves the view (OnMoved, OnShifted).
        Scroller.VerticalAnchorRatio = double.NaN;
        _tellTimer = DispatcherQueue.CreateTimer();
        _tellTimer.Interval = TellInterval;
        _tellTimer.IsRepeating = false;
        WeakTick.Subscribe(_tellTimer, this, static tray => tray.TellShown());
        InitializeKeys();
        viewModel.PropertyChanged += OnTrayPropertyChanged;
        viewModel.SearchStarted += OnSearchStarted;
        viewModel.GroupPicked += OnGroupPicked;
        viewModel.List.PropertyChanged += OnListPropertyChanged;
        viewModel.List.Moved += OnMoved;
        viewModel.List.Shifted += OnShifted;
        Loaded += OnLoaded;
    }

    public ChannelTrayViewModel ViewModel { get; }

    /// <summary>The list is gone: nothing of it is followed any more.</summary>
    public void Close()
    {
        _isClosed = true;
        _tellTimer.Stop();
        ViewModel.PropertyChanged -= OnTrayPropertyChanged;
        ViewModel.SearchStarted -= OnSearchStarted;
        ViewModel.GroupPicked -= OnGroupPicked;
        ViewModel.List.PropertyChanged -= OnListPropertyChanged;
        ViewModel.List.Moved -= OnMoved;
        ViewModel.List.Shifted -= OnShifted;
    }

    /// <summary>Takes the shape for a window of this size.</summary>
    /// <param name="width">How wide the tray itself is.</param>
    /// <param name="isSheet">It lies under the picture instead of beside it.</param>
    /// <param name="top">The room its first line keeps to its top edge: the window's own buttons are there.</param>
    public void Arrange(double width, double windowWidth, double windowHeight, bool isSheet, double top)
    {
        _isWide = windowWidth >= WideFrom;
        bool isRoomy = windowWidth >= RoomyFrom;
        Panel.BorderThickness = isSheet ? new Thickness(0, 1, 0, 0) : new Thickness(1, 0, 0, 0);
        Panel.CornerRadius = isSheet ? new CornerRadius(16, 16, 0, 0) : default;
        Layout.Padding = new Thickness(0, top, 0, 8);
        Header.Padding = SearchArea.Padding = new Thickness(isRoomy ? 20 : 16, 0, isRoomy ? 20 : 16, 12);
        SearchBox.FontSize = _isWide ? 14 : 16;
        Scroller.Padding = new Thickness(isRoomy ? 12 : 8, 0, isRoomy ? 12 : 8, 0);
        PickerHost.Padding = new Thickness(isRoomy ? 16 : 12, 0, isRoomy ? 16 : 12, 8);

        GroupArea.Width = _isWide ? GroupColumn : double.NaN;
        GroupArea.BorderThickness = new Thickness(0, 0, _isWide ? 1 : 0, 0);
        GroupArea.Padding = _isWide ? new Thickness(8, 0, 8, 8) : PickerHost.Padding;
        GroupGrid.HorizontalAlignment = _isWide ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        Grid.SetRowSpan(GroupArea, _isWide ? 2 : 1);
        Grid.SetColumnSpan(GroupArea, _isWide ? 1 : 2);
        Grid.SetRow(ListArea, _isWide ? 0 : 1);
        Grid.SetRowSpan(ListArea, _isWide ? 2 : 1);
        Grid.SetColumn(ListArea, _isWide ? 1 : 0);
        Grid.SetColumnSpan(ListArea, _isWide ? 1 : 2);

        bool isOneLine = !_isWide && windowHeight < GroupLinesFrom;
        GroupScroller.HorizontalScrollMode = isOneLine ? ScrollMode.Auto : ScrollMode.Disabled;
        GroupScroller.HorizontalScrollBarVisibility = isOneLine ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled;
        GroupScroller.MaxHeight = _isWide ? double.PositiveInfinity : GroupLinesHeight;
        Grid.SetRow(PickerChip, _isWide ? 1 : 0);
        Grid.SetColumn(PickerChip, _isWide ? 0 : 1);
        PickerChip.Margin = _isWide ? new Thickness(0, 2, 0, 0) : new Thickness(6, 0, 0, 0);
        PickerChip.Stand(_isWide, GroupLine);
        PickerChip.Widest = width * PickerShare;
        ArrangeGroups();
    }

    /// <summary>Gives the list the focus: the row the viewer was on, else what there is in its place.</summary>
    public void FocusList()
    {
        if (ViewModel.IsPicking)
        {
            PickerChip.FocusFace(_focusState());
        }
        else if (ViewModel.List.Active is not null)
        {
            ViewModel.Move(0);
        }
        else if (!FocusMessage())
        {
            FocusScroller();
        }
    }

    // Static, because x:Bind in a template calls them so.
    public static string GroupIcon(bool isFavorites) => isFavorites ? "Star" : "";

    public static Brush RowGround(bool isCurrent) => isCurrent
        ? (Brush)Application.Current.Resources["SiloHudHoverBrush"]
        : TvLook.Solid(Microsoft.UI.Colors.Transparent);

    public static string RowStatus(bool isCurrent) => SettingsSwatches.Status(isCurrent);

    public static int PositionOf(int place) => place + 1;

    public bool Not(bool value) => !value;

    public Visibility Unpicked(bool isPicking) => isPicking ? Visibility.Collapsed : Visibility.Visible;

    public Visibility Unless(bool isOff, bool value) => value && !isOff ? Visibility.Visible : Visibility.Collapsed;

    public string PickerLabel(string count) => $"{AppText.Get("web.tv.groups.title")}, {count}";

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // The panel of the groups is there now.
        ArrangeGroups();
        ShowMessage();
        if (_waiting is { } move)
        {
            OnMoved(null, move);
        }
        if (!HasFocusWithin())
        {
            FocusList();
        }
    }

    private void FocusScroller()
    {
        Scroller.IsTabStop = true;
        Scroller.Focus(FocusState.Programmatic);
    }

    private void OnTrayPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ChannelTrayViewModel.TypedNumber) when ViewModel.HasTypedNumber:
                Announcer.Announce(this, ViewModel.TypedNumber, "ChannelNumber");
                break;
            case nameof(ChannelTrayViewModel.Message):
                ShowMessage();
                break;
            case nameof(ChannelTrayViewModel.IsPicking):
                ShowPicker();
                break;
        }
    }

    // What stands in the rows' place is said; "Loading" on the way there is not.
    private void ShowMessage()
    {
        if (!IsLoaded || !ViewModel.HasMessage || !(ViewModel.List.HasArrived || ViewModel.OffersRetry || ViewModel.OffersClearSearch))
        {
            return;
        }
        Announcer.Announce(this, ViewModel.Message, "ChannelListMessage");
    }

    private void OnListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ChannelListWindow.First) or nameof(ChannelListWindow.Total):
                _layout.Place(ViewModel.List.First, ViewModel.List.Total);
                TellTotal();
                break;
            // The rows are about to be replaced: the list itself holds the focus, and takes the keys, until the next ones are there.
            case nameof(ChannelListWindow.State) when ViewModel.List.State is LibraryLoadState.Loading && _isInList:
                FocusScroller();
                break;
            case nameof(ChannelListWindow.State) when ViewModel.List.State is LibraryLoadState.Error or LibraryLoadState.Empty && _isInList:
                // The rows went, and the focus with them: the button in their place, once it shows.
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_isClosed && ViewModel.HasMessage)
                    {
                        FocusList();
                    }
                });
                break;
        }
    }

    // The rows are laid out by their places, so the view goes to a place and the row is there.
    private void OnMoved(object? sender, ChannelListMove move)
    {
        bool takesFocus = move.TakesFocus || _isInList;
        if (!IsLoaded || ViewModel.IsPicking || Scroller.ActualHeight <= 0)
        {
            _waiting = move with { TakesFocus = takesFocus };
            return;
        }
        _waiting = null;
        double top = move.Place * RowHeight;
        double height = Scroller.ActualHeight;
        GoTo(move.Align switch
        {
            ChannelListAlign.Start => top,
            ChannelListAlign.Center => top - ((height - RowHeight) / 2),
            _ => Math.Min(Math.Max(_goingTo ?? Scroller.VerticalOffset, top + RowHeight - height), top),
        });
        if (takesFocus)
        {
            _focusPlace = move.Place;
            FocusPlace();
        }
    }

    // Other places for the same rows: the view goes with them.
    private void OnShifted(object? sender, int by)
    {
        if (IsLoaded && !ViewModel.IsPicking)
        {
            GoTo((_goingTo ?? Scroller.VerticalOffset) + (by * RowHeight));
        }
        else
        {
            _top += by * RowHeight;
        }
    }

    private void GoTo(double offset)
    {
        // Laid out first: the view goes only as far as the list is long.
        Scroller.UpdateLayout();
        offset = Math.Clamp(offset, 0, Scroller.ScrollableHeight);
        if (Math.Abs(offset - (_goingTo ?? Scroller.VerticalOffset)) >= 1 && Scroller.ChangeView(null, offset, null, disableAnimation: true))
        {
            _goingTo = _top = offset;
            Scroller.UpdateLayout();
        }
        QueueTell();
    }

    // The row may be made only once the view has got there (OnRowPrepared).
    private void FocusPlace()
    {
        if (_focusPlace is not { } place || _isClosed)
        {
            return;
        }
        int index = place - ViewModel.List.First;
        if (index >= 0 && index < ViewModel.List.Rows.Count && Rows.TryGetElement(index) is Control row && row.Focus(_focusState()))
        {
            _focusPlace = null;
            Scroller.IsTabStop = false;
        }
    }

    // Rows that stay as the list is read again say the new length too.
    private void TellTotal()
    {
        for (int i = 0; i < ViewModel.List.Rows.Count; i++)
        {
            if (Rows.TryGetElement(i) is { } row)
            {
                AutomationProperties.SetSizeOfSet(row, ViewModel.List.Total);
            }
        }
    }

    private void OnRowPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        AutomationProperties.SetSizeOfSet(args.Element, ViewModel.List.Total);
        if (_focusPlace is { } place && args.Index == place - ViewModel.List.First)
        {
            // Not while the rows are being laid out.
            DispatcherQueue.TryEnqueue(FocusPlace);
        }
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (!e.IsIntermediate || _goingTo is { } going && Math.Abs(Scroller.VerticalOffset - going) < 1)
        {
            _goingTo = null;
        }
        if (Scroller.Visibility == Visibility.Visible)
        {
            _top = Scroller.VerticalOffset;
        }
        FocusPlace();
        QueueTell();
    }

    private void OnViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_waiting is not null)
        {
            // Not while the page is being laid out.
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_waiting is { } move && !_isClosed)
                {
                    OnMoved(null, move);
                }
            });
        }
        QueueTell();
    }

    private void QueueTell()
    {
        if (IsLoaded && !_tellTimer.IsRunning)
        {
            _tellTimer.Start();
        }
    }

    // The rows on screen: more are read as they come near an end of those held.
    private void TellShown()
    {
        if (_isClosed || _waiting is not null || ViewModel.IsPicking || Scroller.ActualHeight <= 0 || ViewModel.List.Total == 0)
        {
            return;
        }
        double top = _goingTo ?? Scroller.VerticalOffset;
        int last = ViewModel.List.Total - 1;
        ViewModel.List.SetShown(Math.Min(last, (int)(top / RowHeight)), Math.Min(last, (int)((top + Scroller.ActualHeight - 1) / RowHeight)));
    }

    // The sources' groups stand in the rows' place; the rows keep where they were scrolled to.
    private void ShowPicker()
    {
        if (ViewModel is { IsPicking: true, Picker: { } picker })
        {
            _goingTo = null;
            PickerHost.Child = new LiveTvPickerPanel(picker, static () => { }, isOverPicture: true);
            return;
        }
        PickerHost.Child = null;
        Scroller.UpdateLayout();
        if (_waiting is { } move)
        {
            OnMoved(null, move);
        }
        else
        {
            GoTo(_top);
        }
    }

    private void ArrangeGroups()
    {
        if (GroupItems.ItemsPanelRoot is WrapPanel panel)
        {
            panel.VerticalSpacing = _isWide ? 2 : 6;
            panel.InvalidateMeasure();
        }
        foreach (var group in ViewModel.Groups)
        {
            ChipOf(group)?.Stand(_isWide, GroupLine);
        }
    }

    private void OnGroupLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Grid { Children: [ChannelGroupChip chip] })
        {
            chip.Stand(_isWide, GroupLine);
        }
    }

    private ChannelGroupChip? ChipOf(ChannelGroupViewModel group) =>
        GroupItems.ContainerFromItem(group) is { } container && VisualTreeHelper.GetChildrenCount(container) > 0
            && VisualTreeHelper.GetChild(container, 0) is Grid { Children: [ChannelGroupChip chip] }
            ? chip
            : null;

    private void OnGroupPressed(object? sender, EventArgs e)
    {
        if (sender is ChannelGroupChip { Group: { } group })
        {
            ViewModel.Choose(group);
        }
    }

    private void OnPickerPressed(object? sender, EventArgs e) => ViewModel.TogglePickerCommand.Execute(null);

    // The group picked has an entry of its own now.
    private void OnGroupPicked(object? sender, ChannelGroupViewModel group) => FocusGroup(group);

    private void OnRetryPreviousClick(object sender, RoutedEventArgs e) => ViewModel.List.RetryPage(isNext: false);

    private void OnRetryNextClick(object sender, RoutedEventArgs e) => ViewModel.List.RetryPage(isNext: true);

    private void OnClearSearchClick(object sender, RoutedEventArgs e)
    {
        ViewModel.ClearSearchCommand.Execute(null);
        SearchBox.Focus(_focusState());
    }
}
