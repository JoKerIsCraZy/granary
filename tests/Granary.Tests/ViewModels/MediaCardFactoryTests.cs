using Granary.Core.Api.Catalog;
using Granary.Core.ViewModels.Cards;

namespace Granary.Tests.ViewModels;

public sealed class MediaCardFactoryTests
{
    private static readonly Uri Server = new("https://silo.test/media");

    private static CatalogItem Movie() => new()
    {
        ContentId = "movie-1",
        Type = CatalogItemTypes.Movie,
        Title = "Masterplan",
        Year = 2026,
        PosterUrl = "/api/v2/artwork/p.webp?sig=a",
        BackdropUrl = "/api/v2/artwork/b.webp?sig=b",
        OverlaySummary = new CatalogItemOverlay { Resolution = "1080p", Audio = "eac3" },
        RatingImdb = 5.44,
        UserState = new CatalogItemUserState(false, false, false, false),
    };

    // The first episode of a season that began in the last 14 days, as Silo's sections mark it (internal/sections/fetcher.go,
    // recentSeasonPremiereBadges).
    private static CatalogItem SeasonPremiere(string? source) => new()
    {
        ContentId = "ep-21", Type = CatalogItemTypes.Episode, Title = "Homecoming", SeriesTitle = "Harbor Lights",
        SeasonNumber = 2, EpisodeNumber = 1, ItemSource = source, Badges = ["season_premiere"],
    };

    [Fact]
    public void MoviePoster_ShowsYear_AndCarriesWhatItsBadgesSay()
    {
        var card = MediaCardFactory.Poster(Movie(), Server);

        Assert.Equal(MediaCardShape.Poster, card.Shape);
        Assert.Equal("Masterplan", card.Title);
        Assert.Equal("2026", card.Subtitle);
        Assert.Equal(("1080p", "eac3", 5.44), (card.Overlay?.Resolution, card.Overlay?.Audio, card.Overlay?.RatingImdb));
        Assert.Null(card.StatusBadge);
        Assert.Equal(new Uri("https://silo.test/media/api/v2/artwork/p.webp?sig=a"), card.ImageUrl);
        Assert.Null(card.Progress);
    }

    [Fact]
    public void Cards_CarryTheThumbhashOfThePictureTheyShow()
    {
        var item = Movie() with { PosterThumbhash = "poster-hash", BackdropThumbhash = "backdrop-hash" };
        var withoutPoster = item with { PosterUrl = null };

        Assert.Equal("poster-hash", MediaCardFactory.Poster(item, Server).ImageThumbhash);
        Assert.Equal("backdrop-hash", MediaCardFactory.Landscape(item, Server).ImageThumbhash);
        Assert.Equal("backdrop-hash", MediaCardFactory.Poster(withoutPoster, Server).ImageThumbhash);
        Assert.Equal("poster-hash", MediaCardFactory.Landscape(item with { BackdropUrl = null }, Server).ImageThumbhash);
        Assert.Equal("still-hash", MediaCardFactory.Episode(new Episode { ContentId = "ep-1", StillUrl = "/s.webp", StillThumbhash = "still-hash" }, Server).ImageThumbhash);
    }

    [Theory]
    [InlineData("2160p", "DV.HDR10", "4K DV")]
    [InlineData("4k", null, "4K")]
    [InlineData("1080p", "HDR10", "1080P HDR")]
    [InlineData("4320p", null, "8K")]
    [InlineData("720p", "HLG", "720P HDR")]
    [InlineData(null, "DV", null)]
    public void Resolution_IsWordedLikeTheWeb(string? resolution, string? hdr, string? expected) =>
        Assert.Equal(expected, MediaCardFactory.ResolutionText(new CatalogItemOverlay { Resolution = resolution, Hdr = hdr }));

    [Fact]
    public void EpisodePoster_ShowsSeriesEpisodeTitleAndCode_AsTheWebGrid()
    {
        var episode = new CatalogItem
        {
            ContentId = "ep-1", Type = CatalogItemTypes.Episode, Title = "Safe Harbor", SeriesTitle = "Tracker",
            SeasonNumber = 4, EpisodeNumber = 1, Year = 2026,
        };

        var card = MediaCardFactory.Poster(episode, Server);

        Assert.Equal("Tracker", card.Title);
        Assert.Equal("Safe Harbor", card.EpisodeTitle);
        Assert.Equal("S04E01", card.Subtitle);
        Assert.Equal("Tracker, Safe Harbor, S04E01", card.AccessibleName);
    }

