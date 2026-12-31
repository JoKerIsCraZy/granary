using System.ComponentModel;
using Granary.App.Controls;
using Granary.App.Controls.LiveTv;
using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace Granary.App.Views;

/// <summary>Live TV: the schedule of the profile's channels, or what they show now.</summary>
public sealed partial class LiveTvPage : Page, IPageOverlay, IWantsRoom
{
    // The web's breakpoints of its page: narrower, buttons show their pictures alone and the filters take two lines.
    private const double WidthForLabels = 1024;
    private const double WidthForPicker = 640;
    private const double WidthForOneLine = 820;

    // A view without its text: the button's padding, the icon and the gap after it.
    private const double ViewChrome = 24 + 16 + 6;

    // Under the channels; the guide goes down to the web's gutter.
    private const double RoomBelow = 48;
    private const double RoomBelowGuide = 32;

    private static readonly Brush None = new SolidColorBrush(Colors.Transparent);

    public LiveTvPage()
    {
        ViewModel = App.Services.GetRequiredService<LiveTvViewModel>();
        InitializeComponent();
        SearchBox.MaxLength = LiveTvApi.MaxSearch;
    }

    public LiveTvViewModel ViewModel { get; }

    /// <summary>"Live TV is not available", with the page's name.</summary>
    public string UnavailableTitle => AppText.Get("web.tv.unavailable.title", ("label", AppText.Get("web.tv.title")));

    public event EventHandler? WantsRoomChanged;

    /// <summary>The guide takes the sidebar's room, as on the web.</summary>
    public bool WantsRoom => ViewModel.IsFullGuide;

    public event EventHandler? OverlayChanged;

    public bool IsOverlayOpen => Sheet.IsOpen || GuideSheet.IsOpen;

