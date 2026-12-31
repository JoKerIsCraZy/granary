using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Settings;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// The cards of the episodes a season's listing lacks, as the web's useUnavailableEpisodeCards.tsx: those missing and those still
// to air (docs/ui-design.md, "Detail pages"). Silo's season listing leaves out an episode without a file, and a second one
// names those (docs/api-contract.md 7.7). An older server has no such list: there the calendar names them (7.13), one missing
// between those the library has or aired after its last, and one still to air. The cards come after the load, which does not
// wait for them, and take no part in playing, marking or the episodes' search: those work on the listed episodes alone.
public sealed partial class ItemDetailViewModel
{
    // The listed episodes' multi-episode files read at once, at most.
    private const int MaxParallelReads = 3;

    private IReadOnlyList<UnavailableEpisode> _places = [];
    // The runs of missing episodes the viewer unfolded, by their first one's number.
    private readonly HashSet<int> _unfolded = [];
    private CancellationTokenSource? _placing;
    // Where the last placing looked, so a listing read again can be placed again.
    private (Uri Server, string? SeriesId, int Season)? _placedAt;

    /// <summary>
    /// The season's episodes as shown: <see cref="Episodes"/>, with the cards of missing and upcoming ones among them. The
    /// page shows them in ranges (<see cref="ItemPageViewModel.Slides"/>).
    /// </summary>
    [ObservableProperty]
    internal partial IReadOnlyList<DetailEpisodeEntry> EpisodeGrid { get; private set; } = [];

    /// <summary>The item's own poster.</summary>
    internal Uri? Poster => _serverBase is { } server ? ArtworkUrl.Resolve(server, _item?.PosterUrl) : null;

