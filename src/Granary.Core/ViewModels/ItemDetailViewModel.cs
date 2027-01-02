using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Api.Playback;
using Granary.Core.Artwork;
using Granary.Core.Auth;
using Granary.Core.Downloads;
using Granary.Core.Playback;
using Granary.Core.Playback.Themes;
using Granary.Core.Servers;
using Granary.Core.Settings;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

public enum ItemDetailState
{
    Loading,
    Ready,

    /// <summary>The server answered 404: the item is gone or outside the profile's libraries (it does not say which).</summary>
    NotFound,

    Failed,
}

/// <summary>
/// One item of a title's page: a movie, a series, a season or an episode (docs/api-contract.md 7.6, 7.7, 7.11), worded
/// like Silo's web client. The page (<see cref="ItemPageViewModel"/>) shows a series, one of its seasons and the chosen
/// episode together, each read by one of these. The item comes first; a series' seasons, a season's episodes and "More like
/// this" follow in parallel, and one that fails only hides its section. Watched, favourite, watchlist and the stars change
/// at once and roll back when the server refuses.
/// </summary>
/// <remarks>
/// Only <see cref="LoadCommand"/> is cancellable. The toggles take no token on purpose: a cancellable command
/// cancels its running call when it is executed again, and marking watched is non-retryable.
/// </remarks>
public sealed partial class ItemDetailViewModel : ObservableObject
{
    private const int SimilarLimit = 12;

    // Twenty seasons or so of a long-running show; any further season loads its stills when it is opened.
    private const int MaxPrefetchedStills = 400;

    private readonly ISessionManager _session;
    private readonly CatalogApi _catalog;
    private readonly ImageParameterCache _images;
    private readonly INavigationService _navigation;
    private readonly IArtworkPrefetcher _artwork;
    private readonly ILogger<ItemDetailViewModel> _logger;
    private readonly ViewerStateChanges? _changes;
    private readonly TrackPreferencesApi? _trackPreferences;
    private readonly TrackChoiceWrites? _trackChoices;
    private readonly EpisodeSpoilerSettings? _spoilers;
    private readonly TitlePageSettings? _titlePage;
    private readonly ThemeMusic? _themeMusic;
    private readonly IUiDispatcher? _dispatcher;
    private readonly TimeProvider _time;
    private readonly RatingWrites? _ratings;
    private readonly SeriesAirings? _airings;
    private readonly EpisodeSpans? _spans;
    private readonly UnavailableEpisodesSupport? _unavailable;
    private readonly SeasonRequests? _seasonRequests;
    private readonly BoxSetsApi? _boxSets;
    private readonly BoxSetLibraries? _boxSetLibraries;
    private readonly DownloadActions? _downloads;
    private readonly DownloadOfferReader? _downloadOffers;
    private readonly ItemCollectionsApi? _itemCollections;
    private readonly Api.Profiles.ProfilesApi? _profiles;

    // A series' seasons whose episodes were read for their stills (PrefetchStillsAsync), by the season's id, with when and at
    // which version of the viewer's state they were asked.
    private readonly Dictionary<string, (long Version, DateTimeOffset At, EpisodeCollection Episodes)> _readAhead = new(StringComparer.Ordinal);
    // This season's episodes as its series had read them ahead, for its first load.
    private EpisodeCollection? _listedAhead;

    // A newer load makes the answers of older calls stale.
    private int _generation;
    private CatalogItemDetail? _item;

    // The item's content id for the calls about it: the server's, or the requested one if the answer had none.
    private string _contentId = "";
    private Uri? _serverBase;
    private WatchRollup? _watch;
    private IReadOnlyList<Episode> _episodes = [];
    private ImageParameters _imageParameters = ImageParameters.None;

    // A season's episodes are read.
    private bool _listsEpisodes;
    private bool _logoFailed;

