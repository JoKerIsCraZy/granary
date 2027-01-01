using System.ComponentModel;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>One library; the parameter is its id. The page is kept: a visit of the same library keeps its state.</summary>
public sealed partial class LibraryPage : Page, IKeptPage
{
    private readonly Dictionary<LibrarySortOption, RadioMenuFlyoutItem> _sortItems = [];
    private bool _isSortMenuStale;
    private double _shelvesOffset;

    public LibraryPage()
    {
        ViewModel = App.Services.GetRequiredService<LibraryViewModel>();
        InitializeComponent();
        BuildSortMenu();

        ViewModel.LibraryChanged += (_, _) =>
        {
            _shelvesOffset = 0;
            ScrollToTop(RecommendedScroller, LibraryScroller, CollectionsScroller);
        };
        ViewModel.Browse.Grid.Restarted += (_, _) => ScrollToTop(LibraryScroller);
        ViewModel.Browse.JumpRequested += (_, position) => BrowseGrid.ScrollToIndex(position);
        // The sorts follow the library's type and the server's rating sources. Picking a sort can change them, and the rating
        // sources can arrive while the menu is open: the menu is built again once it is closed, never under the viewer.
        ViewModel.Browse.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LibraryBrowseViewModel.SortOptions))
            {
                _isSortMenuStale = true;
                DispatcherQueue.TryEnqueue(RebuildSortMenuIfClosed);
            }
        };
        ViewModel.Collections.PropertyChanged += OnCollectionsPropertyChanged;
    }

    public LibraryViewModel ViewModel { get; }

    public async void Arrive(NavigationMode mode, object? parameter, XamlRoot? window)
    {
        ViewModel.DisplayScale = (window ?? XamlRoot)?.RasterizationScale ?? 1;
        try
        {
            await ViewModel.ActivateAsync(parameter as string);
        }
        catch (Exception ex)
        {
            // An async void handler must not throw; the page shows what it reached.
            App.Services.GetRequiredService<ILogger<LibraryPage>>().LogError(ex, "Could not show a library");
        }
    }

    public void Leave() => ViewModel.Deactivate();

    // Instance methods because x:Bind function bindings call them on the page.
    public Visibility ShowTab(bool isReady, bool isSelected) => isReady && isSelected ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowBoth(bool first, bool second) => first && second ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowFirstOnly(bool first, bool second) => first && !second ? Visibility.Visible : Visibility.Collapsed;

    public bool Not(bool value) => !value;

    public ScrollViewer ScrollerOf(LibraryTab tab) => tab switch
    {
        LibraryTab.Library => LibraryScroller,
        LibraryTab.Collections => CollectionsScroller,
        _ => RecommendedScroller,
    };

    public string HeadingName(string libraryName) => libraryName.Length > 0
        ? AppText.Get("granary.library.headingName", ("name", libraryName))
        : AppText.Get("web.library.page.titleFallback");

    public string SortName(string label) => AppText.Get("granary.library.sortName", ("sort", label));

    public string OrderName(string label) => AppText.Get("granary.library.orderName", ("order", label));

    private void BuildSortMenu()
    {
        _sortItems.Clear();
        SortMenu.Items.Clear();
        foreach (var option in ViewModel.Browse.SortOptions)
        {
            var item = new RadioMenuFlyoutItem
            {
                Text = option.Label,
                GroupName = "LibrarySort",
                Command = ViewModel.Browse.SetSortCommand,
                CommandParameter = option,
                IsChecked = option == ViewModel.Browse.Sort,
            };
            _sortItems[option] = item;
            SortMenu.Items.Add(item);
        }
    }

    private void RebuildSortMenuIfClosed()
    {
        if (_isSortMenuStale && !SortMenu.IsOpen)
        {
            _isSortMenuStale = false;
            BuildSortMenu();
        }
    }

    private void OnSortMenuClosed(object sender, object e) => DispatcherQueue.TryEnqueue(RebuildSortMenuIfClosed);

    // A menu opened before a queued rebuild ran shows the new sorts already.
    private void OnSortMenuOpening(object sender, object e)
    {
        if (_isSortMenuStale)
        {
            _isSortMenuStale = false;
            BuildSortMenu();
        }
        foreach (var (option, item) in _sortItems)
        {
            item.IsChecked = option == ViewModel.Browse.Sort;
        }
    }

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag } && Enum.TryParse<LibraryTab>(tag, out var tab) && tab != ViewModel.SelectedTab)
        {
            ViewModel.SelectTabCommand.Execute(tab);
        }
    }


    // Opening a collection starts at the top of its titles; closing it returns to where the shelves were.
    // The focused card or Back button is hidden by the switch, so the keyboard focus moves along with it.
    private void OnCollectionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LibraryCollectionsViewModel.OpenCollection))
        {
            return;
        }
        var focused = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
        if (ViewModel.Collections.IsCollectionOpen)
        {
            _shelvesOffset = CollectionsScroller.VerticalOffset;
            ScrollToTop(CollectionsScroller);
            if (IsWithin(focused, CollectionsScroller))
            {
                DispatcherQueue.TryEnqueue(() => BackToCollectionsButton.Focus(FocusState.Programmatic));
            }
        }
        else
        {
            bool moveFocus = ReferenceEquals(focused, BackToCollectionsButton);
            // Read when it runs: a library change resets the offset after this was queued.
            DispatcherQueue.TryEnqueue(() =>
            {
                CollectionsScroller.ChangeView(null, _shelvesOffset, null, disableAnimation: true);
                if (moveFocus)
                {
                    CollectionsTabButton.Focus(FocusState.Programmatic);
                }
            });
        }
    }

    private static bool IsWithin(DependencyObject? element, DependencyObject ancestor)
    {
        for (var current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }
        return false;
    }

    private static void ScrollToTop(params ScrollViewer[] scrollers)
    {
        foreach (var scroller in scrollers)
        {
            scroller.ChangeView(null, 0, null, disableAnimation: true);
        }
    }
}
