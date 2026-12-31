using System.Globalization;
using System.Net;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Requests;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Detail;
using Granary.Tests.Profiles;
using Granary.Tests.Settings;
using static Granary.Tests.Browse.ItemDetailFixture;
using static Granary.Tests.Browse.ItemDetailPayloads;
using static Granary.Tests.Browse.SeasonListing;

namespace Granary.Tests.Browse;

/// <summary>
/// A season's missing and upcoming episodes as the server lists them (the web's useUnavailableEpisodeCards.tsx), and what a
/// missing one offers. The clock stands on Thursday, 1 October 2026, at noon in UTC.
/// </summary>
public sealed class ItemDetailUnavailableEpisodesTests
{
    private const string CapabilityPath = "api/v2/capabilities/unavailable-episodes";
    private const string UnavailablePath = "api/v2/catalog/items/" + Season3Id + "/unavailable-episodes";
    private const string StatePath = "api/v2/catalog/items/" + Season3Id + "/request-state";
    private const string RequestsPath = "api/v2/requests";
    private const string FollowPath = "api/v2/requests/follows/series/96677";
    private const string Offer = """{"media_type":"series","tmdb_id":96677,"seasons":[3],"catalog_season_id":"season-96677-3","newer_field":{"a":1}}""";
    private const string Requestable = $$"""{ "state": "requestable", "season_number": 3, "request": {{Offer}} }""";
    private const string Requested = """{ "state": "requested", "season_number": 3, "requested_by_viewer": true, "following": false, "tmdb_id": 96677 }""";
    private const string Nothing = """{ "state": "none", "season_number": 3 }""";
    private const string Created = """{ "id": "r1", "media_type": "series", "tmdb_id": 96677, "title": "Lupin", "status": "pending" }""";

    private readonly ItemDetailFixture _fixture = new();

    public ItemDetailUnavailableEpisodesTests()
    {
        var catalog = new CatalogApi(_fixture.Silo.Http);
        _fixture.Unavailable = new UnavailableEpisodesSupport(catalog, _fixture.Session, _fixture.Clock);
        _fixture.SeasonRequests = new SeasonRequests(catalog, new RequestsApi(_fixture.Silo.Http), _fixture.Session, _fixture.Logs.For<SeasonRequests>());
        _fixture.Get(CapabilityPath, Ok("""{ "state": "available" }"""));
        _fixture.Get(StatePath, Ok(Nothing));
    }

    [Fact]
    public async Task TheServersEpisodes_StandAmongTheListedOnes_MissingUntilTodayAndUpcomingFromToday()
    {
        Season((1, "2026-09-01"), (4, "2026-09-22"));
        Unavailable((2, "2026-09-08"), (3, "2026-09-15"), (5, "2026-10-01"), (6, "2026-10-02"), (7, "2026-10-09"));

        var detail = await _fixture.LoadAsync(Season3Id);

        Assert.Equal([1, 2, 3, 4, 5, 6, 7], detail.EpisodeGrid.Select(e => e.FirstNumber));
        var cards = detail.EpisodeGrid.OfType<DetailEpisodePlaceholder>().ToList();
        Assert.Equal([true, true, false, false, false], cards.Select(c => c.IsMissing));
        Assert.Equal([$"Aired {Day("2026-09-08")}", $"Aired {Day("2026-09-15")}", "Airs today", $"Airs – {Day("2026-10-02")}", $"Airs – {Day("2026-10-09")}"],
            cards.Select(c => c.Pill));
        Assert.Equal(["", "", "", "tomorrow", "in 8 days"], cards.Select(c => c.Relative));
        Assert.Equal(["MISSING", "MISSING", "UPCOMING", "UPCOMING", "UPCOMING"], cards.Select(c => c.Tag));
        Assert.Equal($"S03E02 · Chapter 2, missing, aired {Day("2026-09-08")}", cards[0].AccessibleName);
        Assert.Equal($"S03E06 · Chapter 6, airs {Day("2026-10-02")}", cards[3].AccessibleName);
        // What plays, is marked and is searched stays the listing's.
        Assert.Equal([EpisodeIdOf(1), EpisodeIdOf(4)], detail.Episodes.Select(e => e.Id));
    }