    [Fact]
    public void EpisodePoster_WithoutASeriesTitleOrNumbers_KeepsOneTitle()
    {
        var untitled = new CatalogItem { ContentId = "ep-1", Type = CatalogItemTypes.Episode, Title = "Pilot", SeasonNumber = 1, EpisodeNumber = 12 };
        var unnumbered = new CatalogItem { ContentId = "ep-2", Type = CatalogItemTypes.Episode, Title = "Special", SeriesTitle = "Tracker", Year = 2024 };

        var first = MediaCardFactory.Poster(untitled, Server);
        var second = MediaCardFactory.Poster(unnumbered, Server);

        Assert.Equal(("Pilot", null, "S01E12"), (first.Title, first.EpisodeTitle, first.Subtitle));
        Assert.Equal(("Tracker", null, "2024"), (second.Title, second.EpisodeTitle, second.Subtitle));
    }

    [Fact]
    public void SeriesPoster_ShowsYearAndSeries_AndCarriesItsStatus()
    {
        var series = new CatalogItem { ContentId = "s-1", Type = CatalogItemTypes.Series, Title = "Lupin", Year = 2021, ShowStatus = "Returning Series" };

        var card = MediaCardFactory.Poster(series, Server);

        Assert.Equal("2021 SERIES", card.Subtitle);
        Assert.Equal("Returning Series", card.Overlay?.ShowStatus);
        Assert.Null(card.Overlay?.AvailabilityTotal);
        Assert.Null(card.StatusBadge);
        Assert.Null(card.ImageUrl);
    }

    // The web rounds the time left to the nearest minute (ContinueWatchingCard.tsx: Math.round), as Silo's apps show it.
    [Theory]
    [InlineData(3000 - (36.4 * 60), "36 min left")]
    [InlineData(3000 - (36.5 * 60), "37 min left")]
    [InlineData(3000 - (36.6 * 60), "37 min left")]
    [InlineData(3000 - 20, "0 min left")]
    public void TheTimeLeft_IsRoundedToTheNearestMinute_AsOnTheWeb(double position, string expected)
    {
        var episode = new CatalogItem
        {
            ContentId = "ep-1",
            Type = CatalogItemTypes.Episode,
            Title = "Schulanfang",
            SeriesTitle = "ted",
            SeasonNumber = 1,
            EpisodeNumber = 1,
            PositionSeconds = position,
            DurationSeconds = 3000,
            ItemSource = ItemSources.InProgress,
        };
        var section = new Section { Id = "cw", SectionType = SectionTypes.ContinueWatching, Title = "Continue Watching" };

        var card = MediaCardFactory.ForSection(section, episode, Server);

        Assert.Equal(expected, card.Caption);
    }

    [Fact]
    public void ContinueWatchingEpisode_IsALandscapeCardWithTimeLeft()
    {
        var episode = new CatalogItem
        {
            ContentId = "ep-1",
            Type = CatalogItemTypes.Episode,
            Title = "Schulanfang",
            SeriesTitle = "ted",
            SeasonNumber = 1,
            EpisodeNumber = 1,
            PositionSeconds = 600,
            DurationSeconds = 1680,
            BackdropUrl = "https://cdn.test/still.webp",
            ItemSource = ItemSources.InProgress,
        };
        var section = new Section { Id = "cw", SectionType = SectionTypes.ContinueWatching, Title = "Continue Watching" };

        var card = MediaCardFactory.ForSection(section, episode, Server);

        Assert.Equal(MediaCardShape.Landscape, card.Shape);
        Assert.Equal("ted", card.Title);
        Assert.Equal("Season 1 Episode 1 • Schulanfang", card.Subtitle);
        Assert.Equal("18 min left", card.Caption);
        Assert.Null(card.CaptionBadge);
        Assert.Equal(600.0 / 1680, card.Progress!.Value, 3);
        Assert.Equal(new Uri("https://cdn.test/still.webp"), card.ImageUrl);
    }

    [Fact]
    public void NextUpCard_SaysNextEpisode()
    {
        var next = new CatalogItem
        {
            ContentId = "ep-2", Type = CatalogItemTypes.Episode, Title = "Blind Rooster", SeriesTitle = "Tulsa King",
            SeasonNumber = 4, EpisodeNumber = 2, ItemSource = ItemSources.NextUp,
        };

        var card = MediaCardFactory.Landscape(next, Server);

        Assert.Equal("Next Episode", card.Caption);
        Assert.Null(card.CaptionBadge);
        Assert.Null(card.Progress);
    }

