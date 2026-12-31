using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Granary.Core.ViewModels.LiveTv.Guide;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv.Guide;

/// <summary>The Full Guide on the Live TV page: the grid with what stands over, beside and under it.</summary>
public sealed partial class GuideView : UserControl
{
    public static readonly DependencyProperty LiveProperty =
        DependencyProperty.Register(nameof(Live), typeof(LiveTvViewModel), typeof(GuideView),
            new PropertyMetadata(null, (sender, e) => ((GuideView)sender).OnLiveChanged((LiveTvViewModel?)e.OldValue)));

    // The web's breakpoints: the details need this window beside the grid, the times this one to stand side by side.
    private const double RoomyWidth = 1200;
    private const double WideWidth = 640;
    private const double LowHeight = 500;

    // Narrower, the tools show their pictures alone, and then take a line of their own.
    private const double WidthForLabels = 928;
    private const double WidthForOneLine = 720;
    private const double WidthForShortLine = 460;

    // A window lower than this gets the least of the grid, and the page scrolls.
    private const double LeastHeight = 240;
    private const double LeastHeightSearching = 252;
    private const double LeastHeightLow = 184;

    private const int PlaceCount = 10;

    private static readonly Brush None = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    private readonly Dictionary<GuideJump, Button> _chips = [];
    private GuideViewModel? _guide;
    private double _room;
    private bool _isWide = true;
    private bool _isFocusInPanel;
    // What had the focus when the details opened: it gets it back when they close.
    private Control? _opener;

    public GuideView()
    {
        InitializeComponent();
        Panel.CloseCommand = new RelayCommand(() => ClosePanel(hadFocus: true));
        Panel.CloseText = AppText.Get("web.tv.guide.closeDetails");
        Panel.Hint = AppText.Get("web.tv.guide.keyboardHint");
        Places.Child = NewPlaces();
        GotFocus += (_, e) => _isFocusInPanel = e.OriginalSource is DependencyObject element && IsIn(element, PanelFrame);
        LosingFocus += (_, e) =>
        {
            // Out of the guide, to the page's search say. Not when the panel itself goes, which hands its focus on to anything.
            if (_guide is { IsRoomy: true } && e.NewFocusedElement is { } next && !IsIn(next, this))
            {
                _isFocusInPanel = false;
            }
        };
    }

    /// <summary>The page the guide is on.</summary>
    public LiveTvViewModel? Live
    {
        get => (LiveTvViewModel?)GetValue(LiveProperty);
        set => SetValue(LiveProperty, value);
    }

    /// <summary>Takes the room there is: from its own top down to the lower edge of the window.</summary>
    internal void FillHeight(double height)
    {
        _room = height;
        Fit();
    }

    /// <summary>Gives the focus to where the keyboard is in the grid, else to the guide's first button.</summary>
    internal void FocusGrid(FocusState state)
    {
        if (!Rows.FocusGrid(state))
        {
            NowChip.Focus(state);
        }
    }

    /// <summary>
    /// A remote's Back puts the details beside the grid away before it leaves the page. The mouse's and Alt+Left lead back at once:
    /// the details are not over anything.
    /// </summary>
    internal bool ClosesByKey()
    {
        if (_guide is not { ShowsPanel: true } || XamlRoot is null || FocusManager.GetFocusedElement(XamlRoot) is not Control { FocusState: FocusState.Keyboard } focused
            || !IsIn(focused, this))
        {
            return false;
        }
        ClosePanel(IsIn(focused, PanelFrame));
        return true;
    }

    private void OnLiveChanged(LiveTvViewModel? old)
    {
        old?.PropertyChanged -= OnLivePropertyChanged;
        Live?.PropertyChanged += OnLivePropertyChanged;
        Follow(Live?.Guide);
    }