    [Fact]
    public async Task AnEpisodeTheListingHasByNow_OrWithoutADate_HasNoCard()
    {
        Season((1, "2026-09-01"), (2, "2026-09-08"));
        _fixture.Get(UnavailablePath, Ok($$"""
            { "items": [ {{Item(2, "2026-09-08")}}, { "content_id": "e3", "season_number": 3, "episode_number": 3, "title": "Chapter 3" } ] }
            """));

        var detail = await _fixture.LoadAsync(Season3Id);

        Assert.Equal(2, detail.EpisodeGrid.Count);
    }

    [Fact]
    public async Task TheSpecials_HaveTheirCardsToo()
    {
        const string specials = "season-96677-0";
        _fixture.Get(ItemPath(specials), Ok(ItemDetailPayloads.Season.Replace(Season3Id, specials, StringComparison.Ordinal)
                .Replace("\"season_number\": 3", "\"season_number\": 0", StringComparison.Ordinal)))
            .Get(SeasonItemEpisodesPath(specials), Ok(Episodes(0, (1, "2026-09-01"))))
            .Get($"api/v2/catalog/items/{specials}/unavailable-episodes", Ok($$"""{ "items": [ {{Item(2, "2026-09-08", 0)}} ] }"""));

        var detail = await _fixture.LoadAsync(specials);

        Assert.Equal("S00E02 · Chapter 2", Assert.Single(detail.EpisodeGrid.OfType<DetailEpisodePlaceholder>()).Title);
    }

