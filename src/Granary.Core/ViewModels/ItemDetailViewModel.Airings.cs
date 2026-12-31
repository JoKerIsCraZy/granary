using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Catalog;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// The places of the episodes a season's listing lacks, Granary's own (docs/ui-design.md, "Detail pages"): one missing between
// those the library has or aired after its last, and one still to air. Silo's season listing leaves out an episode without
// a file; the calendar still names it (docs/api-contract.md 7.13). The season shows them among its episodes. The places come
// after the load, which does not wait for them, and take no part in playing, marking or spoilers: those work on the listed
// episodes alone.
public sealed partial class ItemDetailViewModel
{
    // The listed episodes' multi-episode files read at once, at most.
    private const int MaxParallelReads = 3;

    private IReadOnlyList<DetailEpisodePlaceholder> _places = [];
    private CancellationTokenSource? _placing;
    // Where the last placing looked, so a listing read again can be placed again.
    private (Uri Server, string SeriesId, int Season)? _placedAt;

    /// <summary>
    /// The season's episodes as shown: <see cref="Episodes"/>, with the places of missing and upcoming ones among them. The
    /// page shows them in ranges (<see cref="ItemPageViewModel.Slides"/>).
    /// </summary>
    [ObservableProperty]
    internal partial IReadOnlyList<DetailEpisodeEntry> EpisodeGrid { get; private set; } = [];

    /// <summary>The placing the last load started, for tests.</summary>
    internal Task Placing { get; private set; } = Task.CompletedTask;

    // After the episodes show, on the UI thread: the places among the season's listed episodes. A newer load (Reset) and
    // leaving the page (Deactivate) stop it, and so does the load's own cancellation while the load still runs. Specials have
    // no places: the calendar leaves season 0 out.
    private void StartPlacing(Uri server, string? seriesId, int? season, IReadOnlyList<Episode> listed, int generation,
        CancellationToken loadCancellation)
    {
        StopPlacing();
        if (_airings is null || string.IsNullOrWhiteSpace(seriesId) || season is not { } number || number <= 0)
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

    private async Task PlaceAsync(Uri server, string seriesId, int season, IReadOnlyList<Episode> listed, int generation,
        CancellationTokenSource run)
    {
        var cancellationToken = run.Token;
        IReadOnlyList<DetailEpisodePlaceholder>? places = null;
        try
        {
            places = await PlacesAsync(server, seriesId, season, listed, cancellationToken);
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
                ShowEpisodeGrid();
            }
        });
    }

    // Null when the calendar cannot be read: the season shows as listed.
    private async Task<IReadOnlyList<DetailEpisodePlaceholder>?> PlacesAsync(Uri server, string seriesId, int season, IReadOnlyList<Episode> listed,
        CancellationToken cancellationToken)
    {
        // What the profile may see decides what the calendar lists, so its answers are kept per profile.
        string? profileId = _session.ProfileId;
        var last = listed.Where(e => e.EpisodeNumber > 0).MaxBy(e => e.EpisodeNumber);
        var clock = CalendarNow.Of(_time);
        var gaps = last is null ? [] : SeasonGaps.Find(listed);
        List<EpisodeAiring> airings = [];
        try
        {
            var reads = SeasonGaps.Windows(gaps, last, clock.Today)
                .Select(w => _airings!.GetAsync(server, profileId, seriesId, w.Start, w.End, clock.TimeZone, cancellationToken)).ToList();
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

    // Each place goes before the first episode numbered after it; one whose episode the listing now has is gone. The same
    // entries again change nothing.
    private void ShowEpisodeGrid()
    {
        var next = SeasonGaps.Among<DetailEpisodeEntry>(_episodes, Episodes, _places, place => place);
        if (!next.SequenceEqual(EpisodeGrid))
        {
            EpisodeGrid = next;
        }
    }
}
