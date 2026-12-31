using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels;

/// <summary>
/// A title's page. A movie is one item. A series, a season and an episode all open the same page, the series', as the web's
/// <c>pages/ItemDetail/SeriesContent.tsx</c>: its hero shows the series or the chosen episode, under it the seasons to choose
/// from and the chosen one's episodes (ItemPageViewModel.Episodes.cs), then the series' own sections. Choosing a season or an
/// episode changes the page in place, so Back leaves the series.
/// </summary>
/// <remarks>Each item is read, shown and marked by an <see cref="ItemDetailViewModel"/> of its own.</remarks>
public sealed partial class ItemPageViewModel : ObservableObject
{
    private readonly Func<ItemDetailViewModel> _createItem;
    private readonly INavigationService _navigation;

    // A newer load makes what older reads bring stale.
    private int _generation;
    private bool _isActive;
    private bool _followsDownloads;

    // The reads of the page's seasons and episodes, which end with the page or a newer load.
    private CancellationTokenSource _reads = new();

    public ItemPageViewModel(Func<ItemDetailViewModel> createItem, INavigationService navigation)
    {
        _createItem = createItem;
        _navigation = navigation;
        Main = Hero = NewItem();
        Main.PropertyChanged += OnMainChanged;
        Hero.PropertyChanged += OnHeroPropertyChanged;
    }

    /// <summary>The display scale artwork is requested for (1.5 at 150 %); set it before loading.</summary>
    public double DisplayScale { get; set; } = 1;