    [Fact]
    public async Task AServerThatTurnedThemOff_ShowsNone_AndIsNotAskedForThem()
    {
        _fixture.Get(CapabilityPath, Ok("""{ "state": "disabled" }"""));
        Season((1, "2026-09-01"), (4, "2026-09-22"));

        var detail = await _fixture.LoadAsync(Season3Id);

        Assert.Equal(2, detail.EpisodeGrid.Count);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, UnavailablePath));
    }

    [Fact]
    public async Task AnOlderServer_HasTheCalendarNameThem_AndOffersNoRequest()
    {
        _fixture.Get(CapabilityPath, ScriptedSilo.Problem(404, "not_found"));
        var calendar = new FakeCalendar();
        calendar.Airs(2, "The Heist", "2026-09-08");
        _fixture.Airings = new SeriesAirings(new CalendarApi(_fixture.Silo.Http), _fixture.Session, _fixture.Clock);
        _fixture.Spans = new EpisodeSpans(new CatalogApi(_fixture.Silo.Http), _fixture.Session, _fixture.Clock);
        _fixture.Silo.OnUrl(HttpMethod.Get, FakeCalendar.Path, calendar.RespondAsync);
        Season((1, "2026-09-01"), (3, "2026-09-15"));
        _fixture.Guard(1);

        var detail = await _fixture.LoadAsync(Season3Id);

        var missing = Assert.Single(detail.EpisodeGrid.OfType<DetailEpisodePlaceholder>());
        Assert.Equal("S03E02 · The Heist", missing.Title);
        Assert.Null(missing.Request);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, StatePath));
    }

    [Theory]
    [InlineData(CapabilityPath)]
    [InlineData(UnavailablePath)]
    public async Task AReadThatFails_ShowsTheSeasonAsListed(string path)
    {
        Season((1, "2026-09-01"), (4, "2026-09-22"));
        Unavailable((2, "2026-09-08"));
        _fixture.Get(path, Busy());

        var detail = await _fixture.LoadAsync(Season3Id);

        Assert.Equal(2, detail.EpisodeGrid.Count);
        Assert.False(detail.HasActionError);
    }

    [Fact]
    public async Task TheCapability_IsAskedAgainAfterAMinute()
    {
        Season((1, "2026-09-01"));
        Unavailable();

        await _fixture.LoadAsync(Season3Id);
        await _fixture.LoadAsync(Season3Id);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, CapabilityPath));

        _fixture.Clock.Advance(UnavailableEpisodesSupport.KeepFor);
        await _fixture.LoadAsync(Season3Id);
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, CapabilityPath).Count);
    }

    [Fact]
    public async Task MoreThanThreeMissingInARow_AreOneStack_AndThreeAreNot()
    {
        Season((4, "2026-08-01"));
        Unavailable((1, "2026-07-01"), (2, "2026-07-08"), (3, "2026-07-15"),
            (5, "2026-08-08"), (6, "2026-08-15"), (7, "2026-08-22"), (8, "2026-08-29"), (9, "2026-10-08"));

        var detail = await _fixture.LoadAsync(Season3Id);

        Assert.Equal([1, 2, 3, 4, 5, 9], detail.EpisodeGrid.Select(e => e.FirstNumber));
        var stack = Assert.IsType<DetailMissingStack>(detail.EpisodeGrid[4]);
        Assert.Equal((5, 8, 4), (stack.First, stack.Last, stack.Count));
        Assert.Equal("4 missing episodes", stack.Pill);
        Assert.Equal($"Aired {Day("2026-08-08")} – {Day("2026-08-29")}", stack.Aired);
        Assert.Equal("S03E05–E08", stack.Caption);
        Assert.Equal("4 missing episodes, S03E05 to S03E08. Show all.", stack.AccessibleName);
    }

    [Fact]
    public async Task AStackThatAiredOnOneDay_NamesTheDayOnce()
    {
        Season();
        Unavailable((1, "2026-07-01"), (2, "2026-07-01"), (3, "2026-07-01"), (4, "2026-07-01"));

        var detail = await _fixture.LoadAsync(Season3Id);

        Assert.Equal($"Aired {Day("2026-07-01")}", Assert.IsType<DetailMissingStack>(Assert.Single(detail.EpisodeGrid)).Aired);
    }

    [Fact]
    public async Task AStack_UnfoldsInPlace_AndItsFirstAndLastCardFoldItAgain()
    {
        var page = await StackPageAsync();
        int refolded = 0;
        page.Refolded += (_, _) => refolded++;
        var listed = page.Slides[0];

        page.UnfoldCommand.Execute(page.Slides[1]);

        Assert.Equal([1, 2, 3, 4, 5, 6], page.Slides.Select(e => e.FirstNumber));
        Assert.Same(listed, page.Slides[0]);
        Assert.Equal([null, new MissingRun(2, 4), null, null, new MissingRun(2, 4), null],
            page.Slides.Select(e => (e as DetailEpisodePlaceholder)?.Run));
        Assert.Equal((1, 1), (page.LeadingSlide, refolded));
        Assert.Equal("Fold 4 missing episodes", ((DetailEpisodePlaceholder)page.Slides[1]).Run!.FoldName);

        page.FoldCommand.Execute(((DetailEpisodePlaceholder)page.Slides[4]).Run);

        Assert.Equal([1, 2, 6], page.Slides.Select(e => e.FirstNumber));
        Assert.IsType<DetailMissingStack>(page.Slides[1]);
        Assert.Equal((1, 2), (page.LeadingSlide, refolded));
    }

    [Fact]
    public async Task AnUnfoldedRunAcrossTwoRanges_FoldsFromItsOtherEnd_IntoTheRangeOfItsStack()
    {
        Series();
        Season((1, "2026-01-01"));
        Unavailable([.. Enumerable.Range(2, 60).Select(n => (n, "2026-02-01"))]);
        var page = await _fixture.LoadPageAsync(SeriesId);
        Assert.False(page.HasRanges);

        page.UnfoldCommand.Execute(page.Slides[1]);
        Assert.True(page.HasRanges);
        page.ShowRange(1);
        page.FoldCommand.Execute(((DetailEpisodePlaceholder)page.Slides[^1]).Run);

        Assert.False(page.HasRanges);
        Assert.Equal((0, 1), (page.Range, page.LeadingSlide));
        Assert.IsType<DetailMissingStack>(page.Slides[1]);
    }

    [Fact]
    public async Task AnotherSeason_AndBack_ShowsTheStackFolded()
    {
        var page = await StackPageAsync();
        page.UnfoldCommand.Execute(page.Slides[1]);

        page.SelectSeasonCommand.Execute(page.SeasonPills.Single(p => p.SeasonNumber == 1));
        page.SelectSeasonCommand.Execute(page.SeasonPills.Single(p => p.SeasonNumber == 3));

        Assert.IsType<DetailMissingStack>(page.Slides[1]);
    }

    [Fact]
    public async Task TheArt_IsTheEpisodesOwnStill_ThenTheSeasonsAndTheSeriesPoster()
    {
        Series();
        Season((1, "2026-09-01"));
        _fixture.Get(UnavailablePath, Ok($$"""
            { "items": [ {{Item(2, "2026-09-08", still: "/s2.webp", own: "true")}}, {{Item(3, "2026-09-15", still: "/s3.webp", own: "false")}} ] }
            """));

        var page = await _fixture.LoadPageAsync(SeriesId);

        var art = page.Slides.OfType<DetailEpisodePlaceholder>().Select(p => p.Art).ToList();
        Assert.EndsWith("/s2.webp", art[0].Still!.AbsolutePath, StringComparison.Ordinal);
        // Artwork that only stands in for a still is not one.
        Assert.Null(art[1].Still);
        Assert.Equal(page.Main.Poster, art[0].SeriesPoster);
        Assert.NotNull(art[0].SeriesPoster);
        Assert.Equal(page.Season!.Poster, art[0].SeasonPoster);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AProfileThatHidesUnwatchedImages_SeesNoStill_NorBeforeItsSwitchesAreKnown(bool known)
    {
        _fixture.Spoilers = known ? await SpoilerSwitches.StartedAsync() : SpoilerSwitches.Unread(images: false);
        Season((1, "2026-09-01"));
        _fixture.Get(UnavailablePath, Ok($$"""{ "items": [ {{Item(2, "2026-09-08", still: "/s2.webp", own: "true")}} ] }"""));

        var detail = await _fixture.LoadAsync(Season3Id);
        detail.Activate();
        Assert.Null(Assert.Single(detail.EpisodeGrid.OfType<DetailEpisodePlaceholder>()).Art.Still);

        if (!known)
        {
            await _fixture.Spoilers.StartAsync();
            Assert.NotNull(Assert.Single(detail.EpisodeGrid.OfType<DetailEpisodePlaceholder>()).Art.Still);
        }
        detail.Deactivate();
    }

    [Fact]
    public async Task AMissingEpisode_OffersItsSeason_AndTheOfferGoesBackAsItCame()
    {
        _fixture.Get(StatePath, Ok(Requestable), Ok(Requested));
        var (answer, gate) = Held();
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, answer);
        var chip = await ChipAsync();
        Assert.Equal((SeasonRequestKind.Requestable, "Request"), (chip.Kind, chip.Label));
        Assert.Equal("Requests Season 3 for its missing episodes", chip.Hint);

        var asking = chip.ActCommand.ExecuteAsync(null);

        Assert.Equal((SeasonRequestKind.Requestable, true, "Requesting…"), (chip.Kind, chip.IsPending, chip.Label));
        Assert.False(chip.ActCommand.CanExecute(null));
        gate.SetResult(await Ok(Created)());
        await asking;

        Assert.Equal((SeasonRequestKind.Requested, false, "Requested", ""), (chip.Kind, chip.IsPending, chip.Label, chip.Hint));
        Assert.False(chip.ActCommand.CanExecute(null));
        Assert.Equal(Offer, Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, RequestsPath)).Body);
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, StatePath).Count);
    }

    [Fact]
    public async Task OnlyMissingEpisodes_HaveTheChip_AndASeasonWithoutOneIsNotAskedAbout()
    {
        Season((1, "2026-09-01"));
        Unavailable((2, "2026-10-08"));

        var detail = await _fixture.LoadAsync(Season3Id);
        detail.Activate();

        Assert.Null(Assert.Single(detail.EpisodeGrid.OfType<DetailEpisodePlaceholder>()).Request);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, StatePath));
        detail.Deactivate();
    }

    [Fact]
    public async Task AFailedRequest_SaysSo_AndIsOfferedAgainOnceTheSeasonIsReadAgain()
    {
        _fixture.Get(StatePath, Ok(Requestable));
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, Busy());
        var detail = await MissingSeasonAsync();
        var chip = detail.MissingRequest!;

        await chip.ActCommand.ExecuteAsync(null);

        Assert.True(detail.HasActionError);
        Assert.Equal(SeasonRequestKind.Requestable, chip.Kind);
        Assert.True(chip.ActCommand.CanExecute(null));
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, RequestsPath));
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, StatePath).Count);
    }

    [Theory]
    [InlineData(422, false)]
    [InlineData(409, true)]
    [InlineData(403, true)]
    public async Task ARequestTheServerRefuses_IsNotOfferedAgain_UnlessTheReasonCanPass(int status, bool offeredAgain)
    {
        _fixture.Get(StatePath, Ok(Requestable));
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, ScriptedSilo.Problem(status, "refused"));
        var chip = await ChipAsync();

        await chip.ActCommand.ExecuteAsync(null);

        Assert.Equal(offeredAgain ? SeasonRequestKind.Requestable : SeasonRequestKind.None, chip.Kind);
    }

    [Fact]
    public async Task AStateThatCannotBeReadAfterARequest_OffersNothing()
    {
        _fixture.Get(StatePath, Ok(Requestable), Busy());
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, Ok(Created));
        var chip = await ChipAsync();

        await chip.ActCommand.ExecuteAsync(null);

        Assert.Equal(SeasonRequestKind.None, chip.Kind);
    }

    [Fact]
    public async Task AReadFromBeforeTheRequest_DoesNotOfferItAgain()
    {
        var (slow, gate) = Held();
        _fixture.Get(StatePath, Ok(Requestable), slow, Ok(Requested));
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, Ok(Created));
        var detail = await MissingSeasonAsync();
        var chip = detail.MissingRequest!;
        detail.IsSuspended = true;
        detail.IsSuspended = false;
        var before = chip.Reading;

        await chip.ActCommand.ExecuteAsync(null);
        gate.SetResult(await Ok(Requestable)());
        await before;

        Assert.Equal(SeasonRequestKind.Requested, chip.Kind);
    }

    [Fact]
    public async Task ThePageOpenedAgain_WhileARequestIsOnItsWay_DoesNotOfferItASecondTime()
    {
        _fixture.Get(StatePath, Ok(Requestable));
        var (answer, gate) = Held();
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, answer);
        var asking = (await ChipAsync()).ActCommand.ExecuteAsync(null);

        var again = await MissingSeasonAsync();

        Assert.True(again.MissingRequest!.IsPending);
        await again.MissingRequest.ActCommand.ExecuteAsync(null);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, RequestsPath));
        gate.SetResult(await Ok(Created)());
        await asking;
    }

    [Fact]
    public async Task TheSeriesOtherSeasons_OfferNothing_WhileARequestIsOnItsWay()
    {
        _fixture.Get(StatePath, Ok(Requestable), Ok(Requested))
            .Get("api/v2/catalog/items/season-96677-1/request-state", Ok(Requestable.Replace("\"season_number\": 3", "\"season_number\": 1", StringComparison.Ordinal)));
        var (answer, gate) = Held();
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, answer);
        var chip = await ChipAsync();
        var other = _fixture.SeasonRequests!.Of(ScriptedSilo.Base, "7", SeriesId, "season-96677-1", 1);
        await other.ReadAsync();
        Assert.Equal(SeasonRequestKind.Requestable, other.Kind);

        var asking = chip.ActCommand.ExecuteAsync(null);
        Assert.Equal(SeasonRequestKind.None, other.Kind);
        gate.SetResult(await Ok(Created)());
        await asking;

        // Not on screen, it is read again once it shows, and offers nothing until then.
        Assert.Equal(SeasonRequestKind.None, other.Kind);
        await other.ReadAsync();
        Assert.Equal(SeasonRequestKind.Requestable, other.Kind);
    }

    [Fact]
    public async Task SomeoneElsesRequest_CanBeFollowed_AndLeftAgain()
    {
        _fixture.Get(StatePath, Ok(Followed(false)), Ok(Followed(true)), Ok(Followed(false)));
        _fixture.Silo.On(HttpMethod.Put, FollowPath, ScriptedSilo.NoContent()).On(HttpMethod.Delete, FollowPath, ScriptedSilo.NoContent());
        var chip = await ChipAsync();
        Assert.Equal((SeasonRequestKind.Followable, "Notify me"), (chip.Kind, chip.Label));

        await chip.ActCommand.ExecuteAsync(null);
        Assert.Equal((true, "Notifying"), (chip.IsFollowing, chip.Label));
        Assert.Contains("catalog_season_id=" + Season3Id, Assert.Single(_fixture.Silo.SentTo(HttpMethod.Put, FollowPath)).Uri.Query, StringComparison.Ordinal);

        await chip.ActCommand.ExecuteAsync(null);
        Assert.Equal((false, "Notify me"), (chip.IsFollowing, chip.Label));
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Delete, FollowPath));
    }

    [Fact]
    public async Task AFailedNotifyMe_SaysSo_AndKeepsItsChip_EvenWhenTheStateCannotBeRead()
    {
        _fixture.Get(StatePath, Ok(Followed(false)), Busy());
        _fixture.Silo.On(HttpMethod.Put, FollowPath, Busy());
        var detail = await MissingSeasonAsync();
        var chip = detail.MissingRequest!;

        await chip.ActCommand.ExecuteAsync(null);

        Assert.True(detail.HasActionError);
        Assert.Equal((SeasonRequestKind.Followable, false, false), (chip.Kind, chip.IsPending, chip.IsFollowing));
    }

    [Theory]
    [InlineData("""{ "state": "requested", "season_number": 3 }""", SeasonRequestKind.Requested)]
    [InlineData("""{ "state": "requestable", "season_number": 4, "request": {} }""", SeasonRequestKind.None)]
    [InlineData("""{ "state": "requestable", "season_number": 3 }""", SeasonRequestKind.None)]
    [InlineData("""{ "state": "something newer", "season_number": 3 }""", SeasonRequestKind.None)]
    public async Task AnAnswerAboutAnotherSeason_OrOneNotKnown_OffersNothing(string state, SeasonRequestKind expected)
    {
        _fixture.Get(StatePath, Ok(state));

        Assert.Equal(expected, (await ChipAsync()).Kind);
    }

    [Fact]
    public async Task TheSeasonShownAgain_IsAskedAboutAgain()
    {
        _fixture.Get(StatePath, Ok(Requestable), Ok(Nothing));
        var detail = await MissingSeasonAsync();
        Assert.Equal(SeasonRequestKind.Requestable, detail.MissingRequest!.Kind);

        detail.IsSuspended = true;
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, StatePath));
        detail.IsSuspended = false;
        await detail.MissingRequest.Reading;

        Assert.Equal(SeasonRequestKind.None, detail.MissingRequest.Kind);
    }

    [Fact]
    public async Task AnotherProfile_SendsNothingFromTheLastOnesPage()
    {
        _fixture.Get(StatePath, Ok(Requestable));
        var chip = await ChipAsync();
        _fixture.Session.ProfileId = "8";

        await chip.ActCommand.ExecuteAsync(null);

        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Post, RequestsPath));
    }

    private static string Followed(bool following) =>
        $$"""{ "state": "requested", "season_number": 3, "requested_by_viewer": false, "following": {{(following ? "true" : "false")}}, "tmdb_id": 96677 }""";

    private static string Day(string isoDate) => MediaCardFactory.FormatDate(DateOnly.ParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture));

    private static string Item(int number, string airDate, int season = 3, string? still = null, string own = "null") => $$"""
        { "content_id": "{{EpisodeIdOf(number, season)}}", "season_number": {{season}}, "episode_number": {{number}}, "title": "Chapter {{number}}",
          "air_date": "{{airDate}}", "still_url": "{{still}}", "still_is_episode_still": {{own}}, "files": [] }
        """;

    private void Season(params (int Number, string AirDate)[] episodes) =>
        _fixture.Get(ItemPath(Season3Id), Ok(ItemDetailPayloads.Season)).Get(SeasonItemEpisodesPath(Season3Id), Ok(Episodes(episodes)));

    private void Unavailable(params (int Number, string AirDate)[] episodes) =>
        _fixture.Get(UnavailablePath, Ok($$"""{ "items": [ {{string.Join(", ", episodes.Select(e => Item(e.Number, e.AirDate)))}} ] }"""));

    // The series' page opens on season 3; its other seasons lack nothing.
    private void Series()
    {
        _fixture.Series();
        foreach (int season in (int[])[0, 1, 2])
        {
            _fixture.Get($"api/v2/catalog/items/season-96677-{season}/unavailable-episodes", Ok(NoEpisodes));
        }
    }

    private async Task<ItemPageViewModel> StackPageAsync()
    {
        Series();
        Season((1, "2026-07-01"), (6, "2026-08-05"));
        Unavailable((2, "2026-07-08"), (3, "2026-07-15"), (4, "2026-07-22"), (5, "2026-07-29"));
        var page = await _fixture.LoadPageAsync(SeriesId);
        Assert.Equal(3, page.Slides.Count);
        return page;
    }

    private async Task<ItemDetailViewModel> MissingSeasonAsync()
    {
        Season((1, "2026-09-01"));
        Unavailable((2, "2026-09-08"));
        var detail = await _fixture.LoadAsync(Season3Id);
        detail.Activate();
        await detail.MissingRequest!.Reading;
        Assert.Same(detail.MissingRequest, Assert.Single(detail.EpisodeGrid.OfType<DetailEpisodePlaceholder>()).Request);
        return detail;
    }

    private async Task<SeasonRequest> ChipAsync() => (await MissingSeasonAsync()).MissingRequest!;
}
