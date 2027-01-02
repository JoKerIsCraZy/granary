using System.Globalization;
using Granary.Core.Abstractions;
using Granary.Core.Navigation;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>
/// Favorites, Watchlist or History, the parameter being the list's source (<c>favorites</c>, <c>watchlist</c>, <c>history</c>);
/// or a collection's titles, the parameter being a <see cref="CollectionRouteParameter"/>. The watchlist can have two tabs.
/// </summary>
public sealed partial class PersonalListPage : Page
{
    private readonly Dictionary<ListMediaScope, RadioMenuFlyoutItem> _scopeItems = [];
    private readonly List<(LibrarySortOption? Option, RadioMenuFlyoutItem Item)> _sortItems = [];

    public PersonalListPage()
    {
        ViewModel = App.Services.GetRequiredService<PersonalListViewModel>();
        InitializeComponent();
        BuildMenus();
        ViewModel.Grid.Restarted += (_, _) => Scroller.ChangeView(null, 0, null, disableAnimation: true);
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PersonalListViewModel.CollectionBackdrop))
            {
                SizeHero();
            }
        };
        Scroller.SizeChanged += (_, _) => SizeHero();
        Hero.SizeChanged += (_, e) => PlaceBackdrop(e.NewSize.Height);
    }

    public PersonalListViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.DisplayScale = XamlRoot?.RasterizationScale ?? 1;
        try
        {
            await (e.Parameter is CollectionRouteParameter collection
                ? ViewModel.ShowCollectionAsync(collection)
                : ViewModel.ActivateAsync(e.Parameter as string));
        }
        catch (Exception ex)
        {
            // An async void handler must not throw; failed requests are already shown by the grid.
            App.Services.GetRequiredService<ILogger<PersonalListPage>>().LogError(ex, "A list could not be shown");
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel.Deactivate();
        base.OnNavigatedFrom(e);
    }

    private void SizeHero() => Hero.MinHeight = CollectionHeroLayout.MinHeight(Scroller.ActualHeight, ViewModel.CollectionBackdrop is not null);

    // From the page's top, over the padding above the hero, to behind the menus under it.
    private void PlaceBackdrop(double heroHeight) =>
        Backdrop.Height = ((Thickness)Application.Current.Resources["SiloPagePadding"]).Top + heroHeight + CollectionHeroLayout.BackdropBelow;

    // Instance methods because x:Bind function bindings call them on the page.
    public bool Not(bool value) => !value;

    public Visibility Both(bool first, bool second) => first && second ? Visibility.Visible : Visibility.Collapsed;

    public Visibility FirstOnly(bool first, bool second) => first && !second ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Unless(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>A removal's word: muted, or the web's destructive red when it failed.</summary>
    public Microsoft.UI.Xaml.Media.Brush NoticeBrush(bool failed) => failed
        ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0xEF, 0x44, 0x44))
        : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SiloMutedBrush"];

    // The web's ConfirmDialog: what goes, then Remove or Cancel; the panel says how the removal went.
    private async void OnRemoveSelectedClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = ViewModel.RemovalTitle,
            Content = new TextBlock { Text = ViewModel.RemovalDescription, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = AppText.Get("web.catalog.page.removeConfirm"),
            CloseButtonText = AppText.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        try
        {
            if (await dialog.ShowLocalizedAsync() == ContentDialogResult.Primary)
            {
                await ViewModel.RemoveSelectedCommand.ExecuteAsync(null);
            }
        }
        catch (Exception ex)
        {
            // async void: nothing may escape. A refused removal is the panel's to say; this is anything else.
            App.Services.GetRequiredService<ILogger<PersonalListPage>>().LogError(ex, "Watch history could not be removed");
        }
    }

    /// <summary>"Not in your library yet, 3 titles, some need attention", as the web reads the tab out.</summary>
    public string TitlesTabName(int count, bool needsAttention) =>
        AppText.Get("granary.watchlist.titlesTabName", ("count", count), ("attention", needsAttention ? "yes" : "no"));

    /// <summary>
    /// "18 results", as the web's under the title; a blank line until the count is known, and on the watchlist's second tab,
    /// whose titles it does not count.
    /// </summary>
    public string CountLine(bool showsLibrary, bool ready, bool empty, int total) =>
        showsLibrary && (ready || empty) ? AppText.Get("web.catalog.page.resultCount", ("count", total), ("shown", AppText.Number(total))) : " ";

    /// <summary>"36 titles" after a collection's menus; nothing until the count is known.</summary>
    public string TitleCount(bool ready, bool empty, int total) =>
        ready || empty ? AppText.Get("web.catalog.page.titleCount", ("count", total), ("shown", AppText.Number(total))) : "";

    public string ScopeName(string label) => AppText.Get("granary.lists.scopeName", ("scope", label));

    public string SortName(string label) => AppText.Get("granary.library.sortName", ("sort", label));

    public string OrderName(string label) => AppText.Get("granary.library.orderName", ("order", label));

    private void BuildMenus()
    {
        foreach (var scope in ViewModel.Scopes)
        {
            var item = new RadioMenuFlyoutItem { Text = scope.Label, GroupName = "ListScope", Command = ViewModel.SetScopeCommand, CommandParameter = scope };
            _scopeItems[scope] = item;
            ScopeMenu.Items.Add(item);
        }
        // The list's own order first; its label is the list's, so it is set when the menu opens.
        AddSort(null);
        foreach (var option in ViewModel.SortOptions)
        {
            AddSort(option);
        }
    }

    private void AddSort(LibrarySortOption? option)
    {
        var item = new RadioMenuFlyoutItem { Text = option?.Label ?? "", GroupName = "ListSort", Command = ViewModel.SetSortCommand, CommandParameter = option };
        _sortItems.Add((option, item));
        SortMenu.Items.Add(item);
    }

    private void OnLibraryTabChecked(object sender, RoutedEventArgs e) => ViewModel.ShowLibraryTabCommand.Execute(null);

    private void OnTitlesTabChecked(object sender, RoutedEventArgs e) => ViewModel.ShowTitlesTabCommand.Execute(null);

    private void OnScopeMenuOpening(object sender, object e)
    {
        foreach (var (scope, item) in _scopeItems)
        {
            item.IsChecked = scope == ViewModel.Scope;
        }
    }

    private void OnSortMenuOpening(object sender, object e)
    {
        foreach (var (option, item) in _sortItems)
        {
            if (option is null)
            {
                item.Text = ViewModel.SourceOrderLabel;
            }
            item.IsChecked = option == ViewModel.Sort;
        }
    }
}
