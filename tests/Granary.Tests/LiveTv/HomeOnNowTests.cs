using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using static Granary.Tests.Browse.BrowsePayloads;

namespace Granary.Tests.LiveTv;

/// <summary>Home's rows of what Live TV has on now: where they stand, when they are read and what they draw.</summary>
public sealed class HomeOnNowTests : IDisposable
{
    private const string HomeRows = "api/v2/tv/home-rows";
    private const string SectionsPath = "api/v2/home/sections";

    private readonly LiveTvHarness _live = new();

    public HomeOnNowTests()
    {
        _live.Library.Answer(LiveTvHarness.Capabilities, TvPayloads.Available.Replace("\"home_rows\": false", "\"home_rows\": true"));
        _live.Library.Answer(HomeRows, Rows(Row("r1")));
        _live.Library.Answer(SectionsPath, Sections(
            Section("cw", "continue_watching", 0), Section("recent", "recently_added", 1, Item("m1")), Section("top", "top_rated", 1, Item("m2"))));
        _live.Fill(3);
        _live.Channels[0] = new("c1", _live.On(1, favorite: true));
        _live.Channels[1] = new("c2", _live.On(2, favorite: true));
    }

    public void Dispose() => _live.Dispose();

    [Fact]
    public async Task ARow_StandsRightAfterTheSectionItNames_AlsoOneWithoutCards()
    {
        _live.Library.Answer(HomeRows, Rows(Row("r1", after: "recent"), Row("r2", after: "cw"), Row("r3", after: "recent")));

        var home = await OpenAsync();

        Assert.Equal(["r2", "recent", "r1", "r3", "top"], Places(home));
    }

    [Fact]
    public async Task ARowThatNamesNoSection_OrOneHomeDoesNotShow_StandsAtTheTop()
    {
        _live.Library.Answer(SectionsPath, Sections(Featured("hero", "recently_added", 1, Item("m0")), Section("recent", "recently_added", 1, Item("m1"))));
        _live.Library.Answer(HomeRows, Rows(Row("r1", after: "hero"), Row("r2", after: "gone"), Row("r3")));

        var home = await OpenAsync();

        Assert.True(home.Banner.HasSlides);
        Assert.Equal(["r1", "r2", "r3", "recent"], Places(home));
    }

    [Fact]
    public async Task ARow_ReadsItsChannelsOnlyNearTheScreen_AsManyAsItShows()
    {
        _live.Library.Answer(HomeRows, Rows(Row("r1", source: "group", group: "News", limit: 12)));
        var home = await OpenAsync();
        var row = Live(home);

        Assert.Empty(_live.Asked());
        Assert.False(row.IsDrawn);

        await NearAsync(row);

        Assert.Equal("group=News&limit=12", Assert.Single(_live.Asked()).Replace("&offset=0", "").Replace("offset=0&", ""));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(500, 50)]
    public async Task ARowsLimit_IsKeptWithinWhatARowShows(int limit, int asked)
    {
        _live.Library.Answer(HomeRows, Rows(Row("r1", limit: limit)));
        var home = await OpenAsync();

        await NearAsync(Live(home));

        Assert.Contains($"limit={asked}", Assert.Single(_live.Asked()).Split('&'));
    }

    [Fact]
    public async Task ARow_ShowsItsNameAndHowManyChannelsThereAre()
    {
        _live.Library.Answer(HomeRows, Rows(Row("r1", limit: 1), Row("r2", title: "Our news", source: "collection", collection: "n1")));
        var home = await OpenAsync();
        var row = Live(home);

        await NearAsync(row);

        Assert.Equal(HomeOnNowState.Cards, row.State);
        Assert.Equal("On Now", row.Title);
        Assert.Equal("See all 2", row.SeeAllText);
        Assert.Equal("c1", Assert.Single(row.List!.Cards).Channel.Id);
        Assert.Equal("Our news", Live(home, "r2").Title);
    }