    [Fact]
    public void ContinueWatchingCard_OfANewSeasonsFirstEpisode_SaysNewSeasonAfterItsTimeLeft()
    {
        var premiere = SeasonPremiere(ItemSources.InProgress) with { PositionSeconds = 600, DurationSeconds = 1680 };
        var section = new Section { Id = "cw", SectionType = SectionTypes.ContinueWatching, Title = "Continue Watching" };

        var card = MediaCardFactory.ForSection(section, premiere, Server);

        Assert.Equal("18 min left", card.Caption);
        Assert.Equal("NEW SEASON", card.CaptionBadge);
    }

    [Fact]
    public void NextUpCard_OfANewSeasonsFirstEpisode_SaysNewSeasonInsteadOfNextEpisode()
    {
        var card = MediaCardFactory.ForSection(SectionTypes.NextUp, SeasonPremiere(ItemSources.NextUp), Server);

        Assert.Null(card.Caption);
        Assert.Equal("NEW SEASON", card.CaptionBadge);
    }

    [Fact]
    public void NextUpCard_WithAnotherBadge_KeepsItsUsualText()
    {
        var card = MediaCardFactory.Landscape(SeasonPremiere(ItemSources.NextUp) with { Badges = ["new"] }, Server);

        Assert.Equal("Next Episode", card.Caption);
        Assert.Null(card.CaptionBadge);
        Assert.Null(card.CaptionBadgeName);
        Assert.Equal("NEW", card.StatusBadge);
    }

    [Fact]
    public void SeriesAndSeasonCards_CarryWhatTheLibraryHasOfThem()
    {
        var series = new CatalogItem { ContentId = "s-1", Type = CatalogItemTypes.Series, Title = "Lupin", Availability = new(2, 3) };
        var season = new CatalogItemDetail { ContentId = "s-1-1", Type = CatalogItemTypes.Season, SeasonNumber = 1, Availability = new(5, 10) };

        var onSeries = MediaCardFactory.Poster(series, Server).Overlay;
        var onSeason = MediaCardFactory.SeasonPoster(season, null, Server).Overlay;

        Assert.Equal((2, 3), (onSeries?.AvailabilityHave, onSeries?.AvailabilityTotal));
        Assert.Equal((5, 10), (onSeason?.AvailabilityHave, onSeason?.AvailabilityTotal));
        Assert.Null(MediaCardFactory.SeasonPoster(season with { Availability = null }, null, Server).Overlay);
    }

    [Fact]
    public void NewSeasonCard_IsAnnouncedAsANewSeason()
    {
        var card = MediaCardFactory.Landscape(SeasonPremiere(ItemSources.NextUp), Server);

        Assert.Equal("Harbor Lights, Season 2 Episode 1 • Homecoming, New Season", card.AccessibleName);
    }

    [Fact]
    public void PosterCards_ShowNoNewSeason_AsTheWebsOtherSectionCards()
    {
        // The web's SectionItemCard shows an upcoming event's badges only; a section item's season_premiere shows on its
        // Continue Watching card alone.
        var section = new Section { Id = "ra", SectionType = SectionTypes.RecentlyAdded, Title = "Recently Added Episodes" };

        Assert.Null(MediaCardFactory.ForSection(section, SeasonPremiere(null), Server).CaptionBadge);
        Assert.Null(MediaCardFactory.Poster(SeasonPremiere(ItemSources.NextUp), Server).CaptionBadge);
    }

    [Fact]
    public void RecentlyAddedRow_UsesPosters()
    {
        var section = new Section { Id = "ra", SectionType = SectionTypes.RecentlyAdded, Title = "Recently Added Movies" };

        Assert.Equal(MediaCardShape.Poster, MediaCardFactory.ForSection(section, Movie(), Server).Shape);
    }

    [Fact]
    public void AWatchedTitlesPoster_HasTheMark_AndNoProgress()
    {
        var movie = Movie() with
        {
            Status = "matched", PositionSeconds = 100, DurationSeconds = 200, UserState = new CatalogItemUserState(true, true, true, false),
        };

        var card = MediaCardFactory.Poster(movie, Server);

        Assert.True(card.ShowsWatchedMark);
        Assert.Null(card.EpisodesLeft);
        Assert.Null(card.Progress);
        Assert.True(card.IsWatched);
        Assert.True(card.IsFavorite);
        Assert.True(card.InWatchlist);
    }

