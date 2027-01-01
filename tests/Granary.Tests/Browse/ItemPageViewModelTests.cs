using System.Collections.Specialized;
using Granary.Core.Abstractions;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Detail;
using Granary.Tests.Catalog;
using static Granary.Tests.Browse.ItemDetailFixture;
using static Granary.Tests.Browse.ItemDetailPayloads;

namespace Granary.Tests.Browse;

/// <summary>
/// A title's page as one: a series, a season and an episode open the same page, whose hero and episodes change in place (the
/// web's SeriesContent.tsx, SeasonPicker.tsx and EpisodeCarousel.tsx).
/// </summary>
public sealed class ItemPageViewModelTests
{
    private readonly ItemDetailFixture _fixture = new();

    // Season 1 as a long season: 1 to count, each episode an hour of nothing.
    private static string Long(int count, int watched = 0) =>
        "{ \"items\": [" + string.Join(", ", Enumerable.Range(1, count).Select(n =>
            $"{{ \"content_id\": \"e{n}\", \"season_number\": 1, \"episode_number\": {n}, \"title\": \"Part {n}\", "
            + $"\"user_data\": {{ \"played\": {(n <= watched ? "true" : "false")}, \"watched_count\": {(n <= watched ? 1 : 0)}, "
            + $"\"unplayed_count\": {(n <= watched ? 0 : 1)}, \"in_progress_count\": 0 }} }}")) + "] }";

    // A series of one long season that would play this episode next.
    private void LongSeason(int count, string play, int watched = 0)
    {
        _fixture.Series($$"""
            { "items": [{ "content_id": "season-1", "season_number": 1, "title": "Season 1", "episode_count": {{count}}, "play_content_id": "{{play}}",
              "user_data": { "played": false, "watched_count": {{watched}}, "unplayed_count": {{count - watched}}, "in_progress_count": 0 } }] }
            """)
            .Get(ItemPath(SeriesId), Ok(Series.Replace(EpisodeId, play, StringComparison.Ordinal).Replace("\"play_season_number\": 3", "\"play_season_number\": 1", StringComparison.Ordinal)))
            .Get(SeasonItemEpisodesPath("season-1"), Ok(Long(count, watched)));
    }

    // One of the long season's episodes as its own item.
    private void LongSeasonsEpisode(int number) => _fixture.Get(ItemPath("e" + number), Ok(Episode.Replace(EpisodeId, "e" + number, StringComparison.Ordinal)
        .Replace("\"season_number\": 3", "\"season_number\": 1", StringComparison.Ordinal)
        .Replace("\"episode_number\": 1", "\"episode_number\": " + number, StringComparison.Ordinal)
        .Replace("\"title\": \"Chapter 1\"", $"\"title\": \"Part {number}\"", StringComparison.Ordinal)));

    private static List<string> Ids(ItemPageViewModel page) => [.. page.Slides.Cast<DetailEpisode>().Select(e => e.Id)];

    [Fact]
    public async Task AMovie_IsItsOwnPage()
    {
        _fixture.Movie();

        var page = await _fixture.LoadPageAsync(MovieId);

        Assert.True(page.IsReady);
        Assert.Same(page.Main, page.Hero);
        Assert.Equal("Masterplan", page.Hero.DisplayTitle);
        Assert.Single(page.Main.Similar, card => card.Id == "movie-tmdb-1002");
        Assert.Equal(EpisodesState.None, page.EpisodesState);
        Assert.Empty(page.SeasonPills);
        Assert.False(page.ShowsEpisode);
    }

    [Fact]
    public async Task ASeries_OpensOnTheSeasonOfTheEpisodeToPlay_WithItMarked()
    {
        var page = await _fixture.Series().LoadPageAsync(SeriesId);

        Assert.True(page.IsReady);
        Assert.Same(page.Main, page.Hero);
        Assert.Equal(EpisodesState.Ready, page.EpisodesState);
        Assert.Equal(["Specials", "Season 2", "Season 1", "Season 3"], page.SeasonPills.Select(p => p.Label));
        Assert.Equal([false, false, false, true], page.SeasonPills.Select(p => p.IsSelected));
        Assert.Equal([EpisodeId, Episode2Id], Ids(page));
        Assert.Equal(EpisodeId, page.CurrentSlideId);
        Assert.Equal("4 of 8 episodes", page.SeasonProgress);
        Assert.Equal("Season 3·More", page.SeasonMoreLabel);
        Assert.Equal("Resume S03E01", page.Main.PlayLabel);
        Assert.False(page.HasRanges);
        Assert.Empty(_fixture.Navigation.Replacements);
    }