    bool IPageOverlay.CloseOverlay()
    {
        if (ViewModel.Details is not null)
        {
            ViewModel.CloseDetailsCommand.Execute(null);
            return true;
        }
        if (ViewModel.Guide is { IsSheetOpen: true } guide)
        {
            guide.CloseDetailsCommand.Execute(null);
            return true;
        }
        return ViewModel.IsFullGuide && FullGuide.ClosesByKey();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.PropertyChanged += OnViewModelChanged;
        if (e.NavigationMode != NavigationMode.Back)
        {
            Scroller.ChangeView(null, 0, null, disableAnimation: true);
            if (e.Parameter is LiveTvGuideRouteParameter guide)
            {
                ViewModel.OpenGuide(guide);
            }
            else if (e.Parameter is LiveTvOnNowRouteParameter channels)
            {
                ViewModel.OpenOnNow(channels);
            }
        }
        try
        {
            await ViewModel.ActivateAsync();
        }
        catch (Exception ex)
        {
            // An async void handler must not throw; failed requests are already shown by the page.
            Logger.LogError(ex, "Live TV could not be shown");
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelChanged;
        ViewModel.Deactivate();
        base.OnNavigatedFrom(e);
    }

    private static ILogger Logger => App.Services.GetRequiredService<ILogger<LiveTvPage>>();

    // What changes on the page away from where the viewer is, said by a screen reader.
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LiveTvViewModel.Notice) && ViewModel.HasNotice)
        {
            Announcer.Announce(this, ViewModel.Notice, "LiveTvNotice");
        }
        else if (e.PropertyName == nameof(LiveTvViewModel.State) && ViewModel.IsEmpty)
        {
            Announcer.Announce(this, ViewModel.EmptyTitle, "LiveTvEmpty");
        }
        else if (e.PropertyName == nameof(LiveTvViewModel.IsFullGuide))
        {
            FillWindow();
            WantsRoomChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // The guide takes the window down to its lower edge, and scrolls in itself. On Now is as long as it is, and the page scrolls.
    private void FillWindow()
    {
        Body.Padding = new Thickness(48, 32, 48, ViewModel.IsFullGuide ? RoomBelowGuide : RoomBelow);
        if (ViewModel.IsFullGuide && FullGuide.Visibility == Visibility.Visible && Scroller.ViewportHeight > 0)
        {
            double top = Body.Padding.Top + AboveGuide.ActualHeight + Body.Spacing;
            FullGuide.FillHeight(Scroller.ActualHeight - top - RoomBelowGuide);
        }
    }

    private void OnScrollerSizeChanged(object sender, SizeChangedEventArgs e) => FillWindow();

    // The page's own size does not tell of it: it stays as high as the window while a part over a short guide goes.
    private void OnAboveGuideSizeChanged(object sender, SizeChangedEventArgs e) => FillWindow();

    // The header or one of its texts got another size: it may fit otherwise.
    private void OnHeaderSizeChanged(object sender, SizeChangedEventArgs e) => PlaceHeader();

    private double PageWidth => Body.ActualWidth - Body.Padding.Left - Body.Padding.Right;

    // The search and the views stand beside the title, under it, or each on a line of its own, by the room their texts leave.
    private void PlaceHeader()
    {
        if (PageWidth <= 0 || FullGuideText.DesiredSize.Width == 0)
        {
            // Not laid out yet, or a page without its controls.
            return;
        }
        // A horizontal StackPanel measures its texts without a limit, so these are their whole widths also while they are cut.
        double fullGuide = FullGuideText.DesiredSize.Width + ViewChrome;
        double onNow = OnNowText.DesiredSize.Width + ViewChrome;
        double around = ViewSwitch.Padding.Left + ViewSwitch.Padding.Right + ViewSwitch.BorderThickness.Left + ViewSwitch.BorderThickness.Right;
        double title = DayLine.Children.Sum(part => part.DesiredSize.Width);
        var fit = LiveTvHeaderFit.At(PageWidth, title, fullGuide + onNow + around);
        PlaceBeside(SearchArea, fit.IsBesideTitle);
        SearchArea.HorizontalAlignment = fit.IsBesideTitle ? HorizontalAlignment.Right : fit.IsOneLine ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        SearchArea.ColumnSpacing = fit.IsOneLine ? LiveTvHeaderFit.Gap : 0;
        SearchArea.RowSpacing = fit.IsOneLine ? 0 : LiveTvHeaderFit.Gap;
        SearchColumn.Width = fit.IsOneLine ? new GridLength(fit.SearchWidth) : new GridLength(1, GridUnitType.Star);
        Grid.SetRow(ViewSwitch, fit.IsOneLine ? 0 : 1);
        Grid.SetColumn(ViewSwitch, fit.IsOneLine ? 1 : 0);
        FullGuideColumn.Width = fit.IsOneLine ? GridLength.Auto : new GridLength(fullGuide, GridUnitType.Star);
        OnNowColumn.Width = fit.IsOneLine ? GridLength.Auto : new GridLength(onNow, GridUnitType.Star);
    }

    // Labels go first as the page narrows, then the filters take a second line; the header goes by its texts.
    private void OnBodySizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = PageWidth;
        var labels = width >= WidthForLabels ? Visibility.Visible : Visibility.Collapsed;
        HideText.Visibility = ManageText.Visibility = CardsText.Visibility = ShelvesText.Visibility = ListText.Visibility = labels;
        PickerText.Visibility = width >= WidthForPicker ? Visibility.Visible : Visibility.Collapsed;
        PlaceHeader();
        PlaceBeside(Tools, width >= WidthForOneLine);
        FillWindow();
    }

    private static void PlaceBeside(FrameworkElement element, bool isBeside)
    {
        ((Grid)element.Parent).RowSpacing = isBeside ? 0 : 8;
        Grid.SetRow(element, isBeside ? 0 : 1);
        Grid.SetColumn(element, isBeside ? 1 : 0);
        Grid.SetColumnSpan(element, isBeside ? 1 : 2);
        element.HorizontalAlignment = isBeside ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    }

    private void OnFocusSearchAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        // The details lie over the search box, those of the guide too.
        if (ViewModel is { ShowsControls: true, Details: null } && !GuideSheet.IsOpen)
        {
            args.Handled = true;
            SearchBox.Focus(FocusState.Keyboard);
            SearchBox.SelectAll();
        }
    }

    private void OnSearchBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // Esc empties the box first, as a search box of the web's does; empty, it is the page's.
        if (e.Key == VirtualKey.Escape && ViewModel.HasSearch)
        {
            e.Handled = true;
            ViewModel.ClearSearchCommand.Execute(null);
        }
    }

    private void OnClearSearchClick(object sender, RoutedEventArgs e)
    {
        ViewModel.ClearSearchCommand.Execute(null);
        SearchBox.Focus(FocusState.Programmatic);
    }

    private void OnFullGuideClick(object sender, RoutedEventArgs e) => ViewModel.SetViewCommand.Execute(LiveTvView.FullGuide);

    private void OnOnNowClick(object sender, RoutedEventArgs e) => ViewModel.SetViewCommand.Execute(LiveTvView.OnNow);

    private void OnCardsClick(object sender, RoutedEventArgs e) => ViewModel.SetLayoutCommand.Execute(OnNowLayout.Cards);

    private void OnShelvesClick(object sender, RoutedEventArgs e) => ViewModel.SetLayoutCommand.Execute(OnNowLayout.Shelves);

    private void OnListClick(object sender, RoutedEventArgs e) => ViewModel.SetLayoutCommand.Execute(OnNowLayout.List);

    // The kinds the guide colors by, each beside its color (the web's ProgramTypeFilter.tsx).
    private void OnKindClick(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        menu.Items.Add(KindItem(null, AppText.Get("web.tv.typeFilter.all")));
        menu.Items.Add(new MenuFlyoutSeparator());
        foreach (string kind in TvProgramKinds.All)
        {
            menu.Items.Add(KindItem(kind, TvText.KindName(kind) ?? kind));
        }
        menu.ShowAt((FrameworkElement)sender);
    }

    private RadioMenuFlyoutItem KindItem(string? kind, string text)
    {
        var item = new RadioMenuFlyoutItem { Text = text, GroupName = "LiveTvKind", IsChecked = ViewModel.Kind == kind };
        if (kind is not null)
        {
            item.Icon = new FontIcon { Glyph = "\uE73B", FontSize = 12, Foreground = TvLook.Accent(TvChannelColors.ForKind(kind)) };
        }
        item.Click += (_, _) => ViewModel.ChooseKindCommand.Execute(kind);
        return item;
    }

    private async void OnZoneClick(object sender, RoutedEventArgs e) => await ShowDialogAsync(root => LiveTvDialogs.ChooseTimeZoneAsync(root, ViewModel.NewTimeZone()));

    private async void OnPickerClick(object sender, RoutedEventArgs e) => await ShowDialogAsync(root => LiveTvDialogs.PickAsync(root, ViewModel.NewPicker()));

    private async void OnManageCollectionsClick(object sender, RoutedEventArgs e) =>
        await ShowDialogAsync(root => LiveTvDialogs.ManageCollectionsAsync(root, ViewModel.NewCollections()));

    private async Task ShowDialogAsync(Func<XamlRoot, Task> show)
    {
        try
        {
            if (XamlRoot is { } root)
            {
                await show(root);
            }
        }
        catch (Exception ex)
        {
            // Behind a click: nothing may escape.
            Logger.LogError(ex, "A dialog of Live TV failed");
        }
    }

    private void OnSheetOpenChanged(object? sender, EventArgs e) => OverlayChanged?.Invoke(this, EventArgs.Empty);

    private void OnSheetFocusLost(object? sender, EventArgs e) => AllChip.Focus(FocusState.Programmatic);

    private void OnGuideSheetFocusLost(object? sender, EventArgs e) => FullGuide.FocusGrid(FocusState.Programmatic);

    public Brush Fill(bool isChosen) => Resource(isChosen ? "SiloPrimaryBrush" : "SiloSurfaceRaisedBrush");

    public Brush LayoutFill(bool isChosen) => isChosen ? Resource("SiloPrimaryBrush") : None;

    public Brush Ink(bool isChosen) => Resource(isChosen ? "SiloOnPrimaryBrush" : "SiloMutedBrush");

    public Brush NoticeBrush(bool isFailure) => Resource(isFailure ? "SiloDestructiveBrush" : "SiloForegroundBrush");

    public string Status(bool isChosen) => SettingsSwatches.Status(isChosen);

    public string Star(bool isFilled) => OnNowMenu.StarGlyph(isFilled);

    public string Count(int? count) => count is { } known ? AppText.Number(known) : "";

    public Visibility HasCount(int? count) => count is null ? Visibility.Collapsed : Visibility.Visible;

    // "All, 120", for a screen reader.
    public string Counted(string key, int? count) => count is { } known ? $"{AppText.Get(key)}, {AppText.Number(known)}" : AppText.Get(key);

    public Visibility HasText(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Fails(bool hasError, bool isSearchRefused) => hasError && !isSearchRefused ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Checks(bool isPartial, bool isOnNow) => isPartial && isOnNow ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsGuide(bool isFullGuide, bool showsControls) => isFullGuide && showsControls ? Visibility.Visible : Visibility.Collapsed;

    // Also what says that there is no Live TV, or that it could not be asked for.
    public Visibility ShowsOnNow(bool isFullGuide, bool showsControls) => isFullGuide && showsControls ? Visibility.Collapsed : Visibility.Visible;

    // While they load too, as their places; behind the shelves only when there are channels in none of them.
    public Visibility ShowsChannels(LibraryLoadState state, bool showsOtherShelf, bool isShelved, bool isOnNow) =>
        !isOnNow ? Visibility.Collapsed
        : isShelved ? showsOtherShelf ? Visibility.Visible : Visibility.Collapsed
        : state is LibraryLoadState.Idle or LibraryLoadState.Loading or LibraryLoadState.Ready ? Visibility.Visible : Visibility.Collapsed;

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];
}
