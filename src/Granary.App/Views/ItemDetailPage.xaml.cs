using System.Windows.Input;
using Granary.App.Controls;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>
/// Any catalog item; the navigation parameter is its content id (<see cref="Core.Abstractions.AppRoute.Item"/>). Its Download
/// items follow the app's downloads only while it shows: from <see cref="OnNavigatedTo"/> until it is left or unloads, so the
/// downloads, which live as long as the app, never hold it (<c>ItemDetailDownloadsTests</c>).
/// </summary>
public sealed partial class ItemDetailPage : Page, IArrivalFocus
{
    public ItemDetailPage()
    {
        // Transient and not disposable: the root provider does not keep it alive.
        ViewModel = App.Services.GetRequiredService<ItemDetailViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public ItemDetailViewModel ViewModel { get; }

    Control? IArrivalFocus.ArrivalFocus => Hero.ArrivalFocus;

    /// <summary>A remote's Play anywhere on the page plays the title as its Play does; false while it cannot.</summary>
    internal bool PlayFromKey()
    {
        if (!ViewModel.PlayCommand.CanExecute(null))
        {
            return false;
        }
        ViewModel.PlayCommand.Execute(null);
        return true;
    }

    // Static because x:Bind function bindings in item templates call them without the page.
    public static string SeasonName(string title, string caption, bool isWatched) =>
        isWatched ? $"{title}, {caption}, {AppText.Get("web.item.card.watched")}" : $"{title}, {caption}";

    // The backdrop's placeholder. The view model passes "" for none rather than null: x:Bind skips a function whose
    // argument is null, and a page shown again for another title would keep the last one's picture.
    public static ImageSource? Blur(string hash) => Thumbhashes.Get(hash);

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.DisplayScale = Frame?.XamlRoot?.RasterizationScale ?? 1;
        ViewModel.LoadCommand.Execute(e.Parameter as string);
        // The spoiler switches and the viewer's state from elsewhere, while the page shows.
        ViewModel.Activate();
        ViewModel.FollowDownloads();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel.LoadCommand.Cancel();
        ViewModel.Deactivate();
        ViewModel.StopFollowingDownloads();
    }

    // Also when the page goes without being navigated from, its frame taken out of the window for a while: it follows
    // again once it is back and still the frame's page (following twice is harmless).
    private void OnUnloaded(object sender, RoutedEventArgs e) => ViewModel.StopFollowingDownloads();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(Frame?.Content, this))
        {
            ViewModel.FollowDownloads();
        }
    }

    private void OnBackdropOpened(object sender, RoutedEventArgs e) => Backdrop.Opacity = 1;

    private void OnSeasonClick(object sender, RoutedEventArgs e) =>
        Invoke(ViewModel.OpenCardCommand, (sender as FrameworkElement)?.DataContext as MediaCard);

    // An episode that comes to another place in the grid, or whose card is replaced (watched since), keeps the focus.
    private void OnEpisodeClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is FrameworkElement { DataContext: DetailEpisode episode })
        {
            ItemFocus.In(args.Element)?.ReturnTo(sender, item => item is DetailEpisode other && other.Id == episode.Id);
        }
    }

    private void OnEpisodeClick(object sender, RoutedEventArgs e) =>
        Invoke(ViewModel.OpenEpisodeCommand, (sender as FrameworkElement)?.DataContext as DetailEpisode);

    private void OnPersonClick(object sender, RoutedEventArgs e) =>
        Invoke(ViewModel.OpenPersonCommand, (sender as FrameworkElement)?.DataContext as DetailPerson);

    private static void Invoke(ICommand command, object? parameter)
    {
        if (parameter is not null && command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }
    }

    // The API names only YouTube's video key; the trailer plays over the window in YouTube's own player (TrailerOverlay).
    private void OnTrailerClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DetailTrailer trailer })
        {
            App.Services.GetRequiredService<TrailerOverlayViewModel>().Open(trailer);
        }
    }
}