    [Fact]
    public async Task ASeriesOfOneSeason_HasNoPills()
    {
        _fixture.Series(SingleSeason).Get(SeasonItemEpisodesPath("season-96677-1"), Ok(SeasonOneEpisodes));

        var page = await _fixture.LoadPageAsync(SeriesId);

        Assert.False(page.HasSeasonPills);
        Assert.Equal(["episode-tmdb-96677-1-1", "episode-tmdb-96677-1-2"], Ids(page));
        Assert.Empty(_fixture.Artwork.Urls);
    }

    [Fact]
    public async Task ASeasonLink_OpensTheSeries_OnThatSeason()
    {
        _fixture.Series().Season().Get(ItemPath("season-96677-1"), Ok(Season.Replace(Season3Id, "season-96677-1", StringComparison.Ordinal)
            .Replace("\"season_number\": 3", "\"season_number\": 1", StringComparison.Ordinal)));

        var page = await _fixture.LoadPageAsync("season-96677-1");

        Assert.Equal("Lupin", page.Hero.DisplayTitle);
        Assert.Equal("Season 1", Assert.Single(page.SeasonPills, p => p.IsSelected).Label);
        Assert.Equal(["episode-tmdb-96677-1-1", "episode-tmdb-96677-1-2"], Ids(page));
        // Its item was read for the link; its list only once.
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-1")));
    }

    [Fact]
    public async Task AnEpisodeLink_OpensTheSeries_WithTheEpisodeInItsHero()
    {
        var page = await _fixture.Series().Episode().LoadPageAsync(EpisodeId);

        Assert.True(page.ShowsEpisode);
        Assert.Same(page.Episode, page.Hero);
        Assert.Equal("S03E01 · Chapter 1", page.Hero.DisplayTitle);
        Assert.Equal("← Back to Lupin", page.BackToSeriesText);
        Assert.Equal(new Uri("https://cdn.example/lupin-logo.png"), page.Hero.LogoUrl);
        Assert.Equal([EpisodeId, Episode2Id], Ids(page));
        Assert.Equal(EpisodeId, page.CurrentSlideId);
        // The series' own sections stay under it.
        Assert.NotEmpty(page.Main.Similar);
    }

    [Fact]
    public async Task AnEpisode_WhoseSeriesCannotBeRead_ShowsWhy()
    {
        _fixture.Episode().Get(ItemPath(SeriesId), Busy(), Ok(Series)).Get(SimilarPath(SeriesId), Ok(SeriesSimilar)).EpisodeLists();

        var page = await _fixture.LoadPageAsync(EpisodeId);

        Assert.True(page.HasLoadError);
        Assert.Equal("The server is busy, try again.", page.LoadErrorText);

        await page.RetryCommand.ExecuteAsync(null);

        Assert.True(page.IsReady);
        Assert.Equal(EpisodeId, page.Hero.ContentId);
    }

    [Fact]
    public async Task ATitleThatIsGone_SaysSo()
    {
        _fixture.Get(ItemPath("movie-gone"), Profiles.ScriptedSilo.Problem(404, Core.Api.ProblemCodes.NotFound));

        var page = await _fixture.LoadPageAsync("movie-gone");

        Assert.True(page.IsNotFound);
    }

