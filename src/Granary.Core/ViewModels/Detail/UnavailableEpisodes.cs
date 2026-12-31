using System.Globalization;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Auth;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;

namespace Granary.Core.ViewModels.Detail;

/// <summary>An episode of a season that the library has no file for, as the server lists it or the calendar names it.</summary>
/// <param name="IsMissing">It aired; else it is still to air.</param>
/// <param name="Title">"S01E05 · Title", or "Episode 5" for one only its number tells of.</param>
/// <param name="AirDate">The viewer's day it airs; null for one only its number tells of.</param>
/// <param name="StillUrl">Its own still, never other artwork standing in.</param>
public sealed record UnavailableEpisode(int EpisodeNumber, bool IsMissing, string Title, DateOnly? AirDate = null, Uri? StillUrl = null);

/// <summary>What the server says about a season's episodes without a file.</summary>
public enum UnavailableEpisodesOffer
{
    /// <summary>An older server, without the list: the calendar names the episodes instead.</summary>
    Unknown,

    /// <summary>An administrator turned it off: no such episode shows.</summary>
    Disabled,
    Available,
}

/// <summary>
/// Whether the server lists a season's episodes without a file (docs/api-contract.md 7.7), asked again after a minute, as the
/// web does. A change of server, profile or session forgets it. One for the whole app.
/// </summary>
public sealed class UnavailableEpisodesSupport
{
    /// <summary>How long an answer is used again.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(1);

    private readonly CatalogApi _catalog;
    private readonly KeptAnswers<string, UnavailableEpisodesOffer> _kept;

    public UnavailableEpisodesSupport(CatalogApi catalog, ISessionManager session, TimeProvider time)
    {
        _catalog = catalog;
        _kept = new(time, KeepFor, SeriesAirings.GiveUpAfter);
        session.Changed += (_, _) => _kept.Clear();
    }

    public Task<UnavailableEpisodesOffer> GetAsync(Uri server, CancellationToken cancellationToken) =>
        _kept.GetAsync(server.AbsoluteUri, giveUp => ReadAsync(server, giveUp), cancellationToken);

    private async Task<UnavailableEpisodesOffer> ReadAsync(Uri server, CancellationToken cancellationToken)
    {
        try
        {
            var capability = await _catalog.GetUnavailableEpisodesCapabilityAsync(server, cancellationToken);
            return capability.IsAvailable ? UnavailableEpisodesOffer.Available : UnavailableEpisodesOffer.Disabled;
        }
        catch (SiloApiException ex) when (ex.Status == 404)
        {
            return UnavailableEpisodesOffer.Unknown;
        }
    }
}

/// <summary>
/// The cards of a season's missing and upcoming episodes, as the web's <c>lib/upcomingEpisodes.ts</c> and
/// <c>useUnavailableEpisodeCards.tsx</c>: more than three missing ones in a row are one stack until the viewer unfolds it.
/// </summary>
internal static class UnavailableEpisodeCards
{
    /// <summary>More missing episodes in a row than this are one stack.</summary>
    public const int StackThreshold = 3;

    /// <summary>The server's list as the page shows it: an episode that airs today or later is upcoming, an earlier one missing.</summary>
    public static IReadOnlyList<UnavailableEpisode> From(IEnumerable<Episode> episodes, Uri server, DateOnly today)
    {
        List<UnavailableEpisode> all = [];
        foreach (var episode in episodes)
        {
            if (!DateOnly.TryParseExact(episode.AirDate?.Length >= 10 ? episode.AirDate[..10] : null, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var airs))
            {
                continue;
            }
            all.Add(new UnavailableEpisode(episode.EpisodeNumber, airs < today, DetailText.EpisodeTitle(episode.SeasonNumber, episode.EpisodeNumber, episode.Title),
                airs, episode.StillIsEpisodeStill == false ? null : ArtworkUrl.Resolve(server, episode.StillUrl)));
        }
        return all;
    }

