using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// What a series' page (ItemPageViewModel) asks of its items: the episode a series plays next, named on its Play, and a
// season opened from the series' list. That one needs its episodes alone; its own details (cast, crew, description) are read
// once the viewer opens its panel, as the web's EpisodeCarousel.tsx does.
public sealed partial class ItemDetailViewModel
{
    private (string Id, string Code)? _playTarget;
    private string? _readingPlayTarget;

    // The item itself is read, not just what the series' list says about it.
    private bool _hasDetails;
    private int _detailsReads;

    /// <summary>A season's or an episode's Crew list under its cast (the web's CrewList).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCrewJobs))]
    public partial IReadOnlyList<DetailCrewJob> CrewJobs { get; private set; } = [];

    public bool HasCrewJobs => CrewJobs.Count > 0;

    /// <summary>The season's panel can show its details.</summary>
    [ObservableProperty]
    public partial bool ShowsSeasonDetails { get; private set; }

    /// <summary>The season's details are being read for its panel.</summary>
    [ObservableProperty]
    public partial bool IsLoadingSeasonDetails { get; private set; }

    /// <summary>The season's details could not be read.</summary>
    [ObservableProperty]
    public partial bool SeasonDetailsFailed { get; private set; }

    /// <summary>The poster of a season's panel, with its badges; null for any other item.</summary>
    public MediaCard? SeasonPoster => _item is { Type: CatalogItemTypes.Season } season && _serverBase is { } server
        ? MediaCardFactory.SeasonPoster(season, _watch, server) : null;

    /// <summary>"Season 3" or "Specials" for a season.</summary>
    public string SeasonLabel => _item is { Type: CatalogItemTypes.Season, SeasonNumber: { } number } ? DetailText.SeasonLabel(number) : "";

    /// <summary>The item as last read; null before.</summary>
    internal CatalogItemDetail? Item => _item;

    /// <summary>The season's episodes as last read, without the places of missing ones.</summary>
    internal IReadOnlyList<Episode> EpisodeRows => _episodes;

    /// <summary>A series' seasons, after a read that failed.</summary>
    internal async Task ReadSeasonsAgainAsync(CancellationToken cancellationToken)
    {
        if (_item is { Type: CatalogItemTypes.Series } item && _serverBase is { } server && SeasonsFailed)
        {
            SeasonsFailed = false;
            await LoadSeasonsAsync(item, server, _imageParameters, _generation, cancellationToken);
        }
    }

    /// <summary>
    /// Shows a season out of its series' list; <see cref="LoadRestAsync"/> reads its episodes, unless they are
    /// <paramref name="episodes"/>, read ahead. Null when another load began.
    /// </summary>
    internal async Task<OpenedItem?> OpenSeasonAsync(Season season, CatalogItemDetail series, string seriesId, EpisodeCollection? episodes,
        CancellationToken cancellationToken)
    {
        int generation = ++_generation;
        Reset(season.ContentId);
        _listedAhead = episodes;
        if (_session.ActiveServer is not { } server)
        {
            EpisodesFailed = true;
            return null;
        }
        string? profileId = _session.ProfileId;
        long ratingMark = _ratings?.Mark ?? 0;
        try
        {
            var images = await ImageParametersAsync(server, cancellationToken);
            if (generation != _generation)
            {
                return null;
            }
            _imageParameters = images;
            var item = DetailFacts.SeasonItem(season, series, seriesId);
            Show(item, server.BaseUri, profileId, ratingMark);
            State = ItemDetailState.Ready;
            return new OpenedItem(item, server, profileId, images, generation);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page was left.
            return null;
        }
    }

    /// <summary>The season's panel opened: its details, read once; again after a read that failed.</summary>
    [RelayCommand]
    private async Task ReadSeasonDetailsAsync(CancellationToken cancellationToken)
    {
        if (_hasDetails || _item is null || _session.ActiveServer is not { } server || _serverBase is null)
        {
            ShowsSeasonDetails = _hasDetails;
            // A season on its way is read once it is shown; the page asks again then.
            IsLoadingSeasonDetails = _item is null && !EpisodesFailed;
            return;
        }
        int generation = _generation;
        int read = ++_detailsReads;
        int edits = _watchEdits;
        string? profileId = _session.ProfileId;
        long ratingMark = _ratings?.Mark ?? 0;
        var images = _imageParameters;
        SeasonDetailsFailed = false;
        IsLoadingSeasonDetails = true;
        try
        {
            var item = await _catalog.GetItemAsync(server.BaseUri, _contentId, images: images, cancellationToken: cancellationToken);
            if (generation != _generation || read != _detailsReads)
            {
                return;
            }
            // A watched mark of the page's own may be newer than what was read.
            Show(edits == _watchEdits ? item : item with { UserData = _watch }, server.BaseUri, profileId, ratingMark);
            _hasDetails = true;
            if (_listsEpisodes)
            {
                ShowMetaLine(listedEpisodes: _episodes.Count);
                InfoSections = DetailFacts.InfoSections(item, listedEpisodes: _episodes.Count);
            }
            OnPropertyChanged(nameof(SeasonPoster));
            ShowsSeasonDetails = true;
            await Shuffle.LoadAsync(server, profileId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page was left, or the panel closed.
        }
        // ArgumentException: a season without an id has no details to read.
        catch (Exception ex) when (ex is ArgumentException || ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            _logger.LogWarning("Reading the details of season {ItemId} failed: {Failure}", _contentId, ApiFailureText.Describe(ex));
            if (generation == _generation && read == _detailsReads)
            {
                SeasonDetailsFailed = true;
            }
        }
        finally
        {
            if (read == _detailsReads)
            {
                IsLoadingSeasonDetails = false;
            }
        }
    }

    private void ResetSeasonDetails()
    {
        _detailsReads++;
        _hasDetails = false;
        ShowsSeasonDetails = false;
        IsLoadingSeasonDetails = false;
        SeasonDetailsFailed = false;
    }

    /// <summary>
    /// Names the episode a series' Play starts, "Resume S02E05": from the rows of a season the page has read, else from the
    /// episode itself, read once. Play keeps its plain words until then, and when the read fails.
    /// </summary>
    internal async Task ShowPlayTargetAsync(IReadOnlyList<Episode> rows, CancellationToken cancellationToken)
    {
        if (_item is not { Type: CatalogItemTypes.Series, PlayContentId: { Length: > 0 } id } || _serverBase is not { } server)
        {
            return;
        }
        if (SeriesNavigation.RowOf(rows, id) is { } row)
        {
            Name(SeriesNavigation.CodeOf(row, id));
            return;
        }
        if (_playTarget?.Id == id || _readingPlayTarget == id)
        {
            return;
        }
        _readingPlayTarget = id;
        int generation = _generation;
        var episode = await TryLoadAsync("play target", () => _catalog.GetItemAsync(server, id, images: _imageParameters, cancellationToken: cancellationToken),
            cancellationToken);
        if (_readingPlayTarget == id)
        {
            _readingPlayTarget = null;
        }
        if (generation == _generation && episode is { SeasonNumber: { } season, EpisodeNumber: { } number } && _item?.PlayContentId == id)
        {
            Name(DetailText.EpisodeCode(season, number));
        }

        void Name(string code)
        {
            if (_playTarget != (id, code))
            {
                _playTarget = (id, code);
                ShowPlayAction();
            }
        }
    }
}
