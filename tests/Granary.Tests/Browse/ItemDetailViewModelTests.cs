using Granary.Core;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Downloads;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Detail;
using Granary.Tests.Auth;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using Microsoft.Extensions.DependencyInjection;
using static Granary.Tests.Browse.ItemDetailFixture;
using static Granary.Tests.Browse.ItemDetailPayloads;

namespace Granary.Tests.Browse;

public sealed class ItemDetailViewModelTests
{
    private readonly ItemDetailFixture _fixture = new();

    private static Uri Art(string path) => new(ScriptedSilo.Base.AbsoluteUri.TrimEnd('/') + path);

    [Fact]
    public async Task Movie_ShowsTheHeroLikeTheWeb()
    {
        var detail = await _fixture.Movie().LoadAsync(MovieId);

        Assert.Equal(ItemDetailState.Ready, detail.State);
        Assert.True(detail.IsReady);
        Assert.Equal("Masterplan", detail.DisplayTitle);
        Assert.Equal("One plan. No second chances.", detail.Tagline);
        Assert.Equal("2026 · 1h 49m · R · Action, Thriller", detail.MetaLine);
        Assert.Equal("A former soldier takes one last job.", detail.Overview);
        Assert.Empty(detail.Breadcrumbs);
        // What the hero leaves out is in the Info dialog: the ratings, the crew by job, the played file's audio badge.
        var info = detail.InfoSections.ToDictionary(s => s.Title, s => s.Rows.ToDictionary(r => r.Label, r => r.Value));
        Assert.Equal("IMDb 5.4 · TMDB 7.1", info["Details"]["Ratings"]);
        Assert.Equal("David Ayer", info["Crew"]["Director"]);
        Assert.Equal("Sylvester Stallone", info["Crew"]["Screenplay"]);
        Assert.Equal("EAC3", info["File"]["Audio"]);
        Assert.Equal(Art("/api/v2/artwork/movies/1001/backdrop/w1280.cd34.webp?exp=1767225600&sig=backdrop-sig"), detail.BackdropUrl);
        Assert.Equal(Art("/api/v2/artwork/movies/1001/logo/w500.ef56.webp?exp=1767225600&sig=logo-sig"), detail.LogoUrl);
        Assert.True(detail.ShowsLogo);
        Assert.False(detail.ShowsTitleText);
    }

    [Fact]
    public async Task Movie_InProgress_OffersResumeAndStartOver()
    {
        var detail = await _fixture.Movie().LoadAsync(MovieId);

        Assert.Equal("Resume", detail.PlayLabel);
        Assert.Equal(MovieId, detail.PlayTargetId);
        Assert.True(detail.PlayCommand.CanExecute(null));
        Assert.True(detail.CanStartOver);
        Assert.Equal("Mark Watched", detail.WatchedLabel);
        Assert.True(detail.ShowsWatchedAction);
        Assert.True(detail.CanFavorite);
        Assert.Equal("Add to favorites", detail.FavoriteLabel);
        Assert.Equal("Add to Watchlist", detail.WatchlistLabel);
    }

    [Fact]
    public async Task ACastOrCrewCard_OpensThePersonsPage()
    {
        var detail = await _fixture.Movie().LoadAsync(MovieId);
        var rivas = detail.People.Single(p => p.Name == "Arianna Rivas");

        detail.OpenPersonCommand.Execute(detail.People.Single(p => p.Name == "Jason Statham"));
        detail.OpenPersonCommand.Execute(rivas);

        Assert.Equal((AppRoute.Person, (object?)"976"), Assert.Single(_fixture.Navigation.Navigations));
        Assert.False(rivas.CanOpen);
    }