    private void OnLivePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LiveTvViewModel.Guide))
        {
            Follow(Live?.Guide);
        }
        else if (e.PropertyName == nameof(LiveTvViewModel.HasSearch))
        {
            Fit();
        }
    }

    private void Follow(GuideViewModel? guide)
    {
        if (ReferenceEquals(guide, _guide))
        {
            return;
        }
        if (_guide is { } old)
        {
            old.PropertyChanged -= OnGuidePropertyChanged;
            old.Jumps.CollectionChanged -= OnJumpsChanged;
        }
        _guide = guide;
        if (guide is not null)
        {
            guide.PropertyChanged += OnGuidePropertyChanged;
            guide.Jumps.CollectionChanged += OnJumpsChanged;
        }
        Fit();
        ShowChips();
    }

    private void OnGuidePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The panel goes as the window narrows: a focus in it goes to the bar's Details, which stands in for it.
        if (e.PropertyName == nameof(GuideViewModel.IsRoomy) && _guide is { IsRoomy: false } && _isFocusInPanel)
        {
            _isFocusInPanel = false;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!BarDetails.Focus(FocusState.Programmatic))
                {
                    FocusGrid(FocusState.Programmatic);
                }
            });
        }
        else if (e.PropertyName == nameof(GuideViewModel.IsDetailsOpen) && _guide is { IsDetailsOpen: true })
        {
            _opener = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as Control : null;
        }
        else if (e.PropertyName == nameof(GuideViewModel.DayText) && _guide is { DayText.Length: > 0 } guide)
        {
            Announcer.Announce(this, guide.DayText, "GuideDay");
        }
    }

    private void OnToolbarSizeChanged(object sender, SizeChangedEventArgs e) => Fit();

    private void Fit()
    {
        if (XamlRoot is not { } root || Toolbar.ActualWidth <= 0)
        {
            return;
        }
        double width = Toolbar.ActualWidth;
        bool isLow = root.Size.Height <= LowHeight;
        _isWide = root.Size.Width >= WideWidth && !isLow;
        _guide?.SetRoomy(root.Size.Width >= RoomyWidth && !isLow);

        ColorText.Visibility = CompactText.Visibility = Shown(width >= WidthForLabels);
        BarWatchText.Visibility = BarDetailsText.Visibility = Shown(root.Size.Width >= WideWidth);
        BarHeading.MaxLines = isLow ? 1 : 2;
        Bar.Padding = isLow ? new Thickness(8, 4, 8, 4) : new Thickness(10);
        LongDay.Visibility = Shown(_isWide);
        ShortDay.Visibility = ClockButton.Visibility = Shown(!_isWide);
        foreach (var (jump, chip) in _chips)
        {
            chip.Visibility = Shown(_isWide || jump.IsTomorrow);
        }
        bool isOneLine = width >= WidthForOneLine || (!_isWide && width >= WidthForShortLine);
        Grid.SetRow(Tools, isOneLine ? 0 : 1);
        Grid.SetColumn(Tools, isOneLine ? 1 : 0);
        Grid.SetColumnSpan(Tools, isOneLine ? 1 : 2);
        Grid.SetColumnSpan(Times, isOneLine ? 1 : 2);
        Toolbar.RowSpacing = isOneLine ? 0 : 6;

        Rows.IsShort = isLow;
        Root.Spacing = isLow ? 4 : 12;
        Workspace.MinHeight = isLow ? LeastHeightLow : Live?.HasSearch == true ? LeastHeightSearching : LeastHeight;
        double height = Math.Floor(_room - Toolbar.ActualHeight - Root.Spacing);
        Workspace.Height = _room > 0 ? Math.Max(Workspace.MinHeight, height) : double.NaN;
    }

    private void OnJumpsChanged(object? sender, NotifyCollectionChangedEventArgs e) => ShowChips();

    private void ShowChips()
    {
        foreach (var (jump, chip) in _chips)
        {
            jump.PropertyChanged -= OnJumpChanged;
            Times.Children.Remove(chip);
        }
        _chips.Clear();
        foreach (var jump in _guide?.Jumps ?? [])
        {
            var chip = new Button { Style = (Style)Resources["GuideChipStyle"], Command = _guide!.JumpCommand, CommandParameter = jump };
            jump.PropertyChanged += OnJumpChanged;
            _chips.Add(jump, chip);
            Times.Children.Insert(Times.Children.IndexOf(LaterButton), chip);
            ShowChip(jump, chip);
        }
    }

    private void OnJumpChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is GuideJump jump && _chips.TryGetValue(jump, out var chip))
        {
            ShowChip(jump, chip);
        }
    }

    private void ShowChip(GuideJump jump, Button chip)
    {
        chip.Content = jump.Text;
        (chip.Background, chip.Foreground) = (Fill(jump.IsActive), Ink(jump.IsActive));
        chip.Visibility = Shown(_isWide || jump.IsTomorrow);
        AutomationProperties.SetItemStatus(chip, Status(jump.IsActive));
    }

    private void OnClockClick(object sender, RoutedEventArgs e)
    {
        if (_guide is not { } guide)
        {
            return;
        }
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        foreach (var jump in guide.Jumps)
        {
            menu.Items.Add(new MenuFlyoutItem { Text = jump.Text, Command = guide.JumpCommand, CommandParameter = jump });
        }
        menu.ShowAt((FrameworkElement)sender);
    }

    // What the programs are tinted by. By type, every type is named beside its color: a color is never the only thing that says it.
    private void OnColorClick(object sender, RoutedEventArgs e)
    {
        if (_guide is not { } guide)
        {
            return;
        }
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        foreach (var (by, text) in new[]
        {
            (GuideColorBy.Type, AppText.Get("web.tv.guide.colorBy.type")), (GuideColorBy.Channel, AppText.Get("web.tv.guide.colorBy.channel")),
            (GuideColorBy.None, AppText.Get("web.tv.guide.colorBy.none")),
        })
        {
            var item = new RadioMenuFlyoutItem { Text = text, GroupName = "GuideColorBy", IsChecked = guide.ColorBy == by };
            item.Click += (_, _) => guide.ColorProgramsCommand.Execute(by);
            menu.Items.Add(item);
        }
        if (guide.ColorBy == GuideColorBy.Type)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            foreach (string kind in TvProgramKinds.All)
            {
                // Only to be read: the keyboard and the mouse pass it over.
                menu.Items.Add(new MenuFlyoutItem
                {
                    Text = TvText.KindName(kind) ?? kind, FontSize = 12, IsHitTestVisible = false, IsTabStop = false,
                    Icon = new FontIcon { Glyph = "\uE73B", FontSize = 12, Foreground = TvLook.Accent(TvChannelColors.ForKind(kind)) },
                });
            }
        }
        menu.ShowAt((FrameworkElement)sender);
    }

    private void OnMatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GuideMatch match })
        {
            _guide?.ShowMatchCommand.Execute(match);
        }
    }

    private void OnPanelToggleClick(object sender, RoutedEventArgs e)
    {
        _guide?.ToggleDetailsCommand.Execute(null);
        // Opened from here, the details give the focus back to here.
        _opener = PanelToggle;
    }

    // The ✕ goes with the panel, so the focus always moves on: to what opened the details, else to the grid.
    private void ClosePanel(bool hadFocus)
    {
        var state = XamlRoot is { } root && FocusManager.GetFocusedElement(root) is Control { FocusState: FocusState.Keyboard } ? FocusState.Keyboard : FocusState.Programmatic;
        var opener = _opener;
        _opener = null;
        _isFocusInPanel = false;
        _guide?.CloseDetailsCommand.Execute(null);
        if (hadFocus && !(opener is { IsLoaded: true } && opener.Focus(state)) && !Rows.FocusGrid(state))
        {
            PanelToggle.Focus(state);
        }
    }

    // The places of ten rows while the first are read.
    private static StackPanel NewPlaces()
    {
        var places = new StackPanel { Spacing = 8 };
        for (int i = 0; i < PlaceCount; i++)
        {
            places.Children.Add(new Border { Height = 48, CornerRadius = new CornerRadius(8), Background = TvLook.Solid(TvLook.Secondary) });
        }
        places.Loaded += (_, _) => SkeletonPulse.Start(places);
        return places;
    }

    private static bool IsIn(DependencyObject element, DependencyObject around)
    {
        for (var at = element; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (ReferenceEquals(at, around))
            {
                return true;
            }
        }
        return false;
    }

    public Brush Fill(bool isChosen) => Resource(isChosen ? "SiloPrimaryBrush" : "SiloSurfaceRaisedBrush");

    public Brush Ink(bool isChosen) => Resource(isChosen ? "SiloOnPrimaryBrush" : "SiloMutedBrush");

    public Brush ToolFill(bool isOn) => isOn ? Resource("SiloPrimaryBrush") : None;

    public Brush ToolInk(bool isOn) => Resource(isOn ? "SiloOnPrimaryBrush" : "SiloForegroundBrush");

    public string Status(bool isChosen) => SettingsSwatches.Status(isChosen);

    public double Seen(bool isReady) => isReady ? 1 : 0;

    public Visibility HasText(string text) => Shown(text.Length > 0);

    public Visibility Checks(bool isPartial, bool hasError) => Shown(isPartial && !hasError);

    public Visibility Fails(bool hasError, bool isSearchRefused) => Shown(hasError && !isSearchRefused);

    public Visibility ShowsPanel(bool isShown, bool isReady) => Shown(isShown && isReady);

    // A play mark for a program or a run of short ones; without one, the channel is watched for what may come.
    public string WatchGlyph(bool isScheduled) => isScheduled ? "\uF5B0" : "\uE823";

    public string AfterName(string times) => times.Length > 0 ? TvText.Separator + times : "";

    private static Visibility Shown(bool isShown) => isShown ? Visibility.Visible : Visibility.Collapsed;

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];
}
