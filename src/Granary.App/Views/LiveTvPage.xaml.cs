using System.ComponentModel;
using Granary.App.Controls;
using Granary.App.Controls.LiveTv;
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

/// <summary>Live TV: what the profile's channels show now.</summary>
public sealed partial class LiveTvPage : Page, IPageOverlay
{
    // The web's breakpoints of its page: narrower, buttons show their pictures alone and the filters take two lines.
    private const double WidthForLabels = 1024;
    private const double WidthForPicker = 640;
    private const double WidthForOneLine = 820;
    private const double WidthForSearchBeside = 620;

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

    public event EventHandler? OverlayChanged;

    public bool IsOverlayOpen => ViewModel.Details is not null;

    bool IPageOverlay.CloseOverlay()
    {
        if (!IsOverlayOpen)
        {
            return false;
        }
        ViewModel.CloseDetailsCommand.Execute(null);
        return true;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.PropertyChanged += OnViewModelChanged;
        if (e.NavigationMode != NavigationMode.Back)
        {
            Scroller.ChangeView(null, 0, null, disableAnimation: true);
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
        else if (e.PropertyName == nameof(LiveTvViewModel.Details))
        {
            OverlayChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // Labels go first as the page narrows, then the filters take a second line, then the search.
    private void OnBodySizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = e.NewSize.Width - Body.Padding.Left - Body.Padding.Right;
        var labels = width >= WidthForLabels ? Visibility.Visible : Visibility.Collapsed;
        HideText.Visibility = ManageText.Visibility = CardsText.Visibility = ShelvesText.Visibility = ListText.Visibility = labels;
        PickerText.Visibility = width >= WidthForPicker ? Visibility.Visible : Visibility.Collapsed;
        SearchArea.Width = width >= WidthForLabels ? 320 : 240;
        PlaceBeside(SearchArea, width >= WidthForSearchBeside);
        PlaceBeside(Tools, width >= WidthForOneLine);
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
        if (ViewModel is { ShowsControls: true, Details: null })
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

    private void OnSheetFocusLost(object? sender, EventArgs e) => AllChip.Focus(FocusState.Programmatic);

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

    // While they load too, as their places; behind the shelves only when there are channels in none of them.
    public Visibility ShowsChannels(LibraryLoadState state, bool showsOtherShelf, bool isShelved) =>
        isShelved ? showsOtherShelf ? Visibility.Visible : Visibility.Collapsed
        : state is LibraryLoadState.Idle or LibraryLoadState.Loading or LibraryLoadState.Ready ? Visibility.Visible : Visibility.Collapsed;

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];
}