    // The web's remainingEpisodes: a count only once the profile has watched an episode and has some left.
    [Theory]
    [InlineData(false, 2, 8, 8)]
    [InlineData(false, 0, 10, null)]
    [InlineData(false, 3, 0, null)]
    [InlineData(true, 10, 0, null)]
    [InlineData(false, null, null, null)]
    public void AStartedSeriesPoster_CountsTheEpisodesLeft(bool played, int? watched, int? unplayed, int? left)
    {
        var series = Movie() with
        {
            Type = CatalogItemTypes.Series, Status = "matched",
            UserState = new CatalogItemUserState(played, false, false, false) { WatchedCount = watched, UnplayedCount = unplayed },
        };

        var card = MediaCardFactory.Poster(series, Server);

        Assert.True(card.ShowsWatchedMark);
        Assert.Equal(left, card.EpisodesLeft);
    }

    // The web's unstartedEpisodeCount: every episode of a series not started, and only when the server says none was watched.
    [Theory]
    [InlineData(false, 0, 10, 10)]
    [InlineData(false, 2, 8, null)]
    [InlineData(false, 0, 0, null)]
    [InlineData(false, null, 10, null)]
    [InlineData(true, 0, 10, null)]
    public void ASeriesNotStarted_KnowsItsEpisodes(bool played, int? watched, int? unplayed, int? episodes)
    {
        var series = Movie() with
        {
            Type = CatalogItemTypes.Series, Status = "matched",
            UserState = new CatalogItemUserState(played, false, false, false) { WatchedCount = watched, UnplayedCount = unplayed },
        };

        Assert.Equal(episodes, MediaCardFactory.Poster(series, Server).UnstartedEpisodes);
        // A wide card counts no episodes.
        Assert.Null(MediaCardFactory.Landscape(series, Server).UnstartedEpisodes);
    }

    [Fact]
    public void ASeasonNotStarted_KnowsItsEpisodes_OnThePosterOfItsPanel()
    {
        var season = new CatalogItemDetail { ContentId = "s-1-1", Type = CatalogItemTypes.Season, SeasonNumber = 1 };

        Assert.Equal(10, MediaCardFactory.SeasonPoster(season, new WatchRollup { UnplayedCount = 10 }, Server).UnstartedEpisodes);
        Assert.Null(MediaCardFactory.SeasonPoster(season, new WatchRollup { WatchedCount = 2, UnplayedCount = 8 }, Server).UnstartedEpisodes);
        Assert.Null(MediaCardFactory.SeasonPoster(season, null, Server).UnstartedEpisodes);
    }

    // As the web's ItemCard and SectionItemCard: a title still being matched has its own chip, a manga its own counts.
    [Theory]
    [InlineData(CatalogItemTypes.Series, "pending")]
    [InlineData(CatalogItemTypes.Series, "unmatched")]
    [InlineData(CatalogItemTypes.Series, "")]
    [InlineData("manga", "matched")]
    public void ATitleNotMatched_AndAManga_HaveNoWatchStatus(string type, string status)
    {
        var item = Movie() with
        {
            Type = type, Status = status, UserState = new CatalogItemUserState(false, false, false, false) { WatchedCount = 2, UnplayedCount = 8 },
        };

        var card = MediaCardFactory.Poster(item, Server);

        Assert.False(card.ShowsWatchedMark);
        Assert.Null(card.EpisodesLeft);
    }

    [Fact]
    public void AWideCard_HasTheWatchedMark_ButNeverCountsEpisodes()
    {
        var series = Movie() with
        {
            Type = CatalogItemTypes.Series, Status = "matched",
            UserState = new CatalogItemUserState(false, false, false, false) { WatchedCount = 2, UnplayedCount = 8 },
        };

        var card = MediaCardFactory.Landscape(series, Server);

        Assert.True(card.ShowsWatchedMark);
        Assert.False(card.IsWatched);
        Assert.Null(card.EpisodesLeft);
    }

    [Fact]
    public void Episode_ShowsCodeTitleDateAndRuntime()
    {
        var episode = new Episode
        {
            ContentId = "ep-5", SeasonNumber = 3, EpisodeNumber = 1, Title = "Chapter 1", Runtime = 52, AirDate = "2026-10-23",
            Overview = "Assane devises a plan.", StillUrl = "/api/v2/artwork/e.webp",
            UserData = new WatchRollup { Played = true },
        };

        var card = MediaCardFactory.Episode(episode, Server);

        Assert.Equal("S03E01 · Chapter 1", card.Title);
        Assert.Equal("Oct 23, 2026 · 52m", card.Subtitle);
        Assert.Equal("Assane devises a plan.", card.Caption);
        Assert.True(card.IsWatched);
        Assert.True(card.ShowsWatchedMark);
        Assert.Equal("ep-5", card.PlayContentId);
    }
}