    public ItemDetailViewModel(
        ISessionManager session,
        CatalogApi catalog,
        ImageParameterCache images,
        INavigationService navigation,
        IArtworkPrefetcher artwork,
        ILogger<ItemDetailViewModel> logger,
        ViewerStateChanges? changes = null,
        TrackPreferencesApi? trackPreferences = null,
        TrackChoiceWrites? trackChoices = null,
        EpisodeSpoilerSettings? spoilers = null,
        TitlePageSettings? titlePage = null,
        ThemeMusic? themeMusic = null,
        IUiDispatcher? dispatcher = null,
        TimeProvider? time = null,
        RatingWrites? ratings = null,
        SeriesAirings? airings = null,
        EpisodeSpans? spans = null,
        BoxSetsApi? boxSets = null,
        BoxSetLibraries? boxSetLibraries = null,
        DownloadActions? downloads = null,
        DownloadOfferReader? downloadOffers = null,
        ItemCollectionsApi? itemCollections = null,
        Api.Profiles.ProfilesApi? profiles = null,
        LibraryPageApi? shuffles = null,
        UnavailableEpisodesSupport? unavailable = null,
        SeasonRequests? seasonRequests = null)
    {
        _session = session;
        _catalog = catalog;
        _images = images;
        _navigation = navigation;
        _artwork = artwork;
        _logger = logger;
        _changes = changes;
        _trackPreferences = trackPreferences;
        _trackChoices = trackChoices;
        _spoilers = spoilers;
        _titlePage = titlePage;
        _themeMusic = themeMusic;
        _dispatcher = dispatcher;
        _time = time ?? TimeProvider.System;
        _ratings = ratings;
        _airings = airings;
        _spans = spans;
        _unavailable = unavailable;
        _seasonRequests = seasonRequests;
        _boxSets = boxSets;
        _boxSetLibraries = boxSetLibraries;
        _downloads = downloads;
        _downloadOffers = downloadOffers;
        _itemCollections = itemCollections;
        _profiles = profiles;
        Shuffle = new ShuffleAction(session, shuffles, navigation, logger, message => ActionError = message);
        Shuffle.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Shuffle.IsAvailable))
            {
                OnPropertyChanged(nameof(ShowsMoreMenu));
            }
        };
    }

    public ShuffleAction Shuffle { get; }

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

    // Hero

    /// <summary>The item type (open set, <see cref="CatalogItemTypes"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchedLabel), nameof(IsEpisode), nameof(ShowsTitleText), nameof(IsReadable), nameof(IsOfSeries), nameof(HasPoster))]
    public partial string Type { get; private set; } = "";

    public bool IsReadable => Type is CatalogItemTypes.Ebook or CatalogItemTypes.Manga;

    /// <summary>The item's own title, also the page's heading for screen readers when a logo stands in for it.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    [ObservableProperty]
    public partial string DisplayTitle { get; private set; } = "";

    // Texts the hero may leave out are empty rather than null: x:Bind skips a function binding whose
    // argument is null, so a null would never hide its line.

    [ObservableProperty]
    public partial string Tagline { get; private set; } = "";

    [ObservableProperty]
    public partial Uri? BackdropUrl { get; private set; }

    /// <summary>The backdrop's placeholder, shown blurred until the backdrop itself is in.</summary>
    [ObservableProperty]
    public partial string BackdropThumbhash { get; private set; } = "";

    /// <summary>The logo the hero names the title with; none when the profile turned title art off (ItemDetailViewModel.TitlePage.cs).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLogo), nameof(ShowsTitleText))]
    public partial Uri? LogoUrl { get; private set; }

    public bool ShowsLogo => LogoUrl is not null && !_logoFailed;

    /// <summary>The name shows in text: always on an episode, whose logo is its series' and stands above it.</summary>
    public bool ShowsTitleText => IsEpisode || (!ShowsLogo && !HoldsTitle);

    public bool IsEpisode => Type == CatalogItemTypes.Episode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOverview), nameof(ShowsOverview))]
    public partial string Overview { get; private set; } = "";

    public bool HasOverview => Overview.Length > 0;

    /// <summary>The hero shows the overview: there is one, and spoiler protection does not hide it (<see cref="IsOverviewHidden"/>).</summary>
    public bool ShowsOverview => HasOverview && !IsOverviewHidden;

    /// <summary>
    /// A series or a part of one, whose hero leaves room for the episodes under it, as on the web: a title in two lines and a
    /// description cut after three with More under it, where a movie's show whole.
    /// </summary>
    public bool IsOfSeries => Type is CatalogItemTypes.Series or CatalogItemTypes.Season or CatalogItemTypes.Episode;

    /// <summary>"MOVIE" or "SERIES" over the title, the web's context line; empty on an episode and a season.</summary>
    [ObservableProperty]
    public partial string Kind { get; private set; } = "";

    /// <summary>The movie's studio or the series' network beside <see cref="Kind"/>; empty without one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStudio))]
    public partial string Studio { get; private set; } = "";

    public bool HasStudio => Studio.Length > 0;

    /// <summary>The cover beside the text; null for one the server has none of, whose place names the title.</summary>
    [ObservableProperty]
    public partial Uri? PosterUrl { get; private set; }

    /// <summary>The cover's placeholder, shown blurred until the cover itself is in.</summary>
    [ObservableProperty]
    public partial string PosterThumbhash { get; private set; } = "";

    /// <summary>The hero has a cover's place: not over an episode, as on the web, nor over a season, whose panel has its own.</summary>
    public bool HasPoster => Type.Length > 0 && Type is not (CatalogItemTypes.Season or CatalogItemTypes.Episode);

    /// <summary>The facts under the title, each in a chip: "2026", "R", "1H 58M".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFacts))]
    public partial IReadOnlyList<DetailChip> Facts { get; private set; } = [];

    public bool HasFacts => Facts.Count > 0;

    /// <summary>"Directed by A · Written by B · Crime · Drama" under the description, in pieces; a name opens its person.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCrewLine))]
    public partial IReadOnlyList<DetailCrewPart> CrewLine { get; private set; } = [];

    public bool HasCrewLine => CrewLine.Count > 0;

    /// <summary>
    /// The scores under the facts, "IMDb 8.3", "TMDB 8.5", as the web's ScoreRow shows them on its movie, series and episode
    /// pages; a season's page has none.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRatings))]
    public partial IReadOnlyList<DetailRating> Ratings { get; private set; } = [];

    public bool HasRatings => Ratings.Count > 0;

    /// <summary>
    /// "Available version: 720P · H264 · EAC3 · 9.3 GB" under the buttons; empty for a series or season, and for several
    /// files, which the Version picker names instead.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAvailableVersionLine))]
    public partial string AvailableVersionLine { get; private set; } = "";

    public bool HasAvailableVersionLine => AvailableVersionLine.Length > 0;

    /// <summary>What the Info dialog lists: details, cast, crew and the files.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DetailInfoSection> InfoSections { get; private set; } = [];

    // Actions

    /// <summary>The primary button's words: "Resume at 1:02:33" for a movie or episode, else <see cref="PlayLabel"/>.</summary>
    [ObservableProperty]
    public partial string PlayButtonText { get; private set; } = "";

    /// <summary>The primary action's own words: "Play", "Resume", "Play Next", …; empty until the title is read.</summary>
    [ObservableProperty]
    public partial string PlayLabel { get; private set; } = "";

    /// <summary>Play goes on from where the viewer stopped.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartOverCommand))]
    [NotifyPropertyChangedFor(nameof(CanStartOver))]
    public partial bool PlayResumes { get; private set; }

    /// <summary>What Play starts: the item itself, or for a series or season the episode to resume or play next.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand), nameof(StartOverCommand))]
    [NotifyPropertyChangedFor(nameof(CanStartOver))]
    public partial string? PlayTargetId { get; private set; }

    /// <summary>Play resumes a title in progress; "Play from Beginning" plays it from the start instead.</summary>
    public bool CanStartOver => PlayTargetId is not null && PlayResumes;

    [ObservableProperty]
    public partial bool ShowsWatchedAction { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchedLabel), nameof(SeasonPoster))]
    public partial bool IsWatched { get; private set; }

    public string WatchedLabel => DetailFacts.WatchedLabel(Type, IsWatched);

    /// <summary>The title's catalog content id, as a collection keeps it.</summary>
    public string ContentId => _contentId;

    /// <summary>Movies and series have a favourite heart and a watchlist entry, as on the web.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsMoreMenu))]
    public partial bool CanFavorite { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FavoriteLabel))]
    public partial bool IsFavorite { get; private set; }

    public string FavoriteLabel => IsFavorite
        ? AppText.Get("web.detail.actions.removeFromFavorites")
        : AppText.Get("web.detail.actions.addToFavorites");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchlistLabel))]
    public partial bool IsInWatchlist { get; private set; }

    public string WatchlistLabel => IsInWatchlist
        ? AppText.Get("web.detail.actions.removeFromWatchlist")
        : AppText.Get("web.detail.actions.addToWatchlist");

    /// <summary>Why the last watched, favourite, watchlist or rating change did not stick; empty when it did.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActionError))]
    public partial string ActionError { get; private set; } = "";

    public bool HasActionError => ActionError.Length > 0;

    // Sections

    /// <summary>A series' seasons in the server's order, the specials first, read again with the viewer's state; null until they are read.</summary>
    [ObservableProperty]
    internal partial IReadOnlyList<Season>? SeasonList { get; private set; }

    /// <summary>The seasons could not be read.</summary>
    [ObservableProperty]
    internal partial bool SeasonsFailed { get; private set; }

    /// <summary>The season's episodes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEpisodes))]
    public partial IReadOnlyList<DetailEpisode> Episodes { get; private set; } = [];

    public bool HasEpisodes => Episodes.Count > 0;

    /// <summary>The episode list arrived and is empty.</summary>
    [ObservableProperty]
    public partial bool ShowsNoEpisodes { get; private set; }

    /// <summary>The episode list could not be read.</summary>
    [ObservableProperty]
    public partial bool EpisodesFailed { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTrailers))]
    public partial IReadOnlyList<DetailTrailer> Trailers { get; private set; } = [];

    public bool HasTrailers => Trailers.Count > 0;

    /// <summary>The Cast &amp; Crew row as laid out: the cards in their groups, a separator before each after the first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(People), nameof(HasPeople))]
    public partial IReadOnlyList<DetailCredit> Credits { get; private set; } = [];

    /// <summary>The row's cards without its separators.</summary>
    public IReadOnlyList<DetailPerson> People => [.. Credits.OfType<DetailPerson>()];

    // A separator stands only before cards: a row with entries has people.
    public bool HasPeople => Credits.Count > 0;

    /// <summary>"Cast &amp; Crew", or "Cast" when the row has no crew cards.</summary>
    [ObservableProperty]
    public partial string PeopleTitle { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSimilar))]
    public partial IReadOnlyList<MediaCard> Similar { get; private set; } = [];

    public bool HasSimilar => Similar.Count > 0;

    /// <summary>The logo failed to load (for example an expired signature): the title text takes its place.</summary>
    public void OnLogoFailed()
    {
        _logoFailed = true;
        OnPropertyChanged(nameof(ShowsLogo));
        OnPropertyChanged(nameof(ShowsTitleText));
    }

    public void DismissActionError() => ActionError = "";

    /// <summary>Loads the item with this catalog content id; executing it again cancels the running load.</summary>
    [RelayCommand]
    private async Task LoadAsync(string? id, CancellationToken cancellationToken) =>
        await LoadRestAsync(await OpenAsync(id, cancellationToken), cancellationToken);

    /// <summary>An item that shows, whose sections are still to load (<see cref="LoadRestAsync"/>).</summary>
    internal sealed record OpenedItem(CatalogItemDetail Item, ServerEntry Server, string? ProfileId, ImageParameters Images, int Generation);

    /// <summary>
    /// Reads the item and shows it. Null when it does not show: <see cref="State"/> then says why, or is still Loading when the
    /// page was left.
    /// </summary>
    internal async Task<OpenedItem?> OpenAsync(string? id, CancellationToken cancellationToken)
    {
        int generation = ++_generation;
        Reset(id);
        if (string.IsNullOrWhiteSpace(id) || id.Trim() is "." or "..")
        {
            State = ItemDetailState.NotFound;
            return null;
        }
        if (_session.ActiveServer is not { } server)
        {
            LoadErrorText = AppText.Get("granary.detail.noServer");
            State = ItemDetailState.Failed;
            return null;
        }
        // The profile the item is read for: a switch during the read must not bind this page's writes to the next one. And
        // where the rating writes stand, to see one that ends during the read.
        string? profileId = _session.ProfileId;
        long ratingMark = _ratings?.Mark ?? 0;
        try
        {
            var images = await ImageParametersAsync(server, cancellationToken);
            _imageParameters = images;
            var item = await _catalog.GetItemAsync(server.BaseUri, id, images: images, cancellationToken: cancellationToken);
            if (generation != _generation)
            {
                return null;
            }
            Show(item, server.BaseUri, profileId, ratingMark);
            _hasDetails = true;
            State = ItemDetailState.Ready;
            return new OpenedItem(item, server, profileId, images, generation);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page was left or the load restarted.
            return null;
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            if (generation != _generation)
            {
                return null;
            }
            if (ex is SiloApiException { Status: 404 })
            {
                State = ItemDetailState.NotFound;
                return null;
            }
            _logger.LogWarning("Loading item {ItemId} failed: {Failure}", id, ApiFailureText.Describe(ex));
            LoadErrorText = DescribeLoadFailure(ex);
            State = ItemDetailState.Failed;
            return null;
        }
    }

    /// <summary>What follows the item: its sections, its Shuffle and its series' next airing.</summary>
    internal async Task LoadRestAsync(OpenedItem? opened, CancellationToken cancellationToken)
    {
        if (opened is null || opened.Generation != _generation)
        {
            return;
        }
        var (item, server, profileId, images, generation) = opened;
        try
        {
            // A season out of its series' list shows neither before its details are read.
            if (_hasDetails)
            {
                StartNextAiring(server.BaseUri, generation, cancellationToken);
            }
            var shuffle = _hasDetails && item.Type is CatalogItemTypes.Series or CatalogItemTypes.Season
                ? Shuffle.LoadAsync(server, profileId, cancellationToken) : Task.CompletedTask;
            await Task.WhenAll(shuffle, LoadSectionsAsync(item, server.BaseUri, profileId, images, generation, cancellationToken));
            if (generation == _generation)
            {
                // A stop or a mark that came while the page loaded may be newer than what it read.
                _isLoaded = true;
                RefreshIfStale();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page was left or the load restarted.
        }
    }

    [RelayCommand]
    private Task RetryAsync() => LoadCommand.ExecuteAsync(ItemId);

    // Unreadable image capabilities only cost the sizing: the server's default sizes still work.
    private async Task<ImageParameters> ImageParametersAsync(ServerEntry server, CancellationToken cancellationToken)
    {
        double scale = double.IsFinite(DisplayScale) && DisplayScale > 0 ? DisplayScale : 1;
        try
        {
            return await _images.GetAsync(server, ImageSizes.Default.ScaledBy(scale), cancellationToken);
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            _logger.LogWarning("Reading the image sizes failed, using the server's defaults: {Failure}", ApiFailureText.Describe(ex));
            return ImageParameters.None;
        }
    }

    /// <summary>Plays the title, or resumes it, with the version, audio and subtitles picked under the buttons.</summary>
    [RelayCommand(CanExecute = nameof(CanPlay))]
    private void Play()
    {
        if (PlayTargetId is { } target)
        {
            if (IsReadable)
            {
                _navigation.NavigateTo(AppRoute.Reader, target);
                return;
            }
            _navigation.NavigateTo(AppRoute.Player, PlayRequest.Resume(target, ChoiceFor(target)));
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartOver))]
    private void StartOver()
    {
        if (PlayTargetId is { } target)
        {
            _navigation.NavigateTo(AppRoute.Player, PlayRequest.FromStart(target, ChoiceFor(target)));
        }
    }

    private bool CanPlay() => PlayTargetId is not null;

    private void Reset(string? id)
    {
        ItemId = id ?? "";
        _item = null;
        _contentId = "";
        _readAhead.Clear();
        _listedAhead = null;
        _serverBase = null;
        _watch = null;
        _episodes = [];
        _listsEpisodes = false;
        _logoFailed = false;
        // What changed before this load is in what it reads.
        _isLoaded = false;
        _watchStateStale = false;
        State = ItemDetailState.Loading;
        LoadErrorText = "";
        ClearActionMessages();
        Overview = "";
        IsOverviewHidden = false;
        ResetEpisodeRange();
        ResetTitlePage();
        BackdropUrl = null;
        BackdropThumbhash = "";
        PosterUrl = null;
        PosterThumbhash = "";
        Kind = "";
        Studio = "";
        CrewLine = [];
        AvailableVersionLine = "";
        Ratings = [];
        Shuffle.Reset();
        ResetPrePlay();
        ResetRating();
        InfoSections = [];
        LogoUrl = null;
        SeasonList = null;
        SeasonsFailed = false;
        ResetSeasonDetails();
        _playTarget = null;
        Episodes = [];
        StopPlacing();
        _places = [];
        _unfolded.Clear();
        _placedAt = null;
        MissingRequest = null;
        EpisodeGrid = [];
        StopNextAiring();
        NextAiringText = "";
        ShowsNoEpisodes = false;
        EpisodesFailed = false;
        ExtraGroups = [];
        Trailers = [];
        Credits = [];
        CrewJobs = [];
        Similar = [];
        ResetBoxSet();
        // A read of the last title's collections that answers now is not this one's.
        _collectionReads++;
        ResetCollections();
        ShowDownloads();
    }

    private void Show(CatalogItemDetail item, Uri server, string? profileId, long ratingMark)
    {
        _item = item;
        _contentId = string.IsNullOrWhiteSpace(item.ContentId) ? ItemId.Trim() : item.ContentId;
        _serverBase = server;
        _watch = item.UserData;
        Type = item.Type;
        Title = item.Title;
        DisplayTitle = DetailFacts.DisplayTitle(item);
        Tagline = item.Tagline?.Trim() ?? "";
        BackdropUrl = ArtworkUrl.Resolve(server, item.BackdropUrl);
        BackdropThumbhash = item.BackdropThumbhash ?? "";
        // An episode's logo is its series', which ShowSeries brings.
        _titleLogo = IsEpisode ? null : ArtworkUrl.Resolve(server, item.LogoUrl);
        ShowTitleArt();
        Overview = item.Overview?.Trim() ?? "";
        PosterUrl = HasPoster ? ArtworkUrl.Resolve(server, item.PosterUrl) : null;
        PosterThumbhash = HasPoster ? item.PosterThumbhash ?? "" : "";
        Kind = DetailFacts.Kind(item);
        Studio = DetailFacts.Studio(item);
        CrewLine = Kept(CrewLine, DetailCredits.HeroLine(item));
        ShowFacts();
        Ratings = item.Type is CatalogItemTypes.Movie or CatalogItemTypes.Series or CatalogItemTypes.Episode ? DetailFacts.Ratings(item) : [];
        AvailableVersionLine = DetailFacts.AvailableVersionLine(item) ?? "";
        ShowPrePlay(item);
        InfoSections = DetailFacts.InfoSections(item);
        Credits = DetailCredits.Row(DetailCredits.Groups(item, server));
        PeopleTitle = DetailCredits.PeopleTitle(People);
        CrewJobs = item.Type is CatalogItemTypes.Season or CatalogItemTypes.Episode ? DetailCredits.Jobs(item) : [];
        ExtraGroups = DetailExtraGroup.From(item.Extras, server);
        Trailers = DetailTrailer.From(item.Videos);
        ShowsWatchedAction = DetailFacts.IsVideo(item.Type);
        CanFavorite = item.Type is CatalogItemTypes.Movie or CatalogItemTypes.Series;
        IsWatched = DetailFacts.IsWatched(item);
        IsFavorite = item.UserState?.IsFavorite ?? false;
        IsInWatchlist = item.UserState?.InWatchlist ?? false;
        ShowNotInterested(item);
        ShowRating(item, server, profileId, ratingMark);
        ShowPlayAction();
        ShowOverview();
        ShowDownloads();
    }

    private Task LoadSectionsAsync(CatalogItemDetail item, Uri server, string? profileId, ImageParameters images, int generation,
        CancellationToken cancellationToken) =>
        item.Type switch
        {
            CatalogItemTypes.Series => Task.WhenAll(
                LoadSeasonsAsync(item, server, images, generation, cancellationToken),
                LoadSimilarAsync(item, server, images, generation, cancellationToken),
                LoadCollectionsAsync(server, profileId, images, generation, cancellationToken)),
            CatalogItemTypes.Movie => Task.WhenAll(
                LoadSimilarAsync(item, server, images, generation, cancellationToken),
                LoadBoxSetAsync(server, profileId, images, generation, cancellationToken),
                LoadCollectionsAsync(server, profileId, images, generation, cancellationToken)),
            CatalogItemTypes.Season => LoadSeasonEpisodesAsync(item, server, images, generation, cancellationToken),
            _ => Task.CompletedTask,
        };

    private async Task LoadSeasonsAsync(CatalogItemDetail item, Uri server, ImageParameters images, int generation, CancellationToken cancellationToken)
    {
        var collection = await TryLoadAsync("seasons", () => _catalog.ListSeasonsAsync(server, _contentId, images: images, cancellationToken: cancellationToken), cancellationToken);
        if (generation != _generation)
        {
            return;
        }
        if (collection is null)
        {
            SeasonsFailed = !cancellationToken.IsCancellationRequested;
            return;
        }
        var seasons = collection.Items;
        // The web's SeriesContent uses the episode count across all seasons.
        if (seasons.Sum(s => (long)s.EpisodeCount) > 1)
        {
            Shuffle.SetScope(new LibraryShuffleScope(CatalogItemTypes.Series, _contentId));
        }
        ShowFacts(seasons);
        InfoSections = DetailFacts.InfoSections(item, seasons);
        SeasonList = seasons;
    }

    /// <summary>
    /// The episodes of the seasons that do not show, and their stills, so a season the viewer picks next shows at once
    /// (<see cref="TakeReadAhead"/>). The lists load one after another with the image sizes the page loaded with, so the stills
    /// are the ones the season asks for.
    /// </summary>
    internal async Task PrefetchStillsAsync(int shownSeason, CancellationToken cancellationToken)
    {
        if (SeasonList is not { } seasons || _serverBase is not { } server)
        {
            return;
        }
        int generation = _generation;
        var images = _imageParameters;
        int budget = MaxPrefetchedStills;
        foreach (var season in seasons.Where(s => s.SeasonNumber != shownSeason && s.ContentId.Length > 0))
        {
            if (budget <= 0 || generation != _generation || cancellationToken.IsCancellationRequested)
            {
                return;
            }
            long version = _changes?.Version ?? 0;
            var episodes = await TryLoadAsync("episodes to prefetch",
                () => _catalog.ListSeasonEpisodesAsync(server, season.ContentId, images: images, cancellationToken: cancellationToken), CancellationToken.None);
            if (generation != _generation || cancellationToken.IsCancellationRequested)
            {
                return;
            }
            if (episodes is null)
            {
                continue;
            }
            _readAhead[season.ContentId] = (version, _time.GetUtcNow(), episodes);
            List<Uri> stills = [.. episodes.Items.Select(e => ArtworkUrl.Resolve(server, e.StillUrl)).OfType<Uri>().Take(budget)];
            budget -= stills.Count;
            _artwork.Prefetch(stills, cancellationToken);
        }
    }

    /// <summary>
    /// A season's episodes as they were read ahead, once; null when they were not, when that is too long ago, or when what the
    /// viewer watched may have changed since.
    /// </summary>
    internal EpisodeCollection? TakeReadAhead(string seasonId) =>
        _readAhead.Remove(seasonId, out var read) && read.Version == (_changes?.Version ?? 0) && _time.GetUtcNow() - read.At < SeriesAirings.KeepFor
            ? read.Episodes
            : null;

    private async Task LoadSeasonEpisodesAsync(CatalogItemDetail item, Uri server, ImageParameters images, int generation, CancellationToken cancellationToken)
    {
        var collection = _listedAhead ?? await ListEpisodesAsync(server, item, images, cancellationToken);
        _listedAhead = null;
        if (generation != _generation)
        {
            return;
        }
        if (collection is null)
        {
            EpisodesFailed = !cancellationToken.IsCancellationRequested;
            return;
        }
        // As in the web's SeasonDetails, a season needs at least two playable episodes.
        if (collection.Items.Count(e => e.Files.Any(f => !f.Unreadable)) > 1)
        {
            Shuffle.SetScope(new LibraryShuffleScope(CatalogItemTypes.Season, _contentId));
        }
        ShowEpisodes(collection.Items);
        ShowFacts(listedEpisodes: collection.Items.Count);
        // The season's panel may have read its details meanwhile.
        InfoSections = DetailFacts.InfoSections(_item ?? item, listedEpisodes: collection.Items.Count);
        ShowPlayAction();
        StartPlacing(server, item.SeriesId, item.SeasonNumber, collection.Items, generation, cancellationToken);
    }

    // A season's episodes; some series have episodes with a season number before the season has an id.
    private Task<EpisodeCollection?> ListEpisodesAsync(Uri server, CatalogItemDetail season, ImageParameters images, CancellationToken cancellationToken) =>
        TryLoadAsync("episodes", () => _contentId.Length == 0 && season is { SeriesId: { Length: > 0 } seriesId, SeasonNumber: { } number }
            ? _catalog.ListEpisodesAsync(server, seriesId, number, images: images, cancellationToken: cancellationToken)
            : _catalog.ListSeasonEpisodesAsync(server, _contentId, images: images, cancellationToken: cancellationToken), cancellationToken);

    private async Task LoadSimilarAsync(CatalogItemDetail item, Uri server, ImageParameters images, int generation, CancellationToken cancellationToken)
    {
        var similar = await TryLoadAsync("similar titles", () => _catalog.ListSimilarAsync(server, _contentId, SimilarLimit, images, cancellationToken), cancellationToken);
        if (similar is not null && generation == _generation)
        {
            Similar = [.. similar.Items.Where(i => i.ContentId.Length > 0 && i.ContentId != _contentId).Select(i => MediaCardFactory.Poster(i, server))];
        }
    }

    // A failed section only hides itself; the page stays.
    private async Task<T?> TryLoadAsync<T>(string section, Func<Task<T>> load, CancellationToken cancellationToken) where T : class
    {
        try
        {
            return await load();
        }
        // ArgumentException: the server named an id the client refuses to put in a path ("", "..").
        catch (Exception ex) when (ex is ArgumentException || ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            _logger.LogWarning("Loading the {Section} of item {ItemId} failed: {Failure}", section, ItemId, ApiFailureText.Describe(ex));
            return null;
        }
    }

    private void ShowEpisodes(IReadOnlyList<Episode> episodes)
    {
        _episodes = episodes;
        _listsEpisodes = true;
        ShowEpisodeCards();
        ShowsNoEpisodes = episodes.Count == 0;
        ShowDownloads();
    }

    // An unwatched episode's still blurred and its overview left out as the profile chose (ItemDetailViewModel.Spoilers.cs).
    private void ShowEpisodeCards()
    {
        if (_serverBase is not { } server)
        {
            return;
        }
        var spoilers = Spoilers;
        // The overview gets three lines of its own under the card instead of the card's one-line caption.
        IReadOnlyList<DetailEpisode> episodes = [.. _episodes.Select(e => new DetailEpisode(MediaCardFactory.Episode(e, server, spoilers) with { Caption = null },
            spoilers.HidesOverview(e) || string.IsNullOrWhiteSpace(e.Overview) ? null : e.Overview.Trim(), e.EpisodeNumber, e.RangeEnd))];
        // The same cards again keep the grid as it is.
        if (!episodes.SequenceEqual(Episodes))
        {
            Episodes = episodes;
        }
        ShowEpisodeGrid();
    }

    private void ShowWatchState()
    {
        if (_listsEpisodes)
        {
            ShowEpisodeCards();
        }
        ShowPlayAction();
        ShowOverview();
    }

    private void ShowPlayAction()
    {
        if (_item is not { } item)
        {
            return;
        }
        var action = DetailFacts.PlayAction(item, _watch,
            item.Type == CatalogItemTypes.Season ? _episodes.FirstOrDefault(e => e.Files.Any(f => !f.Unreadable))?.ContentId : null,
            _playTarget is { } target && target.Id == item.PlayContentId ? target.Code : null, _contentId);
        PlayLabel = action.Label;
        PlayResumes = action.Resumes;
        PlayTargetId = action.TargetId;
        PlayButtonText = DetailFacts.PlayButtonText(item, _watch, action);
        CanMarkUnwatched = DetailFacts.IsPartlyWatched(item.Type, _watch);
    }

    private static string DescribeLoadFailure(Exception ex) => ex switch
    {
        SiloApiException { Status: 429 } api => ApiFailureText.TooManyRequests(api.RetryAfter),
        SiloApiException { Status: 503 } => ApiFailureText.Busy,
        SiloApiException api => AppText.Get("granary.detail.loadFailed", ("status", api.Status)),
        _ => ApiFailureText.ForTransport(ex),
    };
}