    [Fact]
    public async Task AnotherSeason_ShowsInPlace_AndKeepsOnePageInTheHistory()
    {
        var page = await _fixture.Series().LoadPageAsync(SeriesId);

        page.SelectSeasonCommand.Execute(page.SeasonPills[2]);
        await page.Choosing;

        Assert.Equal(["episode-tmdb-96677-1-1", "episode-tmdb-96677-1-2"], Ids(page));
        Assert.Equal("Season 1", Assert.Single(page.SeasonPills, p => p.IsSelected).Label);
        Assert.Equal("10 of 10 episodes", page.SeasonProgress);
        Assert.Null(page.CurrentSlideId);
        Assert.Equal(["season-96677-1"], _fixture.Navigation.Replacements);
        Assert.Empty(_fixture.Navigation.Navigations);

        // Back on the first one, nothing is read again.
        page.SelectSeasonCommand.Execute(page.SeasonPills[3]);
        await page.Choosing;

        Assert.Equal([EpisodeId, Episode2Id], Ids(page));
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath(Season3Id)));
    }

    [Fact]
    public async Task AChosenEpisode_TakesTheHero_AndBackToTheSeriesGivesItBack()
    {
        _fixture.Series().Episode().Get(ItemPath(Episode2Id), Ok(Episode.Replace(EpisodeId, Episode2Id, StringComparison.Ordinal)
            .Replace("\"episode_number\": 1", "\"episode_number\": 2", StringComparison.Ordinal)
            .Replace("\"title\": \"Chapter 1\"", "\"title\": \"Chapter 2\"", StringComparison.Ordinal)));
        var page = await _fixture.LoadPageAsync(SeriesId);

        page.SelectEpisodeCommand.Execute(page.Slides[1]);
        Assert.Equal(Episode2Id, page.CurrentSlideId);
        await page.Choosing;

        Assert.Equal("S03E02 · Chapter 2", page.Hero.DisplayTitle);
        Assert.Null(page.PendingEpisodeId);
        Assert.Equal([Episode2Id], _fixture.Navigation.Replacements);

        page.ShowSeriesCommand.Execute(null);

        Assert.Same(page.Main, page.Hero);
        Assert.False(page.ShowsEpisode);
        Assert.Equal(EpisodeId, page.CurrentSlideId);
        Assert.Equal([Episode2Id, Season3Id], _fixture.Navigation.Replacements);
    }

    [Fact]
    public async Task TheBackdrop_FollowsTheHero_AndChangesOnlyForAnotherPicture()
    {
        _fixture.Series().Episode().Get(ItemPath(Episode2Id), Ok(Episode.Replace(EpisodeId, Episode2Id, StringComparison.Ordinal)));
        var page = await _fixture.LoadPageAsync(SeriesId);
        Assert.Equal(Art("/api/v2/artwork/series/96677/backdrop/w1280.webp?exp=1&sig=b"), page.BackdropUrl);

        page.SelectEpisodeCommand.Execute(page.Slides[0]);
        await page.Choosing;
        Assert.Equal(page.Hero.BackdropUrl, page.BackdropUrl);
        var still = page.BackdropUrl;
        int changes = 0;
        page.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(page.BackdropUrl) ? 1 : 0;

        // The other episode's picture is the same one.
        page.SelectEpisodeCommand.Execute(page.Slides[1]);
        await page.Choosing;
        Assert.Equal(Episode2Id, page.Hero.ContentId);
        Assert.Equal((still, 0), (page.BackdropUrl, changes));

        page.ShowSeriesCommand.Execute(null);
        Assert.Equal(page.Main.BackdropUrl, page.BackdropUrl);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task TheLastTitle_StaysInTheHero_UntilTheChosenEpisodeIsRead()
    {
        var (held, gate) = Held();
        _fixture.Series().Get(ItemPath(Episode2Id), held);
        var page = await _fixture.LoadPageAsync(SeriesId);

        page.SelectEpisodeCommand.Execute(page.Slides[1]);

        Assert.NotNull(page.PendingEpisodeId);
        Assert.Same(page.Main, page.Hero);
        Assert.Equal(Episode2Id, page.CurrentSlideId);
        gate.SetResult(await Ok(Episode.Replace(EpisodeId, Episode2Id, StringComparison.Ordinal))());
        await page.Choosing;

        Assert.Null(page.PendingEpisodeId);
        Assert.Equal(Episode2Id, page.Hero.ContentId);
    }

    [Fact]
    public async Task AnEpisodeThatCannotBeRead_LeavesThePageAsItWas_AndSaysWhy()
    {
        _fixture.Series().Get(ItemPath(Episode2Id), Busy());
        var page = await _fixture.LoadPageAsync(SeriesId);

        page.SelectEpisodeCommand.Execute(page.Slides[1]);
        await page.Choosing;

        Assert.Same(page.Main, page.Hero);
        Assert.Null(page.PendingEpisodeId);
        Assert.Equal(EpisodeId, page.CurrentSlideId);
        Assert.Equal("The server is busy, try again.", page.Hero.ActionError);
        Assert.Equal([Episode2Id, Season3Id], _fixture.Navigation.Replacements);
    }

    [Fact]
    public async Task ASecondChoice_DropsTheFirst()
    {
        var (held, gate) = Held();
        _fixture.Series().Episode().Get(ItemPath(Episode2Id), held);
        var page = await _fixture.LoadPageAsync(SeriesId);
        page.SelectEpisodeCommand.Execute(page.Slides[1]);
        var first = page.Choosing;

        page.SelectEpisodeCommand.Execute(page.Slides[0]);
        await page.Choosing;
        gate.SetResult(await Ok(Episode.Replace(EpisodeId, Episode2Id, StringComparison.Ordinal))());
        await first;

        Assert.Equal(EpisodeId, page.Hero.ContentId);
        Assert.Null(page.PendingEpisodeId);
    }

    [Fact]
    public async Task TheOtherSeasons_StillsAreFetchedAhead()
    {
        await _fixture.Series().LoadPageAsync(SeriesId);

        Assert.Equal([Art("/api/v2/artwork/episodes/11/w400.webp?exp=1&sig=s11")], _fixture.Artwork.Urls);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath(Season3Id)));
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-2")));
    }

    [Fact]
    public async Task LeavingThePage_StopsTheStillsOnTheirWay()
    {
        var page = await _fixture.Series().LoadPageAsync(SeriesId);
        page.Activate();
        Assert.False(_fixture.Artwork.LastToken.IsCancellationRequested);

        page.Deactivate();

        Assert.True(_fixture.Artwork.LastToken.IsCancellationRequested);
    }

    [Fact]
    public async Task ASeasonReadAhead_ShowsAtOnce_WithoutAskingAgain()
    {
        var page = await _fixture.Series().LoadPageAsync(SeriesId);
        _fixture.Get(SeasonItemEpisodesPath("season-96677-1"), Busy());

        page.SelectSeasonCommand.Execute(page.SeasonPills[2]);

        Assert.Equal(["episode-tmdb-96677-1-1", "episode-tmdb-96677-1-2"], Ids(page));
        await page.Choosing;
        Assert.Equal(EpisodesState.Ready, page.EpisodesState);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-1")));
    }

    [Fact]
    public async Task ASeasonReadAhead_IsReadAgain_OnceTheViewersStateChanged()
    {
        var page = await _fixture.Series().LoadPageAsync(SeriesId);
        _fixture.Changes.Report();

        page.SelectSeasonCommand.Execute(page.SeasonPills[2]);
        await page.Choosing;

        Assert.Equal(["episode-tmdb-96677-1-1", "episode-tmdb-96677-1-2"], Ids(page));
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-1")).Count());
    }

    [Fact]
    public async Task ASeasonReadAhead_IsReadAgain_OnAPageOpenForLong()
    {
        var page = await _fixture.Series().LoadPageAsync(SeriesId);
        _fixture.Clock.Advance(SeriesAirings.KeepFor);

        page.SelectSeasonCommand.Execute(page.SeasonPills[2]);
        await page.Choosing;

        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-1")).Count());
    }

    [Fact]
    public async Task FailedSeasons_SaySo_AndTryAgain()
    {
        _fixture.Series().Get(SeasonsPath(SeriesId), Busy(), Ok(SeriesSeasons));
        var page = await _fixture.LoadPageAsync(SeriesId);
        Assert.Equal(EpisodesState.SeasonsFailed, page.EpisodesState);

        await page.RetrySeasonsCommand.ExecuteAsync(null);
        await page.Choosing;

        Assert.Equal(EpisodesState.Ready, page.EpisodesState);
        Assert.Equal([EpisodeId, Episode2Id], Ids(page));
    }

    [Fact]
    public async Task FailedEpisodes_SaySo_AndTryAgain()
    {
        _fixture.Series().Get(SeasonItemEpisodesPath(Season3Id), Busy(), Ok(SeasonEpisodes));
        var page = await _fixture.LoadPageAsync(SeriesId);
        Assert.Equal(EpisodesState.EpisodesFailed, page.EpisodesState);
        Assert.Equal(4, page.SeasonPills.Count);

        page.RetryEpisodesCommand.Execute(null);
        await page.Choosing;

        Assert.Equal(EpisodesState.Ready, page.EpisodesState);
        Assert.Equal(2, page.Slides.Count);
    }

    [Fact]
    public async Task ASeasonWithoutEpisodes_SaysSo()
    {
        var page = await _fixture.Series().LoadPageAsync(SeriesId);

        page.SelectSeasonCommand.Execute(page.SeasonPills[1]);
        await page.Choosing;

        Assert.Equal(EpisodesState.NoEpisodes, page.EpisodesState);
        Assert.Empty(page.Slides);
    }

    [Fact]
    public async Task ASeasonTheSeriesDoesNotHave_IsNotFound()
    {
        _fixture.Series().Get(ItemPath("season-9"), Ok(Season.Replace(Season3Id, "season-9", StringComparison.Ordinal)
            .Replace("\"season_number\": 3", "\"season_number\": 9", StringComparison.Ordinal)))
            .Get(SeasonItemEpisodesPath("season-9"), Ok(NoEpisodes));

        var page = await _fixture.LoadPageAsync("season-9");

        Assert.Equal(EpisodesState.SeasonNotFound, page.EpisodesState);
        Assert.Equal(4, page.SeasonPills.Count);
        Assert.DoesNotContain(page.SeasonPills, p => p.IsSelected);
    }

    [Fact]
    public async Task ALongSeason_OpensOnTheRangeOfTheEpisodeToPlay_OneCardBeforeIt()
    {
        LongSeason(120, "e73", watched: 72);

        var page = await _fixture.LoadPageAsync(SeriesId);

        Assert.True(page.HasRanges);
        Assert.Equal((1, "51–100", "1–50", "101–120"), (page.Range, page.RangeLabel, page.PreviousRangeLabel, page.NextRangeLabel));
        Assert.Equal("e51", Ids(page)[0]);
        Assert.Equal(50, page.Slides.Count);
        Assert.Equal("e73", page.CurrentSlideId);
        Assert.Equal(21, page.LeadingSlide);
        Assert.Equal("S01E73", page.TargetCode);
        Assert.Equal((50, 120), (page.FirstSlide, page.SlideCount));
    }

    [Fact]
    public async Task TheRangeButtons_GoThroughTheSeason_AndTheTargetGoesBack()
    {
        LongSeason(120, "e73", watched: 72);
        var page = await _fixture.LoadPageAsync(SeriesId);
        int moves = 0;
        page.Repositioned += (_, _) => moves++;

        page.ShowNextRangeCommand.Execute(null);

        Assert.Equal((2, 0, 1), (page.Range, page.LeadingSlide, moves));
        Assert.Equal(20, page.Slides.Count);
        Assert.False(page.ShowNextRangeCommand.CanExecute(null));
        // Paged back by the arrow, the range before shows from its end.
        page.ShowRange(1, atEnd: true);
        Assert.Equal((1, 49), (page.Range, page.LeadingSlide));

        page.ShowPreviousRangeCommand.Execute(null);
        Assert.Equal(0, page.Range);
        Assert.False(page.ShowPreviousRangeCommand.CanExecute(null));

        page.ShowTargetCommand.Execute(null);

        // Under the series the target only comes into view.
        Assert.Equal((1, 21), (page.Range, page.LeadingSlide));
        Assert.False(page.ShowsEpisode);
    }

    [Fact]
    public async Task UnderAnEpisode_TheTargetOpensInTheHero()
    {
        LongSeason(120, "e73", watched: 72);
        LongSeasonsEpisode(5);
        LongSeasonsEpisode(73);
        var page = await _fixture.LoadPageAsync("e5");
        Assert.Equal((0, "e5"), (page.Range, page.CurrentSlideId));

        page.ShowTargetCommand.Execute(null);
        await page.Choosing;

        Assert.Equal("e73", page.Hero.ContentId);
        Assert.Equal((1, "e73"), (page.Range, page.CurrentSlideId));
    }

    [Fact]
    public async Task TheRow_StaysWhereItIs_WhenAnEpisodeIsWatched()
    {
        LongSeason(120, "e73", watched: 72);
        var page = await _fixture.LoadPageAsync(SeriesId);
        page.Activate();
        page.ShowPreviousRangeCommand.Execute(null);
        var slides = page.Slides;
        List<NotifyCollectionChangedAction> changes = [];
        slides.CollectionChanged += (_, e) => changes.Add(e.Action);
        int moves = 0;
        page.Repositioned += (_, _) => moves++;
        _fixture.Get(SeasonItemEpisodesPath("season-1"), Ok(Long(120, watched: 30)));

        _fixture.Stops.Track(Task.CompletedTask);
        _fixture.Clock.Advance(ItemDetailViewModel.RefreshDelay);
        await page.Main.Refreshing;
        await page.Season!.Refreshing;

        Assert.Same(slides, page.Slides);
        Assert.Equal(20, changes.Count);
        Assert.All(changes, action => Assert.Equal(NotifyCollectionChangedAction.Replace, action));
        Assert.Equal((0, 0), (page.Range, moves));
    }

    [Fact]
    public async Task TheRow_GoesBackToTheCurrentEpisode_OnlyWhenThatOneMoved()
    {
        LongSeason(20, "e8");
        var page = await _fixture.LoadPageAsync(SeriesId);
        page.Activate();
        int moves = 0;
        page.Repositioned += (_, _) => moves++;
        List<int> counts = [];
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ItemPageViewModel.SlideCount))
            {
                counts.Add(page.SlideCount);
            }
        };

        // A new episode at the season's end.
        await ReadAgainAsync(Long(21));
        Assert.Equal((21, 0), (page.Slides.Count, moves));

        // The first one is gone: every card moved one place.
        await ReadAgainAsync(Long(21).Replace(Long(1)["{ \"items\": [".Length..^"] }".Length] + ", ", "", StringComparison.Ordinal));
        Assert.Equal((20, 1), (page.Slides.Count, moves));
        Assert.Equal([21, 20], counts);

        async Task ReadAgainAsync(string episodes)
        {
            _fixture.Get(SeasonItemEpisodesPath("season-1"), Ok(episodes));
            _fixture.Stops.Track(Task.CompletedTask);
            _fixture.Clock.Advance(ItemDetailViewModel.RefreshDelay);
            await page.Main.Refreshing;
            await page.Season!.Refreshing;
            await page.Season.Placing;
        }
    }

    [Fact]
    public async Task ThePicker_ListsTheRanges_AndFindsEpisodes()
    {
        LongSeason(120, "e73", watched: 72);
        LongSeasonsEpisode(12);
        LongSeasonsEpisode(120);
        var page = await _fixture.LoadPageAsync(SeriesId);

        var picker = page.CreatePicker();

        Assert.Equal(["1–50", "51–100", "101–120"], picker.Ranges.Select(r => r.Label));
        Assert.Equal([true, false, false], picker.Ranges.Select(r => r.IsWatched));
        Assert.Equal([false, true, false], picker.Ranges.Select(r => r.IsSelected));
        Assert.Equal(("Next up S01E73", "Latest episode S01E120"), (picker.NextUpText, picker.LatestText));

        picker.Query = "part 1";
        // 1, 10–19 and 100–120.
        Assert.Equal(20, picker.Matches.Count);
        Assert.True(picker.HasMore);
        picker.LoadMoreCommand.Execute(null);
        Assert.Equal(32, picker.Matches.Count);
        Assert.False(picker.HasMore);

        picker.Query = "nothing like it";
        Assert.True(picker.FindsNothing);

        picker.Query = "12";
        Assert.Equal("e12", picker.First?.Id);
        picker.Open(picker.First!);
        await page.Choosing;
        Assert.Equal(("e12", 0), (page.Hero.ContentId, page.Range));

        picker.OpenLatest();
        await page.Choosing;
        Assert.Equal(("e120", 2), (page.Hero.ContentId, page.Range));
    }

    [Fact]
    public async Task ThePickersNextUp_ShowsTheEpisodeItNames()
    {
        LongSeason(120, "e73", watched: 72);
        LongSeasonsEpisode(12);
        LongSeasonsEpisode(73);
        var page = await _fixture.LoadPageAsync(SeriesId);
        var picker = page.CreatePicker();

        // Under the series it only comes into view.
        Assert.False(picker.NextUpOpensEpisode);
        page.ShowRange(0);
        picker.ShowNextUp();
        Assert.Equal((1, false), (page.Range, page.ShowsEpisode));

        picker.Query = "12";
        picker.Open(picker.First!);
        await page.Choosing;
        picker = page.CreatePicker();
        // Another episode is next by the time it is picked.
        _fixture.Get(ItemPath(SeriesId), Ok(Series.Replace(EpisodeId, "e74", StringComparison.Ordinal)
            .Replace("\"play_season_number\": 3", "\"play_season_number\": 1", StringComparison.Ordinal)));
        page.Activate();
        _fixture.Stops.Track(Task.CompletedTask);
        _fixture.Clock.Advance(ItemDetailViewModel.RefreshDelay);
        await page.Main.Refreshing;
        Assert.Equal("S01E74", page.TargetCode);

        Assert.True(picker.NextUpOpensEpisode);
        Assert.Equal("Next up S01E73", picker.NextUpText);
        picker.ShowNextUp();
        await page.Choosing;
        Assert.Equal("e73", page.Hero.ContentId);
    }

    [Fact]
    public async Task ARefreshOlderThanTheSeasonsDetails_IsReadAgain()
    {
        _fixture.Series().Season();
        var page = await _fixture.LoadPageAsync(SeriesId);
        page.Activate();
        var season = page.Season!;
        var (held, list) = ItemDetailFixture.Held();
        _fixture.Get(SeasonItemEpisodesPath(Season3Id), held, Ok(SeasonEpisodes));
        _fixture.Stops.Track(Task.CompletedTask);
        _fixture.Clock.Advance(ItemDetailViewModel.RefreshDelay);
        var refresh = season.Refreshing;
        Assert.False(refresh.IsCompleted);

        // The panel reads the season's details while the refresh waits: the season is watched by then.
        _fixture.Get(ItemPath(Season3Id), Ok(Season.Replace("\"played\": false, \"watched_count\": 0, \"unplayed_count\": 8",
            "\"played\": true, \"watched_count\": 8, \"unplayed_count\": 0", StringComparison.Ordinal)));
        page.ToggleSeasonPanelCommand.Execute(null);
        await (season.ReadSeasonDetailsCommand.ExecutionTask ?? Task.CompletedTask);
        Assert.True(season.IsWatched);
        list.SetResult(await Ok(SeasonEpisodes)());
        await refresh;
        await season.Refreshing;

        Assert.True(season.IsWatched);
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, ItemPath(Season3Id)).Count());
    }

    [Fact]
    public async Task TheSeasonsPanel_ReadsItsDetailsAsItOpens_AndClosesWithTheSeason()
    {
        _fixture.Series().Season();
        var page = await _fixture.LoadPageAsync(SeriesId);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, ItemPath(Season3Id)));

        page.ToggleSeasonPanelCommand.Execute(null);
        await (page.Season!.ReadSeasonDetailsCommand.ExecutionTask ?? Task.CompletedTask);

        Assert.True(page.IsSeasonPanelOpen);
        Assert.True(page.Season.ShowsSeasonDetails);
        Assert.Equal("Season 3", page.Season.SeasonLabel);
        Assert.Equal("Assane faces his most personal heist yet.", page.Season.Overview);
        Assert.Equal(("Play First Episode", EpisodeId), (page.Season.PlayLabel, page.Season.PlayTargetId));
        // Its poster with the count of what is left, as on a season's card in Silo's web.
        var poster = Assert.IsType<MediaCard>(page.Season.SeasonPoster);
        Assert.Equal((Season3Id, "Season 3", Art("/api/v2/artwork/seasons/3/w342.webp?exp=1&sig=s3")), (poster.Id, poster.Title, poster.ImageUrl));
        Assert.True(poster.ShowsWatchedMark);
        Assert.Null(page.Main.SeasonPoster);

        page.SelectSeasonCommand.Execute(page.SeasonPills[2]);
        Assert.False(page.IsSeasonPanelOpen);
    }

    [Fact]
    public async Task TheSeasonsPanel_OpenedBeforeItsSeasonIsShown_ReadsItsDetailsOnceItIs()
    {
        var (held, sizes) = ItemDetailFixture.Held();
        _fixture.Series().Season().Get("api/v2/images/capabilities", Ok(CatalogPayloads.ImageCapabilities), held);
        var page = _fixture.CreatePage();
        var loading = page.LoadCommand.ExecuteAsync(SeriesId);
        Assert.NotNull(page.Season);

        page.ToggleSeasonPanelCommand.Execute(null);
        Assert.True(page.IsSeasonPanelOpen);
        Assert.False(page.Season.ShowsSeasonDetails);
        Assert.True(page.Season.IsLoadingSeasonDetails);
        sizes.SetResult(await Ok(CatalogPayloads.ImageCapabilities)());
        await loading;
        await (page.Season.ReadSeasonDetailsCommand.ExecutionTask ?? Task.CompletedTask);

        Assert.True(page.Season.ShowsSeasonDetails);
        Assert.False(page.Season.IsLoadingSeasonDetails);
        Assert.Equal("Assane faces his most personal heist yet.", page.Season.Overview);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, ItemPath(Season3Id)));
    }

    [Fact]
    public async Task TheSeasonsPanel_CountsWhatIsLeft_AfterAnEpisodeWasWatchedElsewhere()
    {
        static string Watched(int count) => Season.Replace("\"watched_count\": 0, \"unplayed_count\": 8", $"\"watched_count\": {count}, \"unplayed_count\": {8 - count}",
            StringComparison.Ordinal);
        _fixture.Series().Season().Get(ItemPath(Season3Id), Ok(Watched(2)), Ok(Watched(3)));
        var page = await _fixture.LoadPageAsync(SeriesId);
        page.Activate();
        page.ToggleSeasonPanelCommand.Execute(null);
        await (page.Season!.ReadSeasonDetailsCommand.ExecutionTask ?? Task.CompletedTask);
        Assert.Equal(6, page.Season.SeasonPoster?.EpisodesLeft);
        var changed = new List<string?>();
        page.Season.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _fixture.Stops.Track(Task.CompletedTask);
        _fixture.Clock.Advance(ItemDetailViewModel.RefreshDelay);
        await page.Season.Refreshing;

        Assert.Equal(5, page.Season.SeasonPoster?.EpisodesLeft);
        Assert.Contains(nameof(ItemDetailViewModel.SeasonPoster), changed);
    }

    [Fact]
    public async Task AWatchedSeason_ShowsInItsRow_AndOnTheSeries()
    {
        _fixture.Series().Season().Silo.On(HttpMethod.Post, "api/v2/watched/" + Season3Id, Profiles.ScriptedSilo.NoContent());
        var page = await _fixture.LoadPageAsync(SeriesId);
        page.ToggleSeasonPanelCommand.Execute(null);
        await (page.Season!.ReadSeasonDetailsCommand.ExecutionTask ?? Task.CompletedTask);

        await page.Season.ToggleWatchedCommand.ExecuteAsync(null);

        Assert.All(page.Slides.Cast<DetailEpisode>(), e => Assert.True(e.Card.IsWatched));
        Assert.True(page.Season.SeasonPoster?.IsWatched);
    }

    [Fact]
    public async Task LeavingThePage_StopsEveryItemsReads()
    {
        var page = await _fixture.Series().Episode().LoadPageAsync(EpisodeId);
        page.Activate();
        page.Deactivate();
        int sent = _fixture.Silo.Sent.Count;

        _fixture.Stops.Track(Task.CompletedTask);
        _fixture.Clock.Advance(ItemDetailViewModel.RefreshDelay);

        Assert.Equal(sent, _fixture.Silo.Sent.Count);
    }

    [Fact]
    public async Task GoBack_LeavesTheSeries_WhateverWasChosenInIt()
    {
        _fixture.Navigation.NavigateTo(AppRoute.Home);
        _fixture.Navigation.NavigateTo(AppRoute.Item, SeriesId);
        var page = await _fixture.Series().Episode().LoadPageAsync(SeriesId);
        page.SelectEpisodeCommand.Execute(page.Slides[0]);
        await page.Choosing;

        page.GoBackCommand.Execute(null);

        Assert.Equal(AppRoute.Home, _fixture.Navigation.Current);
    }

    private static Uri Art(string path) => new(Profiles.ScriptedSilo.Base.AbsoluteUri.TrimEnd('/') + path);
}