    [Fact]
    public async Task Movie_ShowsCrewThenCastTrailersAndSimilarTitles()
    {
        var detail = await _fixture.Movie().LoadAsync(MovieId);

        Assert.Equal("Cast & Crew", detail.PeopleTitle);
        Assert.Equal(
            [("David Ayer", "Director"), ("Sylvester Stallone", "Writer"), ("Chuck Dixon", "Writer"),
             ("Jason Statham", "Levon Cade"), ("Arianna Rivas", "Jenny"), ("Jason Flemyng", "Gareth")],
            detail.People.Select(p => (p.Name, p.Role ?? "")));
        // The row lays them out with a separator before the writers and the cast; the director leads without one.
        Assert.Equal(["WRITERS", "CAST"], detail.Credits.OfType<DetailCreditSeparator>().Select(s => s.Text));
        Assert.IsType<DetailCreditSeparator>(detail.Credits[1]);
        var statham = detail.People.Single(p => p.Name == "Jason Statham");
        Assert.Equal(Art("/api/v2/artwork/people/976/w185.webp?exp=1&sig=c"), statham.PhotoUrl);
        Assert.Equal("JS", statham.Initials);
        Assert.Null(detail.People.Single(p => p.Name == "Arianna Rivas").PhotoUrl);

        var trailer = Assert.Single(detail.Trailers);
        Assert.Equal("Official Trailer", trailer.Title);
        Assert.Equal("Trailer · Official", trailer.Caption);
        Assert.Equal(new Uri("https://www.youtube.com/watch?v=dQw4w9WgXcQ"), trailer.WatchUrl);

        // The title itself is not "like itself".
        Assert.Equal(["Beekeeper", "Reacher"], detail.Similar.Select(c => c.Title));
        var similar = Assert.Single(_fixture.Silo.Sent, r => r.Uri.AbsolutePath.EndsWith("/recommendations/similar/" + MovieId, StringComparison.Ordinal));
        Assert.Contains("limit=12", similar.Uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Artwork_IsRequestedForTheDisplayScale()
    {
        _fixture.Movie();
        var detail = _fixture.Create();
        detail.DisplayScale = 1.5;

        await detail.LoadCommand.ExecuteAsync(MovieId);

        string query = _fixture.Silo.Sent.Single(r => r.Uri.AbsolutePath.EndsWith("/catalog/items/" + MovieId, StringComparison.Ordinal)).Uri.Query;
        Assert.Contains("backdrop_width=1920", query, StringComparison.Ordinal);
        Assert.Contains("logo_width=750", query, StringComparison.Ordinal);
        Assert.Contains("poster_width=513", query, StringComparison.Ordinal);
        Assert.Contains("photo_width=278", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Play_OpensThePlayerAtTheResumePoint()
    {
        var detail = await _fixture.Movie().LoadAsync(MovieId);

        detail.PlayCommand.Execute(null);

        Assert.Equal((AppRoute.Player, (object?)PlayRequest.Resume(MovieId)), _fixture.Navigation.Navigations[^1]);
    }

    [Fact]
    public async Task TheResumeLabel_NamesTheSavedPoint_NotARewoundOne()
    {
        // Left at 1312.5 s. As the web's "Resume at", the label names that point; Rewind on resume moves only where the
        // player starts (to 21:45 with 7 s), which the page leaves to the player.
        var detail = await _fixture.Movie().LoadAsync(MovieId);

        Assert.Equal("Resume at 21:52", detail.PlayButtonText);
        detail.PlayCommand.Execute(null);
        Assert.Equal((AppRoute.Player, (object?)PlayRequest.Resume(MovieId)), _fixture.Navigation.Navigations[^1]);
    }

    [Fact]
    public async Task StartOver_OpensThePlayerAtTheBeginning()
    {
        var detail = await _fixture.Movie().LoadAsync(MovieId);

        detail.StartOverCommand.Execute(null);

        Assert.Equal((AppRoute.Player, (object?)PlayRequest.FromStart(MovieId)), _fixture.Navigation.Navigations[^1]);
        // Starting over changes nothing here until the player saves a new position.
        Assert.Equal("Resume at 21:52", detail.PlayButtonText);
    }

    [Fact]
    public async Task Series_Play_PlaysTheEpisodeToResume()
    {
        var detail = await _fixture.Series().LoadAsync(SeriesId);

        detail.PlayCommand.Execute(null);

        Assert.Equal((AppRoute.Player, (object?)PlayRequest.Resume(EpisodeId)), _fixture.Navigation.Navigations[^1]);
    }

    [Fact]
    public async Task AWatchedMovie_PlaysFromTheStart_WithoutAStartOverChoice()
    {
        _fixture.Movie().Silo.On(HttpMethod.Post, "api/v2/watched/" + MovieId, ScriptedSilo.NoContent());
        var detail = await _fixture.LoadAsync(MovieId);

        await detail.ToggleWatchedCommand.ExecuteAsync(null);

        Assert.Equal("Play", detail.PlayLabel);
        Assert.False(detail.CanStartOver);
        Assert.False(detail.StartOverCommand.CanExecute(null));
    }

    [Fact]
    public async Task Series_ShowsAirYearsCountsAndCreators()
    {
        var detail = await _fixture.Series().LoadAsync(SeriesId);

        Assert.Equal("Every story has its gentleman thief.", detail.Tagline);
        Assert.Equal("2021–2026 · TV-MA · 3 Seasons · Crime, Drama, Mystery", detail.MetaLine);
        // Specials do not count as a season; the regular seasons hold 10 + 7 + 8 episodes.
        var details = detail.InfoSections[0].Rows.ToDictionary(r => r.Label, r => r.Value);
        Assert.Equal(("3 Seasons", "25 Episodes"), (details["Seasons"], details["Episodes"]));
        Assert.Equal("IMDb 7.5 · TMDB 7.7 · Rotten Tomatoes 98% · Metacritic 75", details["Ratings"]);
        Assert.Equal("George Kay, François Uzan", detail.InfoSections.Single(s => s.Title == "Crew").Rows.Single(r => r.Label == "Creator").Value);
        Assert.Equal([("George Kay", "Creator"), ("François Uzan", "Creator"), ("Omar Sy", "Assane Diop")], detail.People.Select(p => (p.Name, p.Role ?? "")));
        Assert.Equal(new Uri("https://cdn.example/lupin-logo.png"), detail.LogoUrl);
        Assert.Equal(["Money Heist"], detail.Similar.Select(c => c.Title));
    }

    [Fact]
    public async Task Movie_HasOneMetaLine_TheResumePoint_AndItsFile()
    {
        var detail = await _fixture.Movie().LoadAsync(MovieId);

        Assert.Equal("2026 · 1h 49m · R · Action, Thriller", detail.MetaLine);
        Assert.Equal("Resume at 21:52", detail.PlayButtonText);
        Assert.Equal("Available version: 1080P · H264 · EAC3 · 3.8 GB", detail.AvailableVersionLine);
        Assert.Equal(["Details", "Cast", "Crew", "File"], detail.InfoSections.Select(s => s.Title));
    }

    [Fact]
    public async Task TheBackdropsPlaceholder_ShowsWithItsTitle_AndIsLeftBehindWithIt()
    {
        const string Hash = "1QcSHQRnh493V4dIh4eXh1h4kJUI";
        _fixture.Movie().Get(ItemPath(MovieId), Ok(Movie.Replace("\"backdrop_url\":", $"\"backdrop_thumbhash\": \"{Hash}\", \"backdrop_url\":", StringComparison.Ordinal)))
            .Episode();
        var detail = await _fixture.LoadAsync(MovieId);
        Assert.Equal(Hash, detail.BackdropThumbhash);

        await detail.LoadCommand.ExecuteAsync(EpisodeId);

        Assert.Equal("", detail.BackdropThumbhash);
    }

    [Fact]
    public async Task ASeasonsMetaLine_CountsItsListedEpisodes_WhenItSaysNoNumber()
    {
        _fixture.Season().Get(ItemPath(Season3Id), Ok(Season.Replace("\"episode_count\": 8,", "", StringComparison.Ordinal)));

        var detail = await _fixture.LoadAsync(Season3Id);

        Assert.Equal("2026 · 2 Episodes", detail.MetaLine);
        Assert.Equal("2 Episodes", detail.InfoSections[0].Rows.Single(r => r.Label == "Episodes").Value);
    }

    [Fact]
    public async Task Series_MetaLine_CountsItsRegularSeasonsOnceTheyAreRead()
    {
        var detail = await _fixture.Series().LoadAsync(SeriesId);

        Assert.Equal("2021–2026 · TV-MA · 3 Seasons · Crime, Drama, Mystery", detail.MetaLine);
        Assert.False(detail.HasAvailableVersionLine);
    }

    [Fact]
    public async Task Series_ListsSeasonsWithTheSpecialsLast()
    {
        var detail = await _fixture.Series().LoadAsync(SeriesId);

        Assert.True(detail.HasSeasons);
        Assert.False(detail.ShowsEpisodesSection);
        Assert.Equal(["Staffel 1", "Staffel 2", "Staffel 3", "Specials"], detail.Seasons.Select(s => s.Title));
        Assert.Equal("4 total", detail.SeasonsTotalText);
        var third = detail.Seasons[2];
        Assert.Equal("4 of 8 episodes", third.Caption);
        Assert.Equal(0.5, third.Progress);
        Assert.False(third.IsWatched);
        Assert.True(detail.Seasons[0].IsWatched);
        Assert.Equal("10 episodes", detail.Seasons[0].Caption);
        // The corner of a started season counts what is left; a watched one has the check, one not begun nothing.
        Assert.Equal([null, null, 4, null], detail.Seasons.Select(s => s.EpisodesLeft));
        // Unless the profile asks for the episodes of a season not begun.
        Assert.Equal([null, null, null, 2], detail.Seasons.Select(s => s.UnstartedEpisodes));
    }

    [Fact]
    public async Task Series_InProgress_ResumesTheNextEpisode()
    {
        var detail = await _fixture.Series().LoadAsync(SeriesId);

        Assert.Equal("Resume", detail.PlayLabel);
        Assert.Equal(EpisodeId, detail.PlayTargetId);
        Assert.Equal("Mark Series Watched", detail.WatchedLabel);
        Assert.True(detail.IsFavorite);
        Assert.Equal("Remove from favorites", detail.FavoriteLabel);
        Assert.Equal("Remove from Watchlist", detail.WatchlistLabel);
    }

    [Fact]
    public async Task Series_LoadsSeasonsAndSimilarTitlesInParallel()
    {
        var similarAsked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Get(ItemPath(SeriesId), Ok(Series))
            .Get(SeasonsPath(SeriesId), async () =>
            {
                // Answered only once "More like this" has been asked as well.
                await similarAsked.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                return await Ok(SeriesSeasons)();
            })
            .Get(SimilarPath(SeriesId), () =>
            {
                similarAsked.TrySetResult();
                return Ok(SeriesSimilar)();
            })
            .EpisodeLists();

        var detail = await _fixture.LoadAsync(SeriesId);

        Assert.Equal(4, detail.Seasons.Count);
        Assert.Single(detail.Similar);
    }

    [Fact]
    public async Task Series_FailedSeasons_HideOnlyTheSeasonRow()
    {
        _fixture.Series().Get(SeasonsPath(SeriesId), Busy());

        var detail = await _fixture.LoadAsync(SeriesId);

        Assert.True(detail.IsReady);
        Assert.False(detail.HasSeasons);
        Assert.True(detail.HasSimilar);
        Assert.True(detail.HasPeople);
        // The counts fall back to the detail's own.
        Assert.Equal("2021–2026 · TV-MA · 3 Seasons · Crime, Drama, Mystery", detail.MetaLine);
        var details = detail.InfoSections[0].Rows.ToDictionary(r => r.Label, r => r.Value);
        Assert.Equal(("3 Seasons", "25 Episodes"), (details["Seasons"], details["Episodes"]));
        Assert.Contains(_fixture.Logs.Lines, l => l.StartsWith("Warning", StringComparison.Ordinal) && l.Contains("seasons", StringComparison.Ordinal));
        Assert.DoesNotContain("sig=", _fixture.Logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Series_FailedSimilarTitles_HideOnlyMoreLikeThis()
    {
        _fixture.Series().Get(SimilarPath(SeriesId), ScriptedSilo.NetworkError());

        var detail = await _fixture.LoadAsync(SeriesId);

        Assert.True(detail.IsReady);
        Assert.False(detail.HasSimilar);
        Assert.Equal(4, detail.Seasons.Count);
    }

    [Fact]
    public async Task Series_PrefetchesTheStillsOfEverySeason_TheSeasonToPlayFirst()
    {
        await _fixture.Series().LoadAsync(SeriesId);

        // Season 3 holds the episode to resume; seasons 1, 2 and the specials follow.
        Assert.Equal(
            [Art("/api/v2/artwork/episodes/1/w400.webp?exp=1&sig=e1"), Art("/api/v2/artwork/episodes/11/w400.webp?exp=1&sig=s11")],
            _fixture.Artwork.Urls);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-0")));
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-2")));
    }

    [Fact]
    public async Task Series_AFailedEpisodeList_SkipsOnlyThatSeasonsStills()
    {
        var detail = await _fixture.Series().Get(SeasonItemEpisodesPath(Season3Id), Busy()).LoadAsync(SeriesId);

        Assert.Equal([Art("/api/v2/artwork/episodes/11/w400.webp?exp=1&sig=s11")], _fixture.Artwork.Urls);
        Assert.Equal(ItemDetailState.Ready, detail.State);
        Assert.Equal(4, detail.Seasons.Count);
    }

    [Fact]
    public async Task Series_LeavingThePage_LetsThePrefetchFinish()
    {
        // Opening a season leaves the series page; the stills of the other seasons should keep coming.
        var (held, gate) = Held();
        _fixture.Series().Get(SeasonItemEpisodesPath("season-96677-1"), held);
        var detail = _fixture.Create();

        var load = detail.LoadCommand.ExecuteAsync(SeriesId);
        await AuthPipeline.Eventually(() => _fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-1")).Count == 1);
        detail.LoadCommand.Cancel();
        gate.SetResult(await Ok(SeasonOneEpisodes)());
        await load;

        Assert.Contains(Art("/api/v2/artwork/episodes/11/w400.webp?exp=1&sig=s11"), _fixture.Artwork.Urls);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-0")));
    }

    [Fact]
    public async Task SingleSeasonSeries_PrefetchesNothing_ItsEpisodesAreOnThePage()
    {
        _fixture.Series(SingleSeason).Get(SeasonItemEpisodesPath("season-96677-1"), Ok(SeasonEpisodes));

        await _fixture.LoadAsync(SeriesId);

        Assert.Empty(_fixture.Artwork.Urls);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, SeasonItemEpisodesPath("season-96677-1")));
    }

    [Fact]
    public async Task SingleSeasonSeries_ListsItsEpisodesInsteadOfOneSeasonCard()
    {
        _fixture.Series(SingleSeason).Get(SeasonItemEpisodesPath("season-96677-1"), Ok(SeasonEpisodes));

        var detail = await _fixture.LoadAsync(SeriesId);

        Assert.False(detail.HasSeasons);
        Assert.True(detail.ShowsEpisodesSection);
        Assert.Equal(["S03E01 · Chapter 1", "S03E02 · Chapter 2"], detail.Episodes.Select(e => e.Card.Title));
        Assert.Equal("2 total", detail.EpisodesTotalText);
        Assert.Equal("2021–2026 · TV-MA · 1 Season · Crime, Drama, Mystery", detail.MetaLine);
        var details = detail.InfoSections[0].Rows.ToDictionary(r => r.Label, r => r.Value);
        Assert.Equal(("1 Season", "2 Episodes"), (details["Seasons"], details["Episodes"]));
    }

    [Fact]
    public async Task SingleSeasonSeries_FailedEpisodes_FallBackToTheSeasonCard()
    {
        _fixture.Series(SingleSeason).Get(SeasonItemEpisodesPath("season-96677-1"), Busy());

        var detail = await _fixture.LoadAsync(SeriesId);

        Assert.Equal(["Season 1"], detail.Seasons.Select(s => s.Title));
        Assert.False(detail.ShowsEpisodesSection);
    }

    [Fact]
    public async Task Season_ShowsTheSeriesTitleBreadcrumbAndEpisodeGrid()
    {
        var detail = await _fixture.Season().LoadAsync(Season3Id);

        Assert.Equal("Lupin", detail.DisplayTitle);
        Assert.Equal("Staffel 3", detail.Subtitle);
        Assert.True(detail.ShowsTitleText);
        Assert.Equal([new DetailCrumb("Lupin", SeriesId, true), new DetailCrumb("Season 3", null, false)], detail.Breadcrumbs);
        Assert.Equal("2026 · 8 Episodes", detail.MetaLine);
        var details = detail.InfoSections[0].Rows.ToDictionary(r => r.Label, r => r.Value);
        Assert.Equal(("Season 3", "8 Episodes"), (details["Season"], details["Episodes"]));
        Assert.Equal("Assane faces his most personal heist yet.", detail.Overview);
        Assert.Equal("Mark Season Watched", detail.WatchedLabel);
        Assert.False(detail.CanFavorite);
        Assert.Equal("Cast", detail.PeopleTitle);
        Assert.Equal(["Omar Sy"], detail.People.Select(p => p.Name));
        Assert.DoesNotContain(detail.Credits, c => c is DetailCreditSeparator);

        Assert.Equal("8 total", detail.EpisodesTotalText);
        var first = detail.Episodes[0];
        Assert.Equal("S03E01 · Chapter 1", first.Card.Title);
        Assert.Equal("Oct 23, 2026 · 52m", first.Card.Subtitle);
        Assert.Null(first.Card.Caption);
        Assert.Equal("Assane returns to Paris.", first.Overview);
        Assert.True(first.Card.IsWatched);
        Assert.Equal("S03E01 · Chapter 1, Oct 23, 2026 · 52m, Watched", first.AccessibleName);
        Assert.Equal(0.5, detail.Episodes[1].Card.Progress);
        Assert.Null(detail.Episodes[1].Overview);
        Assert.DoesNotContain(_fixture.Silo.Sent, r => r.Uri.AbsolutePath.Contains("/recommendations/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Season_Unstarted_PlaysTheFirstEpisode()
    {
        var detail = await _fixture.Season().LoadAsync(Season3Id);

        Assert.Equal("Play First Episode", detail.PlayLabel);
        Assert.Equal(EpisodeId, detail.PlayTargetId);
    }

    [Fact]
    public async Task Season_FailedEpisodes_HideOnlyTheGrid()
    {
        _fixture.Season().Get(SeasonItemEpisodesPath(Season3Id), Busy());

        var detail = await _fixture.LoadAsync(Season3Id);

        Assert.True(detail.IsReady);
        Assert.False(detail.ShowsEpisodesSection);
        Assert.Equal("2026 · 8 Episodes", detail.MetaLine);
        Assert.Equal(EpisodeId, detail.PlayTargetId);
    }

    [Fact]
    public async Task Season_WithoutEpisodes_SaysSo()
    {
        _fixture.Season().Get(SeasonItemEpisodesPath(Season3Id), Ok("""{ "items": [] }"""));

        var detail = await _fixture.LoadAsync(Season3Id);

        Assert.True(detail.ShowsNoEpisodes);
        Assert.True(detail.ShowsEpisodesSection);
        Assert.False(detail.HasEpisodes);
    }

    [Fact]
    public async Task Episode_ShowsItsStillCodeDateAndRuntime()
    {
        var detail = await _fixture.Episode().LoadAsync(EpisodeId);

        Assert.Equal("S03E01 · Chapter 1", detail.DisplayTitle);
        Assert.Equal("Chapter 1", detail.Title);
        // The series' logo would hide which episode this is.
        Assert.Null(detail.LogoUrl);
        Assert.True(detail.ShowsTitleText);
        Assert.Equal(Art("/api/v2/artwork/episodes/1/still/w1280.webp?exp=1&sig=still"), detail.BackdropUrl);
        Assert.Equal("S3 E1 · 52m · Oct 23, 2026", detail.MetaLine);
        Assert.Equal("", detail.AvailableVersionLine);
        Assert.Equal("2160p · HEVC · HDR · TrueHD", detail.Pickers.VersionSummary);
        Assert.Equal(["Details", "Cast", "Crew", "Version 1", "Version 2"], detail.InfoSections.Select(s => s.Title));
        var second = detail.InfoSections[4].Rows.ToDictionary(r => r.Label, r => r.Value);
        Assert.Equal(("Director's Cut", "1080P", "H264", "EAC3"), (second["Edition"], second["Resolution"], second["Video"], second["Audio"]));
        Assert.Equal(["Ludovic Bernard", "George Kay", "Omar Sy", "Guest Star"], detail.People.Select(p => p.Name));
        Assert.Equal("Play Episode", detail.PlayLabel);
        Assert.Equal(EpisodeId, detail.PlayTargetId);
        Assert.Equal("Mark Unwatched", detail.WatchedLabel);
        Assert.False(detail.CanFavorite);
    }

    [Fact]
    public async Task Episode_LinksItsSeasonAndListsTheWholeSeason()
    {
        var detail = await _fixture.Episode().LoadAsync(EpisodeId);

        Assert.Equal(
            [new DetailCrumb("Lupin", SeriesId, true), new DetailCrumb("Staffel 3", Season3Id, false), new DetailCrumb("Episode 1", null, false)],
            detail.Breadcrumbs);
        Assert.Equal(["S03E01 · Chapter 1", "S03E02 · Chapter 2"], detail.MoreEpisodes.Select(c => c.Title));
        Assert.True(detail.HasMoreEpisodes);
    }

    [Fact]
    public async Task EpisodePage_MoreEpisodes_KeepsTheSeasonsOrder_AndMarksOnlyThisEpisode()
    {
        _fixture.Episode().Get(SeriesEpisodesPath(SeriesId, 3), Ok(ThreeEpisodes));

        var detail = await _fixture.LoadAsync(EpisodeId);

        Assert.Equal(["S03E01 · Chapter 1", "S03E02 · Chapter 2", "S03E03 · Chapter 3"], detail.MoreEpisodes.Select(c => c.Title));
        Assert.Equal([true, false, false], detail.MoreEpisodes.Select(c => c.IsCurrent));
        Assert.Equal("S03E01 · Chapter 1, Now Viewing", detail.MoreEpisodes[0].AccessibleName);
        Assert.Equal("S03E02 · Chapter 2", detail.MoreEpisodes[1].AccessibleName);
    }

    [Fact]
    public async Task EpisodePage_SeasonOfOneEpisode_HidesMoreEpisodes()
    {
        _fixture.Episode().Get(SeriesEpisodesPath(SeriesId, 3), Ok(OnlyEpisode));

        var detail = await _fixture.LoadAsync(EpisodeId);

        Assert.False(detail.HasMoreEpisodes);
        Assert.Empty(detail.MoreEpisodes);
    }

    [Fact]
    public async Task SeriesSeasonAndMoviePages_MarkNoCard()
    {
        var series = await _fixture.Series().LoadAsync(SeriesId);
        var season = await _fixture.Season().LoadAsync(Season3Id);
        var movie = await _fixture.Movie().LoadAsync(MovieId);

        var cards = series.Seasons.Concat(series.Similar).Concat(season.Episodes.Select(e => e.Card)).Concat(movie.Similar).ToList();
        Assert.NotEmpty(series.Seasons);
        Assert.NotEmpty(season.Episodes);
        Assert.NotEmpty(movie.Similar);
        Assert.DoesNotContain(cards, card => card.IsCurrent);
        Assert.False(series.HasMoreEpisodes || season.HasMoreEpisodes || movie.HasMoreEpisodes);
    }

    [Fact]
    public async Task Episode_FailedSeasonList_KeepsAnUnlinkedSeasonCrumb()
    {
        _fixture.Episode().Get(SeasonsPath(SeriesId), Busy()).Get(SeriesEpisodesPath(SeriesId, 3), Busy());

        var detail = await _fixture.LoadAsync(EpisodeId);

        Assert.True(detail.IsReady);
        Assert.Equal(new DetailCrumb("Season 3", null, false), detail.Breadcrumbs[1]);
        Assert.False(detail.HasMoreEpisodes);
    }

    [Fact]
    public async Task UnreadableImageSizes_StillShowTheTitleAtDefaultSizes()
    {
        _fixture.Movie().Get("api/v2/images/capabilities", Ok("not json"));

        var detail = await _fixture.LoadAsync(MovieId);

        Assert.True(detail.IsReady);
        var item = _fixture.Silo.Sent.Single(r => r.Uri.AbsolutePath.EndsWith("/catalog/items/" + MovieId, StringComparison.Ordinal));
        Assert.Equal("", item.Uri.Query);
    }

    [Fact]
    public async Task NotFound_ShowsTheUnavailableState()
    {
        _fixture.Get(ItemPath("movie-gone"), ScriptedSilo.Problem(404, ProblemCodes.NotFound));

        var detail = await _fixture.LoadAsync("movie-gone");

        Assert.Equal(ItemDetailState.NotFound, detail.State);
        Assert.True(detail.IsNotFound);
        Assert.False(detail.HasLoadError);
        Assert.False(detail.IsReady);
    }

    [Fact]
    public async Task FailedLoad_OffersRetry()
    {
        _fixture.Movie().Get(ItemPath(MovieId), Busy(), Ok(Movie));
        var detail = await _fixture.LoadAsync(MovieId);

        Assert.True(detail.HasLoadError);
        Assert.Equal("The server is busy, try again.", detail.LoadErrorText);

        await detail.RetryCommand.ExecuteAsync(null);

        Assert.True(detail.IsReady);
        Assert.Equal("", detail.LoadErrorText);
        Assert.Equal("Masterplan", detail.DisplayTitle);
    }

    [Fact]
    public async Task UnreachableServer_SaysSo()
    {
        _fixture.Get(ItemPath(MovieId), ScriptedSilo.NetworkError());

        var detail = await _fixture.LoadAsync(MovieId);

        Assert.True(detail.HasLoadError);
        Assert.Equal("Can't reach the server. Check your connection and try again.", detail.LoadErrorText);
    }

    [Fact]
    public async Task NoActiveServer_FailsWithoutAsking()
    {
        _fixture.Session.ActiveServer = null;

        var detail = await _fixture.LoadAsync(MovieId);

        Assert.True(detail.HasLoadError);
        Assert.Empty(_fixture.Silo.Sent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("..")]
    public async Task NoUsableId_IsNotFound(string? id)
    {
        var detail = await _fixture.LoadAsync(id!);

        Assert.True(detail.IsNotFound);
        Assert.Empty(_fixture.Silo.Sent);
    }

    [Fact]
    public async Task SeasonCard_OpensTheSeason()
    {
        var detail = await _fixture.Series().LoadAsync(SeriesId);

        detail.OpenCardCommand.Execute(detail.Seasons[2]);

        Assert.Equal((AppRoute.Item, (object?)Season3Id), _fixture.Navigation.Navigations[^1]);
    }

    [Fact]
    public async Task EpisodeCard_AndSeriesCrumb_OpenTheirItems()
    {
        var detail = await _fixture.Season().LoadAsync(Season3Id);

        detail.OpenEpisodeCommand.Execute(detail.Episodes[1]);
        detail.OpenCrumbCommand.Execute(detail.Breadcrumbs[0]);
        detail.OpenCrumbCommand.Execute(detail.Breadcrumbs[1]);

        Assert.Equal(new (AppRoute, object?)[] { (AppRoute.Item, Episode2Id), (AppRoute.Item, SeriesId) }, _fixture.Navigation.Navigations);
    }

    [Fact]
    public async Task SimilarCard_OpensThatTitle()
    {
        var detail = await _fixture.Movie().LoadAsync(MovieId);

        detail.OpenCardCommand.Execute(detail.Similar[0]);

        Assert.Equal((AppRoute.Item, (object?)"movie-tmdb-1002"), Assert.Single(_fixture.Navigation.Navigations));
    }

    [Fact]
    public async Task EpisodePage_OpensTheSeasonAndOtherEpisodesButNotItself()
    {
        var detail = await _fixture.Episode().LoadAsync(EpisodeId);

        detail.OpenCardCommand.Execute(detail.MoreEpisodes[1]);
        detail.OpenCrumbCommand.Execute(new DetailCrumb("Episode 1", EpisodeId, false));
        detail.OpenCrumbCommand.Execute(detail.Breadcrumbs[1]);

        Assert.Equal(new (AppRoute, object?)[] { (AppRoute.Item, Episode2Id), (AppRoute.Item, Season3Id) }, _fixture.Navigation.Navigations);
    }

    [Fact]
    public async Task EpisodePage_TheCurrentCard_OpensNothing()
    {
        var detail = await _fixture.Episode().LoadAsync(EpisodeId);
        var current = Assert.Single(detail.MoreEpisodes, card => card.IsCurrent);

        // The page stays, as the web's link to the page it is on.
        detail.OpenCardCommand.Execute(current);

        Assert.Empty(_fixture.Navigation.Navigations);
    }

    [Fact]
    public async Task GoBack_LeavesThroughTheShell()
    {
        _fixture.Navigation.NavigateTo(AppRoute.Home);
        _fixture.Navigation.NavigateTo(AppRoute.Item, "movie-gone");
        _fixture.Get(ItemPath("movie-gone"), ScriptedSilo.Problem(404, ProblemCodes.NotFound));
        var detail = await _fixture.LoadAsync("movie-gone");

        Assert.True(detail.CanGoBack);
        detail.GoBackCommand.Execute(null);

        Assert.Equal(AppRoute.Home, _fixture.Navigation.Current);
    }

    [Fact]
    public async Task FailedLogo_ShowsTheDisplayTitle()
    {
        var detail = await _fixture.Movie().LoadAsync(MovieId);
        var changed = new List<string?>();
        detail.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        detail.OnLogoFailed();

        Assert.False(detail.ShowsLogo);
        Assert.True(detail.ShowsTitleText);
        Assert.Contains(nameof(ItemDetailViewModel.ShowsTitleText), changed);
    }

    [Fact]
    public void Registration_ResolvesTheViewModel()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IUiDispatcher, ImmediateDispatcher>();
        services.AddSingleton<INavigationService, RecordingNavigation>();
        services.AddSingleton<IConfirmation, FakeConfirmation>();
        services.AddSingleton<IDownloadOptionsDialog, FakeDownloadOptionsDialog>();
        // The player layer's, which the title page's downloads ask for.
        services.AddSingleton<IPlaybackDeviceProbe, Granary.Tests.Playback.FakeDeviceProbe>();
        services.AddGranaryCore();
        using var provider = services.BuildServiceProvider();

        Assert.NotSame(provider.GetRequiredService<ItemDetailViewModel>(), provider.GetRequiredService<ItemDetailViewModel>());
        // The calendar's airings are kept for the whole app, so every title page finds what another asked.
        Assert.Same(provider.GetRequiredService<SeriesAirings>(), provider.GetRequiredService<SeriesAirings>());
        Assert.Same(provider.GetRequiredService<EpisodeSpans>(), provider.GetRequiredService<EpisodeSpans>());
        // One set of Download items for every title page, as the downloads they follow are the app's.
        Assert.Same(provider.GetRequiredService<DownloadActions>(), provider.GetRequiredService<DownloadActions>());
    }
}