    [Fact]
    public async Task ACardOfHome_HasNoDetails()
    {
        var home = await OpenAsync();
        var row = Live(home);
        await NearAsync(row);

        var card = row.List!.Cards[0];

        Assert.True(card.Text.HasProgram);
        Assert.False(card.OffersDetails);
    }

    [Fact]
    public async Task SeeAll_OpensOnNowOnTheSameChannels()
    {
        _live.Library.Answer(HomeRows, Rows(Row("r1", source: "collection", collection: "n1")));
        _live.Members["n1"] = ["c3"];
        _live.CollectionList = TvPayloads.Collections(0, ("n1", "News", 1, false));
        var home = await OpenAsync();
        await NearAsync(Live(home));

        Live(home).SeeAllCommand.Execute(null);

        var (route, parameter) = _live.Library.Navigation.Navigations[^1];
        Assert.Equal(AppRoute.LiveTv, route);
        var channels = Assert.IsType<LiveTvOnNowRouteParameter>(parameter);
        Assert.Equal((false, "n1", null), (channels.FavoritesOnly, channels.CollectionId, channels.Group));

        _live.Choices.Remember(choice => choice with { View = LiveTvView.FullGuide, FavoritesOnly = true });
        var page = _live.Create();
        page.OpenOnNow(channels);
        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);

