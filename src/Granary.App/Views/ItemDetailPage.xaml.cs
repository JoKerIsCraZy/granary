using System.ComponentModel;
using Granary.App.Controls;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>
/// Any catalog item, a season and an episode on their series' page; the navigation parameter is the content id
/// (<see cref="Core.Abstractions.AppRoute.Item"/>), and follows what the page shows. Its Download
/// items follow the app's downloads only while it shows: from <see cref="OnNavigatedTo"/> until it is left or unloads, so the
/// downloads, which live as long as the app, never hold it (<c>ItemDetailDownloadsTests</c>).
/// </summary>
public sealed partial class ItemDetailPage : Page, IArrivalFocus
{
    public ItemDetailPage()
    {
        // Transient and not disposable: the root provider does not keep it alive.
        ViewModel = App.Services.GetRequiredService<ItemPageViewModel>();
        InitializeComponent();
        ViewModel.PropertyChanged += OnPageChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    // An episode picked with the keyboard is on its way to the hero.
    private bool _focusesPlay;

    public ItemPageViewModel ViewModel { get; }

    Control? IArrivalFocus.ArrivalFocus => Hero.ArrivalFocus;

    /// <summary>A remote's Play anywhere on the page plays the title as its Play does; false while it cannot.</summary>
    internal bool PlayFromKey()
    {
        if (!ViewModel.Hero.PlayCommand.CanExecute(null))
        {
            return false;
        }
        ViewModel.Hero.PlayCommand.Execute(null);
        return true;
    }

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

    // Not an episode's picture that arrives once the page is back at a series without one: x:Bind skips the null and leaves it.
    private void OnBackdropOpened(object sender, RoutedEventArgs e) => Backdrop.Opacity = ViewModel.BackdropUrl is null ? 0 : 1;

    // The hero fills a part of what the window shows, as the web's does of the browser's.
    private void OnPageSizeChanged(object sender, SizeChangedEventArgs e) => Hero.PageHeight = e.NewSize.Height;

    // Another picture fades in over its placeholder, as the first did.
    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ItemPageViewModel.BackdropUrl):
                Backdrop.Opacity = 0;
                break;
            case nameof(ItemPageViewModel.PendingEpisodeId) when ViewModel.PendingEpisodeId is null:
                DropFocusWithoutEpisode();
                break;
            // The picked episode is in the hero: with the keyboard or a remote, on to its Play. Once the hero is laid out.
            case nameof(ItemPageViewModel.Hero) when _focusesPlay && ViewModel.ShowsEpisode:
                _focusesPlay = false;
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => Hero.ArrivalFocus.Focus(FocusState.Keyboard));
                break;
        }
    }

    // An episode picked while the hero shows the series takes the viewer up to the hero, as the web's page starts at its top;
    // from one episode to the next the page stays where it is.
    private void OnEpisodePicked(object? sender, bool byKeyboard)
    {
        _focusesPlay = byKeyboard;
        if (!ViewModel.ShowsEpisode)
        {
            PageScroller.ChangeView(null, 0, null);
        }
        DropFocusWithoutEpisode();
    }

    // A pick that opened nothing (the episode shown already, or one that could not be read) moves no later focus. Once the
    // pick has run, or the episode read is in the hero.
    private void DropFocusWithoutEpisode() => DispatcherQueue.TryEnqueue(() => _focusesPlay &= ViewModel.PendingEpisodeId is not null);

    // The API names only YouTube's video key; the trailer plays over the window in YouTube's own player (TrailerOverlay).
    private void OnTrailerClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DetailTrailer trailer })
        {
            App.Services.GetRequiredService<TrailerOverlayViewModel>().Open(trailer);
        }
    }
}