    public string ItemId { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(IsReady), nameof(IsNotFound), nameof(HasLoadError))]
    public partial ItemDetailState State { get; private set; } = ItemDetailState.Loading;

    public bool IsLoading => State == ItemDetailState.Loading;

    public bool IsReady => State == ItemDetailState.Ready;

    public bool IsNotFound => State == ItemDetailState.NotFound;

    public bool HasLoadError => State == ItemDetailState.Failed;

    [ObservableProperty]
    public partial string LoadErrorText { get; private set; } = "";

    public bool CanGoBack => _navigation.CanGoBack;

    /// <summary>The movie or the series, whose sections and theme music are the page's.</summary>
    [ObservableProperty]
    public partial ItemDetailViewModel Main { get; private set; }

    /// <summary>What the hero shows: the chosen episode, else <see cref="Main"/>.</summary>
    [ObservableProperty]
    public partial ItemDetailViewModel Hero { get; private set; }

    /// <summary>The chosen episode; null while the hero shows the series.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsEpisode), nameof(BackToSeriesText))]
    public partial ItemDetailViewModel? Episode { get; private set; }

    /// <summary>The hero shows an episode, with the way back to its series, and the episode's cast and crew stand under the episodes.</summary>
    public bool ShowsEpisode => Episode is not null;

    /// <summary>"← Back to Dark"; empty while the hero shows the series.</summary>
    public string BackToSeriesText => Episode is { } episode
        ? AppText.Get("web.detail.seasons.backToSeries", ("title", SeriesTitle(episode))) : "";

    /// <summary>
    /// The episode the viewer chose whose details are still being read: the hero keeps the last title until then, as the web's.
    /// </summary>
    [ObservableProperty]
    public partial string? PendingEpisodeId { get; private set; }

    /// <summary>The hero's picture behind the page. It changes only for another picture: most episodes have their series' own.</summary>
    [ObservableProperty]
    public partial Uri? BackdropUrl { get; private set; }

    /// <summary>The picture's placeholder; "" for none.</summary>
    [ObservableProperty]
    public partial string BackdropThumbhash { get; private set; } = "";

    /// <summary>The read of the season or the episode the viewer chose last, for tests.</summary>
    internal Task Choosing { get; private set; } = Task.CompletedTask;

    /// <summary>Loads the page for this catalog content id; executing it again cancels the running load.</summary>
    [RelayCommand]
    private async Task LoadAsync(string? id, CancellationToken cancellationToken)
    {
        int generation = ++_generation;
        Reset(id);
        var linked = Main;
        var opened = await linked.OpenAsync(id, cancellationToken);
        if (generation != _generation)
        {
            return;
        }
        if (opened is null)
        {
            ShowWhyNot(linked);
            return;
        }
        // An item whose series the server does not name stands alone.
        if (opened.Item is not { Type: CatalogItemTypes.Season or CatalogItemTypes.Episode, SeriesId: { Length: > 0 } seriesId } child)
        {
            State = ItemDetailState.Ready;
            await linked.LoadRestAsync(opened, cancellationToken);
            await Choosing;
            await PrefetchAsync();
            return;
        }
        // The page's themes are the series'; its page shows once both are read, as the web's.
        var series = NewItem();
        linked.PlaysThemes = false;
        ShowMain(series);
        var openedSeries = await series.OpenAsync(seriesId, cancellationToken);
        if (generation != _generation)
        {
            Leave(series);
            return;
        }
        if (openedSeries is null)
        {
            Leave(linked);
            ShowWhyNot(series);
            return;
        }
        _wantedSeason = child.SeasonNumber;
        if (child.Type == CatalogItemTypes.Season)
        {
            if (child.SeasonNumber is { } number)
            {
                _seasonItems[number] = linked;
            }
            Hero = series;
        }
        else
        {
            ShowEpisode(linked);
        }
        State = ItemDetailState.Ready;
        await Task.WhenAll(series.LoadRestAsync(openedSeries, cancellationToken), linked.LoadRestAsync(opened, cancellationToken));
        await Choosing;
        await PrefetchAsync();
    }

    // The other seasons' stills, once the page has what it shows; leaving the page ends it.
    private Task PrefetchAsync() => _seasonNumber is { } shown ? Main.PrefetchStillsAsync(shown, _reads.Token) : Task.CompletedTask;

    [RelayCommand]
    private Task RetryAsync() => LoadCommand.ExecuteAsync(ItemId);

    [RelayCommand]
    private void GoBack() => _navigation.GoBack();

    /// <summary>The page shows: its items follow the spoiler switches, the viewer's state and the title page settings.</summary>
    public void Activate()
    {
        _isActive = true;
        foreach (var item in Items())
        {
            item.Activate();
        }
    }

    /// <summary>The page left: its items stop following, and the reads of its seasons and episodes stop.</summary>
    public void Deactivate()
    {
        _isActive = false;
        _reads.Cancel();
        foreach (var item in Items())
        {
            item.Deactivate();
        }
    }

    /// <summary>The page's Download items follow the downloads until <see cref="StopFollowingDownloads"/>.</summary>
    public void FollowDownloads()
    {
        _followsDownloads = true;
        foreach (var item in Items())
        {
            item.FollowDownloads();
        }
    }

    /// <summary>The page was left: the app-wide downloads no longer hold it.</summary>
    public void StopFollowingDownloads()
    {
        _followsDownloads = false;
        foreach (var item in Items())
        {
            item.StopFollowingDownloads();
        }
    }

    // The items the page holds, each once.
    private IEnumerable<ItemDetailViewModel> Items()
    {
        IEnumerable<ItemDetailViewModel?> items = [Main, Hero, Episode, .. _seasonItems.Values];
        return items.OfType<ItemDetailViewModel>().Distinct().ToList();
    }

    private void Reset(string? id)
    {
        ItemId = id ?? "";
        _reads.Cancel();
        _reads.Dispose();
        _reads = new CancellationTokenSource();
        State = ItemDetailState.Loading;
        LoadErrorText = "";
        foreach (var item in Items())
        {
            Leave(item);
        }
        ResetEpisodes();
        Episode = null;
        PendingEpisodeId = null;
        Choosing = Task.CompletedTask;
        ShowMain(NewItem());
        Hero = Main;
    }

    private void ShowWhyNot(ItemDetailViewModel item)
    {
        LoadErrorText = item.LoadErrorText;
        State = item.State;
    }

    private void ShowMain(ItemDetailViewModel item)
    {
        Main.PropertyChanged -= OnMainChanged;
        item.PropertyChanged += OnMainChanged;
        Main = item;
    }

    private void ShowEpisode(ItemDetailViewModel episode)
    {
        var last = Episode;
        // The hero takes an episode as a whole: with its series' logo and backdrop, and its row.
        if (Main.Item is { } series)
        {
            episode.ShowSeries(series);
        }
        if (Season is { } season)
        {
            episode.ShowSeasonRows(season.EpisodeRows);
        }
        Episode = episode;
        Hero = episode;
        if (last is not null)
        {
            Leave(last);
        }
    }

    private ItemDetailViewModel NewItem(bool playsThemes = true)
    {
        var item = _createItem();
        item.DisplayScale = DisplayScale;
        item.PlaysThemes = playsThemes;
        item.OpensEpisode = OpenEpisode;
        item.SaysError = message => Hero.ShowError(message);
        if (_isActive)
        {
            item.Activate();
        }
        if (_followsDownloads)
        {
            item.FollowDownloads();
        }
        return item;
    }

    private static void Leave(ItemDetailViewModel item)
    {
        item.LoadCommand.Cancel();
        item.Deactivate();
        item.StopFollowingDownloads();
    }

    private string SeriesTitle(ItemDetailViewModel episode)
    {
        string? title = Main.Item is { Type: CatalogItemTypes.Series, Title: { Length: > 0 } series } ? series : episode.Item?.SeriesTitle;
        return string.IsNullOrWhiteSpace(title) ? AppText.Get("web.detail.hero.typeSeries") : title.Trim();
    }

    partial void OnHeroChanged(ItemDetailViewModel oldValue, ItemDetailViewModel newValue)
    {
        // Null only while the page is made.
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnHeroPropertyChanged;
            newValue.PropertyChanged += OnHeroPropertyChanged;
            ShowBackdrop();
        }
    }

    private void OnHeroPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ItemDetailViewModel.BackdropUrl) or nameof(ItemDetailViewModel.BackdropThumbhash))
        {
            ShowBackdrop();
        }
    }

    private void ShowBackdrop()
    {
        BackdropThumbhash = Hero.BackdropThumbhash;
        BackdropUrl = Hero.BackdropUrl;
    }

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ItemDetailViewModel.SeasonList):
                ShowSeasons();
                break;
            case nameof(ItemDetailViewModel.State):
            case nameof(ItemDetailViewModel.SeasonsFailed):
                ShowEpisodesState();
                break;
            case nameof(ItemDetailViewModel.PlayTargetId):
                ShowPlayTarget();
                ShowSlides(repositions: false);
                break;
        }
    }
}