        Assert.True(page is { IsOnNow: true, CollectionId: "n1", FavoritesOnly: false });
        // The way there is no choice: the page opens as the profile left it the next time.
        var kept = _live.NewChoicesOnceSaved();
        Assert.True(kept is { View: LiveTvView.FullGuide, FavoritesOnly: true, CollectionId: null });
    }

    [Fact]
    public async Task ACard_WatchesItsChannel()
    {
        var home = await OpenAsync();
        await NearAsync(Live(home));

        await Live(home).List!.Cards[1].WatchCommand.ExecuteAsync(null);

        Assert.Equal(AppRoute.Player, _live.Library.Navigation.Navigations[^1].Route);
    }

    [Theory]
    [InlineData(TvPayloads.Off)]
    [InlineData(TvPayloads.Available)]
    public async Task WithoutLiveTv_OrOnAServerWithoutSuchRows_NothingIsAskedFor(string capabilities)
    {
        _live.Library.Answer(LiveTvHarness.Capabilities, capabilities);

        var home = await OpenAsync();

        Assert.Equal(["recent", "top"], Places(home));
        Assert.Equal(0, _live.Library.Count(HomeRows));
    }

    [Fact]
    public async Task HomesOwnRows_DoNotWaitForLiveTv_AndStayWhenItsRowsCome()
    {
        var release = new TaskCompletionSource();
        _live.Library.Answer(HomeRows, LibraryHarness.Held(release, Rows(Row("r1", after: "recent"))));
        var onNow = CreateOnNow();
        var home = CreateHome(onNow);

        await home.ActivateAsync();

        Assert.False(home.IsLoading);
        Assert.Equal(["recent", "top"], Places(home));
        var (list, recent) = (home.Places, home.Places[0]);

        release.SetResult();
        await onNow.Loading;

        Assert.Equal(["recent", "r1", "top"], Places(home));
        Assert.Same(list, home.Places);
        Assert.Same(recent, home.Places[0]);
    }

    [Fact]
    public async Task WhereCardsStood_PlacesAreHeldTheNextTime_BeforeTheRowsAreKnown()
    {
        _live.Library.Answer(HomeRows, Rows(Row("r1", after: "recent"), Row("r2", source: "group", group: "None")));
        var first = await OpenAsync();
        await NearAsync(Live(first));
        await NearAsync(Live(first, "r2"));
        Assert.Equal((HomeOnNowState.Cards, HomeOnNowState.Nothing), (Live(first).State, Live(first, "r2").State));
        first.Deactivate();

        var release = new TaskCompletionSource();
        _live.Library.Answer(HomeRows, LibraryHarness.Held(release, Rows(Row("r1", after: "recent"))));
        var onNow = CreateOnNow();
        var home = CreateHome(onNow);
        await home.ActivateAsync();

        Assert.Equal(["recent", "r1", "top"], Places(home));
        var held = Live(home);
        Assert.Equal((HomeOnNowState.Places, ""), (held.State, held.Title));

        held.SetNear(true);
        release.SetResult();
        await onNow.Loading;
        await held.List!.Reading;

        // The row that held the place is the one that shows the cards.
        Assert.Same(held, Live(home));
        Assert.Equal((HomeOnNowState.Cards, "On Now"), (held.State, held.Title));
    }

    [Fact]
    public async Task ARowThatLostItsChannels_HoldsNoPlaceTheNextTime()
    {
        var first = await OpenAsync();
        await NearAsync(Live(first));
        Assert.Equal("r1", Assert.Single(_live.Choices.Current.HomePlaces!).Id);
        first.Deactivate();

        _live.Channels.Clear();
        var second = await OpenAsync();
        await NearAsync(Live(second));

        Assert.Equal(HomeOnNowState.Nothing, Live(second).State);
        Assert.Null(_live.NewChoicesOnceSaved().HomePlaces);
    }

    [Fact]
    public async Task ARowTheServerNoLongerNames_GoesAndHoldsNoPlace()
    {
        var home = await OpenAsync();
        await NearAsync(Live(home));
        _live.Library.Answer(HomeRows, Rows());

        home.OnNow!.Reload();
        await home.OnNow.Loading;

        Assert.Equal(["recent", "top"], Places(home));
        Assert.Null(_live.Choices.Current.HomePlaces);
    }

    [Fact]
    public async Task RowsThatCannotBeRead_LeaveHomeAsItIs()
    {
        _live.Library.Answer(HomeRows, ScriptedSilo.Problem(500, "internal"), ScriptedSilo.Json(HttpStatusCode.OK, Rows(Row("r1"))));
        var home = await OpenAsync();
        Assert.Equal(["recent", "top"], Places(home));
        Assert.False(home.HasError);

        // The way back to Home asks again.
        home.Deactivate();
        await home.ActivateAsync();
        await home.OnNow!.Loading;

        Assert.Equal(["r1", "recent", "top"], Places(home));
    }

    [Fact]
    public async Task ChannelsThatCannotBeRead_SaySo_AndRetryReadsThemAgain()
    {
        _live.Instead.Enqueue(ScriptedSilo.Problem(500, "internal"));
        var home = await OpenAsync();
        var row = Live(home);
        await NearAsync(row);
        Assert.Equal(HomeOnNowState.Failure, row.State);
        Assert.NotEmpty(row.List!.Error);

        await row.List.RetryCommand.ExecuteAsync(null);

        Assert.Equal(HomeOnNowState.Cards, row.State);
    }

    [Fact]
    public async Task ACollectionTheProfileDoesNotSee_IsNotDrawn()
    {
        _live.Instead.Enqueue(ScriptedSilo.Problem(404, "not_found"));
        var home = await OpenAsync();

        await NearAsync(Live(home));

        Assert.Equal(HomeOnNowState.Nothing, Live(home).State);
    }

    [Fact]
    public async Task ARow_IsReadAgainAsAProgramEnds_OnlyWhileItIsNear()
    {
        _live.Channels[0] = new("c1", _live.On(1, favorite: true, endsInMinutes: 5));
        var home = await OpenAsync();
        var row = Live(home);
        await NearAsync(row);
        Assert.Single(_live.Asked());

        row.SetNear(false);
        _live.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Single(_live.Asked());

        await NearAsync(row);
        Assert.Equal(2, _live.Asked().Count);
    }

    [Fact]
    public async Task HomeOffScreen_ReadsNothing()
    {
        var home = await OpenAsync();
        await NearAsync(Live(home));
        home.Deactivate();

        _live.Clock.Advance(TimeSpan.FromHours(2));
        _live.Changes.Report(new("another", IsSchedule: true));

        Assert.Single(_live.Asked());
        Assert.Equal(1, _live.Library.Count(HomeRows));
    }

    [Fact]
    public async Task BackOnHome_TheRowsAreReadAgainAfterAMinute()
    {
        var home = await OpenAsync();
        home.Deactivate();
        await home.ActivateAsync();
        await home.OnNow!.Loading;
        Assert.Equal(1, _live.Library.Count(HomeRows));

        home.Deactivate();
        _live.Clock.Advance(HomeOnNowViewModel.StaleAfter);
        await home.ActivateAsync();
        await home.OnNow.Loading;

        Assert.Equal(2, _live.Library.Count(HomeRows));
    }

    [Fact]
    public async Task AStarTurnedOnLiveTv_ShowsBackOnHome()
    {
        _live.Library.Silo.On(HttpMethod.Put, "api/v2/tv/favorites/c3", ScriptedSilo.NoContent());
        var home = await OpenAsync();
        await NearAsync(Live(home));
        _live.Clock.Advance(OnNowList.StaleGap);
        home.Deactivate();

        var page = await _live.OpenAsync();
        _live.Channels[2] = new("c3", _live.On(3, favorite: true));
        await page.List!.Cards[2].ToggleFavoriteCommand.ExecuteAsync(null);
        page.Deactivate();
        await home.ActivateAsync();
        await home.OnNow!.Loading;
        await Live(home).List!.Reading;

        Assert.Equal(["c1", "c2", "c3"], Live(home).List!.Cards.Select(card => card.Channel.Id));
    }

    [Fact]
    public async Task ACollectionThatWentWhileHomeWasAway_TakesItsRowWithIt()
    {
        _live.Library.Answer(HomeRows, Rows(Row("r1"), Row("r2", source: "collection", collection: "n1")));
        _live.Members["n1"] = ["c1", "c3"];
        var home = await OpenAsync();
        home.Deactivate();

        _live.Library.Answer(HomeRows, Rows(Row("r1")));
        _live.Changes.Report(new("another", IsSchedule: false));
        await home.ActivateAsync();
        await home.OnNow!.Loading;

        Assert.Equal(["r1"], home.OnNow.Rows.Select(row => row.Id));
    }

    [Fact]
    public async Task AnotherLineup_BringsOtherRows_AndKeepsTheOnesThatStay()
    {
        var home = await OpenAsync();
        var row = Live(home);
        await NearAsync(row);
        _live.Library.Answer(HomeRows, Rows(Row("r2", after: "top"), Row("r1", after: "recent")));

        _live.Changes.Report(new("another", IsSchedule: false));
        await home.OnNow!.Loading;

        Assert.Equal(["recent", "r1", "top", "r2"], Places(home));
        Assert.Same(row, Live(home));
        Assert.Equal(HomeOnNowState.Cards, row.State);
    }

    [Fact]
    public async Task OnNowRowsAlone_AreNotAnEmptyHome()
    {
        _live.Library.Answer(SectionsPath, Sections());
        var release = new TaskCompletionSource();
        _live.Library.Answer(HomeRows, LibraryHarness.Held(release, Rows(Row("r1"))));
        var onNow = CreateOnNow();
        var home = CreateHome(onNow);
        await home.ActivateAsync();
        Assert.False(home.IsEmpty);

        release.SetResult();
        await onNow.Loading;

        Assert.False(home.IsEmpty);
        Assert.Equal(["r1"], Places(home));
    }

    [Fact]
    public async Task AHomeWithNeither_IsEmpty_OnceThatIsKnown()
    {
        _live.Library.Answer(SectionsPath, Sections());
        var release = new TaskCompletionSource();
        _live.Library.Answer(HomeRows, LibraryHarness.Held(release, Rows()));
        var onNow = CreateOnNow();
        var home = CreateHome(onNow);
        await home.ActivateAsync();
        Assert.False(home.IsEmpty);

        release.SetResult();
        await onNow.Loading;

        Assert.True(home.IsEmpty);
    }

    [Fact]
    public async Task AStar_TurnsOnEveryCardOfTheChannel_AndTheRowsAreReadAgain()
    {
        _live.Library.Answer(HomeRows, Rows(Row("r1"), Row("r2", source: "collection", collection: "n1")));
        _live.Members["n1"] = ["c1", "c3"];
        _live.Library.Silo.On(HttpMethod.Put, "api/v2/tv/favorites/c3", ScriptedSilo.NoContent());
        var home = await OpenAsync();
        var (favorites, collection) = (Live(home), Live(home, "r2"));
        await NearAsync(favorites);
        await NearAsync(collection);
        _live.Channels[2] = new("c3", _live.On(3, favorite: true));

        await collection.List!.Cards[1].ToggleFavoriteCommand.ExecuteAsync(null);
        Assert.True(collection.List.Cards[1].IsFavorite);

        _live.Clock.Advance(OnNowList.StaleGap);
        await favorites.List!.Reading;
        Assert.Equal(["c1", "c2", "c3"], favorites.List.Cards.Select(card => card.Channel.Id));
    }

    [Fact]
    public async Task AStarThatCannotBeSaved_TurnsBack_AndHomeSaysSo()
    {
        _live.Library.Silo.On(HttpMethod.Delete, "api/v2/tv/favorites/c1", ScriptedSilo.Problem(500, "internal"));
        var home = await OpenAsync();
        await NearAsync(Live(home));
        var card = Live(home).List!.Cards[0];

        await card.ToggleFavoriteCommand.ExecuteAsync(null);

        Assert.True(card.IsFavorite);
        Assert.NotEmpty(home.Notice);
    }

    [Fact]
    public async Task AnotherProfile_SeesItsOwnRows()
    {
        var home = await OpenAsync();
        await NearAsync(Live(home));
        _live.Library.Answer(HomeRows, Rows(Row("mine", after: "top")));

        _live.Library.Session.ProfileId = "8";
        home.Deactivate();
        await home.ActivateAsync();
        await home.OnNow!.Loading;

        Assert.Equal(["recent", "top", "mine"], Places(home));
        Assert.Null(_live.Choices.Current.HomePlaces);
    }

    private static List<string> Places(HomeViewModel home) =>
        [.. home.Places.Select(place => place is HomeOnNowRowViewModel live ? live.Id : ((HomeRowViewModel)place).SectionId)];

    private static HomeOnNowRowViewModel Live(HomeViewModel home, string id = "r1") => home.Places.OfType<HomeOnNowRowViewModel>().Single(row => row.Id == id);

    private static async Task NearAsync(HomeOnNowRowViewModel row)
    {
        row.SetNear(true);
        await row.List!.Reading;
    }

    private static string Row(string id, string? after = null, string source = "favorites", string? title = null, string? collection = null, string? group = null, int limit = 20) =>
        Serialize(new { id, title, source, collection_id = collection, group, item_limit = limit, after, own = false, hidden = false, available = true });

    private static string Rows(params string[] rows) => $$"""{"items": [{{string.Join(", ", rows)}}]}""";

    private async Task<HomeViewModel> OpenAsync()
    {
        var home = CreateHome(CreateOnNow());
        await home.ActivateAsync();
        await home.OnNow!.Loading;
        return home;
    }

    private HomeOnNowViewModel CreateOnNow() => new(_live.Library.Session, _live.Api, _live.Feature, _live.Changes, _live.ServerClock, _live.TimeZone, _live.Choices,
        new ChannelOpener(_live.Library.Navigation), Images(), _live.Library.Navigation, _live.Clock, _live.Library.Logs.For<HomeOnNowViewModel>());

    private HomeViewModel CreateHome(HomeOnNowViewModel onNow) => new(_live.Library.Session, new CatalogApi(_live.Library.Silo.Http), Images(), _live.Library.Navigation,
        new ImmediateDispatcher(), _live.Clock, _live.Library.Logs.For<HomeViewModel>(), new ViewerStateChanges(new PlaybackStops()), onNow: onNow);

    private ImageParameterCache Images() => new(new ImagesApi(_live.Library.Silo.Http), _live.Library.Logs.For<ImageParameterCache>());
}