    /// <summary>The series' poster, for a missing episode whose season has none; the series' page knows it.</summary>
    internal Uri? SeriesPoster
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                ShowEpisodeGrid();
            }
        }
    }

    /// <summary>What the season's missing episodes offer; null while it has none, or the server does not say.</summary>
    internal SeasonRequest? MissingRequest
    {
        get;
        private set
        {
            if (ReferenceEquals(field, value))
            {
                return;
            }
            if (field is { } last)
            {
                last.Failed -= OnMissingRequestFailed;
                last.IsShown = false;
            }
            field = value;
            value?.Failed += OnMissingRequestFailed;
        }
    }

    /// <summary>Says an error on the page the season is part of; without one the item shows it itself.</summary>
    internal Action<string>? SaysError { get; set; }

    /// <summary>The placing the last load started, for tests.</summary>
    internal Task Placing { get; private set; } = Task.CompletedTask;

    /// <summary>Unfolds a run of missing episodes, by its first one's number, or folds it into one card again.</summary>
    internal void FoldMissing(int first, bool folds)
    {
        if (folds ? _unfolded.Remove(first) : _unfolded.Add(first))
        {
            ShowEpisodeGrid();
        }
    }

    /// <summary>Every run is one card again, as when the page shows another season.</summary>
    internal void FoldEveryMissing()
    {
        if (_unfolded.Count > 0)
        {
            _unfolded.Clear();
            ShowEpisodeGrid();
        }
    }

    // After the episodes show, on the UI thread: the cards among the season's listed episodes. A newer load (Reset) and
    // leaving the page (Deactivate) stop it, and so does the load's own cancellation while the load still runs.
    private void StartPlacing(Uri server, string? seriesId, int? season, IReadOnlyList<Episode> listed, int generation,
        CancellationToken loadCancellation)
    {
        StopPlacing();
        if ((_airings is null && _unavailable is null) || season is not { } number || number < 0)
        {
            return;
        }
        _placedAt = (server, seriesId, number);
        var run = CancellationTokenSource.CreateLinkedTokenSource(loadCancellation);
        _placing = run;
        Placing = PlaceAsync(server, seriesId, number, listed, generation, run);
    }

    // A listing read again (a watched mark, a start or a stop) whose episodes changed is placed again: their numbers, the
    // last number a row of several plays, their ids or their air dates, which decide the days the calendar is asked about. A placing still on its way for the one before is dropped,
    // as its places would leave out a gap the new listing has. Until the new places come, the old ones stay, but none beside a
    // listed episode of its number (SeasonGaps.Among).
    private void PlaceAgainIfChanged(IReadOnlyList<Episode> before, IReadOnlyList<Episode> now, int generation)
    {
        if (_placedAt is not { } at
            || before.Select(e => (e.EpisodeNumber, e.RangeEnd, e.ContentId, e.AirDate))
                .SequenceEqual(now.Select(e => (e.EpisodeNumber, e.RangeEnd, e.ContentId, e.AirDate))))
        {
            return;
        }
        StartPlacing(at.Server, at.SeriesId, at.Season, now, generation, CancellationToken.None);
    }

    private void StopPlacing()
    {
        _placing?.Cancel();
        _placing?.Dispose();
        _placing = null;
    }

    private async Task PlaceAsync(Uri server, string? seriesId, int season, IReadOnlyList<Episode> listed, int generation,
        CancellationTokenSource run)
    {
        var cancellationToken = run.Token;
        string? profileId = _session.ProfileId;
        var offer = UnavailableEpisodesOffer.Unknown;
        IReadOnlyList<UnavailableEpisode>? places = null;
        try
        {
            offer = await OfferAsync(server, cancellationToken);
            places = offer switch
            {
                UnavailableEpisodesOffer.Available => await ListedAsUnavailableAsync(server, cancellationToken),
                UnavailableEpisodesOffer.Disabled => [],
                _ => await PlacesAsync(server, seriesId, season, listed, cancellationToken),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Another title loaded, or the page was left.
        }
        catch (Exception ex)
        {
            // A mistake of the placing's own: the season shows as listed, and the log says why.
            _logger.LogWarning(ex, "Placing the missing and upcoming episodes of item {ItemId} stopped", ItemId);
        }
        // On the page's thread, and only while this is still the page's placing: Reset and Deactivate stop and replace it.
        OnUiThread(() =>
        {
            if (!ReferenceEquals(_placing, run))
            {
                return;
            }
            bool current = generation == _generation && !cancellationToken.IsCancellationRequested;
            _placing = null;
            run.Dispose();
            if (places is not null && current)
            {
                _places = places;
                MissingRequest = offer == UnavailableEpisodesOffer.Available && !string.IsNullOrWhiteSpace(seriesId) && places.Any(p => p.IsMissing)
                    ? _seasonRequests?.Of(server, profileId, seriesId, _contentId, season) : null;
                ReadMissingRequest();
                ShowEpisodeGrid();
            }
        });
    }

    // Whether the server lists the episodes itself. A failed read counts as no: the season shows as listed.
    private async Task<UnavailableEpisodesOffer> OfferAsync(Uri server, CancellationToken cancellationToken)
    {
        if (_unavailable is null)
        {
            return UnavailableEpisodesOffer.Unknown;
        }
        try
        {
            return await _unavailable.GetAsync(server, cancellationToken);
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            _logger.LogWarning("Asking whether the server lists the missing episodes of item {ItemId} failed: {Failure}", ItemId,
                ApiFailureText.Describe(ex));
            return UnavailableEpisodesOffer.Disabled;
        }
    }

    // The server's own list. None when it cannot be read, whatever was known before: an older one would offer a request the
    // season may no longer need.
    private async Task<IReadOnlyList<UnavailableEpisode>> ListedAsUnavailableAsync(Uri server, CancellationToken cancellationToken)
    {
        // A season known only from its episodes has no id to ask with.
        if (_contentId.Length == 0)
        {
            return [];
        }
        var images = _imageParameters;
        var list = await TryLoadAsync("missing and upcoming episodes",
            () => _catalog.ListUnavailableEpisodesAsync(server, _contentId, images: images, cancellationToken: cancellationToken), cancellationToken);
        return list is null ? [] : UnavailableEpisodeCards.From(list.Items, server, CalendarNow.Of(_time).LocalToday);
    }

    // The season is on screen, or shows again: what it offers can have changed since it was asked last.
    private void ReadMissingRequest()
    {
        if (MissingRequest is not { } request)
        {
            return;
        }
        request.IsShown = _isActive && !IsSuspended;
        if (request.IsShown)
        {
            _ = request.ReadAsync();
        }
    }

    private void OnMissingRequestFailed(object? sender, string message) => (SaysError ?? ShowError)(message);

    // By the calendar, on an older server. Null when it cannot be read: the season shows as listed. Specials have none: the
    // calendar leaves season 0 out.
    private async Task<IReadOnlyList<UnavailableEpisode>?> PlacesAsync(Uri server, string? seriesId, int season, IReadOnlyList<Episode> listed,
        CancellationToken cancellationToken)
    {
        if (_airings is null || string.IsNullOrWhiteSpace(seriesId) || season == 0)
        {
            return [];
        }
        // What the profile may see decides what the calendar lists, so its answers are kept per profile.
        string? profileId = _session.ProfileId;
        var last = listed.Where(e => e.EpisodeNumber > 0).MaxBy(e => e.EpisodeNumber);
        var clock = CalendarNow.Of(_time);
        var gaps = last is null ? [] : SeasonGaps.Find(listed);
        List<EpisodeAiring> airings = [];
        try
        {
            var reads = SeasonGaps.Windows(gaps, last, clock.Today)
                .Select(w => _airings.GetAsync(server, profileId, seriesId, w.Start, w.End, clock.TimeZone, cancellationToken)).ToList();
            foreach (var read in await Task.WhenAll(reads))
            {
                airings.AddRange(read);
            }
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            _logger.LogWarning("Placing the missing and upcoming episodes of item {ItemId} failed: {Failure}", ItemId, ApiFailureText.Describe(ex));
            return null;
        }
        var planned = SeasonGaps.Places(season, gaps, last, airings, clock.Now, clock.Today, clock.Zone);
        // A server that lists a double episode's second half has no gap hiding one; for another, the episode before a place is
        // read, and one that cannot be read keeps its places out.
        if (SeasonGaps.ListsBothHalves(listed))
        {
            return [.. planned.Select(p => p.Place)];
        }
        var held = await HeldAsync(server, profileId, [.. planned.Select(p => p.HeldBy).OfType<Episode>().DistinctBy(e => e.ContentId)], cancellationToken);
        return [.. planned.Where(p => p.HeldBy is not { } by || held.GetValueOrDefault(by.ContentId) is { } spans && !spans.Contains(p.Place.EpisodeNumber))
            .Select(p => p.Place)];
    }

    // The numbers each episode's multi-episode file holds, null for one that cannot be read; a few episodes at a time.
    private async Task<Dictionary<string, IReadOnlyCollection<int>?>> HeldAsync(Uri server, string? profileId, IReadOnlyList<Episode> episodes,
        CancellationToken cancellationToken)
    {
        if (episodes.Count == 0)
        {
            return [];
        }
        using var slots = new SemaphoreSlim(MaxParallelReads);
        var reads = episodes.Select(async episode =>
        {
            await slots.WaitAsync(cancellationToken);
            try
            {
                return (episode.ContentId, Spans: await SpannedAsync(server, profileId, episode, cancellationToken));
            }
            finally
            {
                slots.Release();
            }
        }).ToList();
        return (await Task.WhenAll(reads)).ToDictionary(read => read.ContentId, read => read.Spans);
    }

    private async Task<IReadOnlyCollection<int>?> SpannedAsync(Uri server, string? profileId, Episode episode, CancellationToken cancellationToken)
    {
        if (_spans is null)
        {
            return null;
        }
        try
        {
            return await _spans.GetAsync(server, profileId, episode.ContentId, cancellationToken);
        }
        // ArgumentException: an episode id the client refuses to put in a path.
        catch (Exception ex) when (ex is ArgumentException || ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            _logger.LogWarning("Reading the files of episode {EpisodeId} failed, the places after it stay out: {Failure}", episode.ContentId,
                ApiFailureText.Describe(ex));
            return null;
        }
    }

    // Each card goes before the first episode numbered after it; one whose episode the listing now has is gone. The same
    // entries again change nothing.
    private void ShowEpisodeGrid()
    {
        var next = SeasonGaps.Among(_episodes, Episodes, UnavailableCards());
        if (!next.SequenceEqual(EpisodeGrid))
        {
            EpisodeGrid = next;
        }
    }

    private IReadOnlyList<DetailEpisodeEntry> UnavailableCards()
    {
        if (_places.Count == 0 || _placedAt is not { } at)
        {
            return [];
        }
        // Until the profile's switches are known, a still could give away what it hides.
        bool hidesStills = _spoilers is { } spoilers
            && (spoilers.Shown.HidesImages || spoilers.State is EpisodeSpoilerState.Loading or EpisodeSpoilerState.Unavailable);
        return UnavailableEpisodeCards.Of(at.Season, SeasonGaps.Unlisted(_episodes, _places), _episodes.Select(e => e.EpisodeNumber), _unfolded,
            CalendarNow.Of(_time).LocalToday, new UnavailableArt(null, Poster, SeriesPoster), hidesStills,
            MissingRequest);
    }
}