    /// <summary>The episodes' cards by number.</summary>
    /// <param name="episodes">Those the season's listing does not have.</param>
    /// <param name="listed">The numbers of the season's listed rows, which end a run of missing ones.</param>
    /// <param name="unfolded">The runs the viewer unfolded, by their first episode's number.</param>
    /// <param name="posters">The season's and the series' poster, for an episode without a still to show.</param>
    /// <param name="request">What the missing ones offer; null when nothing can be asked for.</param>
    public static IReadOnlyList<DetailEpisodeEntry> Of(int season, IReadOnlyList<UnavailableEpisode> episodes, IEnumerable<int> listed,
        IReadOnlySet<int> unfolded, DateOnly today, UnavailableArt posters, bool hidesStills, SeasonRequest? request)
    {
        List<DetailEpisodeEntry> cards = [];
        List<int> shown = [.. listed, .. episodes.Where(e => !e.IsMissing).Select(e => e.EpisodeNumber)];
        foreach (var run in Runs(episodes.Where(e => e.IsMissing).OrderBy(e => e.EpisodeNumber), shown))
        {
            int first = run[0].EpisodeNumber;
            if (run.Count <= StackThreshold)
            {
                cards.AddRange(run.Select(e => Card(e, null)));
            }
            else if (unfolded.Contains(first))
            {
                var whole = new MissingRun(first, run.Count);
                cards.AddRange(run.Select((e, i) => Card(e, i == 0 || i == run.Count - 1 ? whole : null)));
            }
            else
            {
                cards.Add(Stack(season, run, Art(run[0]), request));
            }
        }
        cards.AddRange(episodes.Where(e => !e.IsMissing).Select(e => Card(e, null)));
        return [.. cards.OrderBy(card => card.FirstNumber)];

        DetailEpisodePlaceholder Card(UnavailableEpisode episode, MissingRun? run) =>
            Place(episode, today, Art(episode)) with { Request = episode.IsMissing ? request : null, Run = run };

        UnavailableArt Art(UnavailableEpisode episode) => posters with { Still = hidesStills ? null : episode.StillUrl };
    }

    // Missing episodes with nothing shown between them.
    private static List<List<UnavailableEpisode>> Runs(IEnumerable<UnavailableEpisode> missing, IReadOnlyList<int> shown)
    {
        List<List<UnavailableEpisode>> runs = [];
        foreach (var episode in missing)
        {
            if (runs.Count > 0 && runs[^1][^1].EpisodeNumber is var previous && !shown.Any(n => n > previous && n < episode.EpisodeNumber))
            {
                runs[^1].Add(episode);
            }
            else
            {
                runs.Add([episode]);
            }
        }
        return runs;
    }

    private static DetailEpisodePlaceholder Place(UnavailableEpisode episode, DateOnly today, UnavailableArt art)
    {
        string date = episode.AirDate is { } airs ? MediaCardFactory.FormatDate(airs) : "";
        if (episode.IsMissing)
        {
            return new DetailEpisodePlaceholder(episode.EpisodeNumber, IsMissing: true, episode.Title)
            {
                Pill = date.Length > 0 ? AppText.Get("web.detail.missing.aired", ("date", date)) : "",
                AccessibleName = date.Length > 0 ? AppText.Get("web.detail.missing.cardLabel", ("title", episode.Title), ("date", date))
                    : AppText.Get("granary.detail.missingEpisodeName", ("episode", episode.EpisodeNumber)),
                Art = art,
            };
        }
        int days = episode.AirDate is { } day ? day.DayNumber - today.DayNumber : 0;
        return new DetailEpisodePlaceholder(episode.EpisodeNumber, IsMissing: false, episode.Title)
        {
            Pill = days == 0 ? AppText.Get("web.detail.upcoming.airsToday") : AppText.Get("web.detail.upcoming.airs", ("date", date)),
            Relative = days switch
            {
                1 => AppText.Get("web.detail.upcoming.tomorrow"),
                > 1 => AppText.Get("web.detail.upcoming.inDays", ("count", days)),
                _ => "",
            },
            AccessibleName = AppText.Get("web.detail.upcoming.cardLabel", ("title", episode.Title), ("date", date)),
            Art = art,
        };
    }

    private static DetailMissingStack Stack(int season, List<UnavailableEpisode> run, UnavailableArt art, SeasonRequest? request)
    {
        var (first, last) = (run[0], run[^1]);
        string from = DetailText.EpisodeCode(season, first.EpisodeNumber);
        string to = DetailText.EpisodeCode(season, last.EpisodeNumber);
        string aired = (first.AirDate, last.AirDate) switch
        {
            ({ } start, { } end) when start == end => AppText.Get("web.detail.missing.aired", ("date", MediaCardFactory.FormatDate(start))),
            ({ } start, { } end) => AppText.Get("web.detail.missing.stackAired", ("first", MediaCardFactory.FormatDate(start)),
                ("last", MediaCardFactory.FormatDate(end))),
            _ => "",
        };
        return new DetailMissingStack(first.EpisodeNumber, last.EpisodeNumber, run.Count)
        {
            Caption = DetailText.EpisodeRangeCode(season, first.EpisodeNumber, last.EpisodeNumber),
            Aired = aired,
            AccessibleName = AppText.Get("web.detail.missing.stackLabel", ("count", run.Count), ("first", from), ("last", to)),
            Art = art,
            Request = request,
        };
    }
}
