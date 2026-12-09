using Granary.Core.Abstractions;
using Granary.Core.Api.Admin;
using Granary.Core.Api.Profiles;
using Granary.Core.Api.Requests;
using Granary.Core.Auth;
using Granary.Core.People;
using Granary.Core.Tmdb;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Granary.Tests.Fakes;
using Granary.Tests.Tmdb;
using static Granary.Tests.Browse.BrowsePayloads;

namespace Granary.Tests.Browse;

/// <summary>
/// The person page's "More with …" row: the person's titles the library does not have, from a source outside the library.
/// Without a source (no TMDB key) the page asks nothing more of anyone; the server's requests must be on for the profile;
/// the library's own titles are left out; a card opens the title's request page.
/// </summary>
public sealed class PersonMoreTitlesTests
{
    private const string PersonPath = "api/v2/catalog/people/7";
    private const string CatalogPath = "api/v2/catalog";
    private const string StatusPath = "api/v2/requests/status";

    private const string AlPacino = """
        { "id": "7", "name": "Al Pacino", "photo_url": "/api/v2/artwork/people/7.webp?sig=p", "tmdb_id": "1158",
          "bio": "An American actor.", "birth_date": "1940-04-25", "birthplace": "New York City, New York, USA" }
        """;

    private static readonly PersonTitle Heat = new("movie", 949, "Heat") { Year = 1995, PosterPath = "/heat.jpg", Character = "Lt. Vincent Hanna" };
    private static readonly PersonTitle Hunters = new("series", 1399, "Hunters") { Year = 2020, Character = "Meyer Offerman" };
    private static readonly PersonTitle Richard = new("movie", 25047, "Looking for Richard") { Year = 1996, Job = "Director" };
    private static readonly PersonTitle Scarface = new("movie", 111, "Scarface") { Character = "Tony Montana" };

    private readonly BrowseFakeSilo _silo = new();
    private readonly FakeSessionManager _session = BrowseFakeSilo.ReadySession();
    private readonly RecordingNavigation _navigation = new();
    private readonly ManualTimeProvider _time = new();
    private readonly FakePersonTitleSource _source = new() { IsAvailable = true, Titles = [Hunters, Heat, Richard, Scarface] };
    // The library's titles of the person, as the whole unfiltered read (limit 200) gets them.
    private object[] _library = [];

    public PersonMoreTitlesTests()
    {
        _silo.Map(PersonPath, AlPacino);
        _silo.Map(CatalogPath, request => BrowseFakeSilo.Json(IsLibraryRead(request.RequestUri!) ? Page(null, _library) : Page(null, Item("heat-1995"))));
        _silo.Map(StatusPath, """{ "requests_enabled": true }""");
    }

    private static bool IsLibraryRead(Uri uri) => uri.Query.Contains("limit=200", StringComparison.Ordinal);

    private IReadOnlyList<BrowseRequest> LibraryReads => [.. _silo.To(CatalogPath).Where(request => IsLibraryRead(request.Uri))];

    private static object LibraryItem(string id, string type, string title, int? year, string? tmdbId) =>
        new { content_id = id, type, title, status = "matched", genres = Array.Empty<string>(), keywords = Array.Empty<string>(), year, tmdb_id = tmdbId };

    private PersonViewModel Create() => new(_session, _silo.Catalog, new AdminApi(_silo.Http), _silo.Images,
        new AccountPermissions(_session, new ProfilesApi(_silo.Http), _silo.Logs.For<AccountPermissions>()), _navigation,
        new ImmediateDispatcher(), _time, _silo.Logs.For<PersonViewModel>(), _source,
        new RequestsFeature(_session, new RequestsApi(_silo.Http), _time, _silo.Logs.For<RequestsFeature>()));

    // The page's next read after a refresh: waits until the page stands on its timer, moves the clock past it, and waits
    // for the reads the refresh set off, the row's among them. No real time passes.
    private async Task ReadAfterRefreshAsync(PersonViewModel person)
    {
        await _time.WaitForTimerAsync(TestContext.Current.CancellationToken);
        _time.Advance(PersonViewModel.RefreshPollInterval);
        await person.Following;
        await person.LoadingMoreTitles;
    }

    private async Task<PersonViewModel> ShownAsync()
    {
        var person = Create();
        await person.ShowAsync("7", isReturn: false);
        await person.LoadingMoreTitles;
        return person;
    }

    [Fact]
    public async Task TheRow_ShowsThePersonsTitlesTheLibraryLacks_AsTheSourceOrdersThem()
    {
        var person = await ShownAsync();

        Assert.True(person.HasMoreTitles);
        Assert.Equal("More with Al Pacino", person.MoreTitlesHeading);
        Assert.Equal(["Hunters", "Heat", "Looking for Richard", "Scarface"], person.MoreTitles.Select(card => card.Title));
        // The person as the server gave them, TMDB id included.
        Assert.Equal("1158", Assert.Single(_source.Asked).TmdbId);
    }

    [Fact]
    public async Task ACard_SaysTheKindTheYearAndThePart_AndShowsTmdbsPoster()
    {
        var person = await ShownAsync();

        var heat = person.MoreTitles[1];
        Assert.Equal("tmdb:movie:949", heat.Id);
        Assert.Equal(PersonViewModel.MoreTitleCardType, heat.Type);
        Assert.Equal("MOVIE · 1995", heat.Subtitle);
        Assert.Equal("as Lt. Vincent Hanna", heat.Caption);
        Assert.Equal(new Uri("https://image.tmdb.org/t/p/w342/heat.jpg"), heat.ImageUrl);
        Assert.Equal("Heat, Movie · 1995, as Lt. Vincent Hanna", heat.AccessibleName);
        Assert.Equal(("SERIES · 2020", "as Meyer Offerman"), (person.MoreTitles[0].Subtitle, person.MoreTitles[0].Caption));
        // A job stands as the source names it; a title without a year or a poster shows without them.
        Assert.Equal("Director", person.MoreTitles[2].Caption);
        Assert.Equal(("MOVIE", null), (person.MoreTitles[3].Subtitle, person.MoreTitles[3].ImageUrl));
        // Nothing to request from the card itself: it has no offer, and is no request card with actions of its own.
        Assert.All(person.MoreTitles, card => Assert.Null(card.RequestOffer));
        Assert.All(person.MoreTitles, card => Assert.NotEqual(RequestsViewModel.CardType, card.Type));
    }

    [Fact]
    public async Task ACard_OpensTheTitlesRequestPage()
    {
        var person = await ShownAsync();

        person.OpenMoreTitleCommand.Execute(person.MoreTitles[0]);

        Assert.Equal((AppRoute.Title, (object?)new TitleRouteParameter("series", 1399, "Hunters")), Assert.Single(_navigation.Navigations));
    }

    [Fact]
    public async Task TheRow_AsksTheServerOnceForTheLibrarysTitles_NotOncePerCard()
    {
        await ShownAsync();

        var read = Assert.Single(LibraryReads);
        Assert.Equal("person", read.Query("source"));
        Assert.Equal("7", read.Query("person_id"));
        Assert.Null(read.Query("type"));
        Assert.Null(read.Query("poster_width"));
        Assert.DoesNotContain(_silo.Requests, request => request.Uri.AbsolutePath.Contains("requests/detail", StringComparison.Ordinal));
        Assert.Single(_silo.To(StatusPath));
    }

    [Fact]
    public async Task TitlesTheLibraryHas_AreLeftOut_ByTheirTmdbIdAndKind()
    {
        _library =
        [
            LibraryItem("heat-1995", "movie", "Heat", 1995, "949"),
            // A movie with the series' TMDB id is another title: the series stays.
            LibraryItem("other", "movie", "Something else", 2020, "1399"),
        ];

        var person = await ShownAsync();

        Assert.Equal(["Hunters", "Looking for Richard", "Scarface"], person.MoreTitles.Select(card => card.Title));
    }

    [Fact]
    public async Task ALibraryTitleWithoutATmdbId_IsLeftOutByItsNameAndYear()
    {
        _source.Titles = [Heat with { Title = "Heat – Tödliche Spannung", OriginalTitle = "Heat" }, Hunters, Richard, Scarface];
        _library =
        [
            // An older server names no TMDB id on a card.
            LibraryItem("heat-1995", "movie", "HEAT", 1995, null),
            // The same name, but a series and decades apart: not these titles.
            LibraryItem("richard-series", "series", "Looking for Richard", 1996, null),
            LibraryItem("hunters-1958", "series", "Hunters", 1958, null),
            // A year apart, as a festival year against the release's; a title without a year is the same by name.
            LibraryItem("scarface", "movie", "Scarface!", 1984, ""),
        ];

        var person = await ShownAsync();

        Assert.Equal(["Hunters", "Looking for Richard"], person.MoreTitles.Select(card => card.Title));
    }

    [Fact]
    public async Task TheLibrarysTitles_AreReadPageByPage()
    {
        _silo.Map(CatalogPath, request =>
        {
            var uri = request.RequestUri!;
            if (!IsLibraryRead(uri))
            {
                return BrowseFakeSilo.Json(Page(null, Item("heat-1995")));
            }
            return BrowseFakeSilo.Json(uri.Query.Contains("cursor=p2", StringComparison.Ordinal)
                ? Page(null, LibraryItem("hunters", "series", "Hunters", 2020, "1399"))
                : Page("p2", LibraryItem("heat-1995", "movie", "Heat", 1995, "949")));
        });

        var person = await ShownAsync();

        Assert.Equal(2, LibraryReads.Count);
        Assert.Equal(["Looking for Richard", "Scarface"], person.MoreTitles.Select(card => card.Title));
    }

    [Fact]
    public async Task ALibraryThatDoesNotEndWithinTheBound_IsNotReadForever_AndLeavesTheRowOut()
    {
        // What was not read cannot be left out: rather no row than one that may name titles the library has.
        int page = 0;
        _silo.Map(CatalogPath, request => BrowseFakeSilo.Json(IsLibraryRead(request.RequestUri!)
            ? Page("p" + ++page, LibraryItem("t" + page, "movie", "T" + page, 2000, "9" + page))
            : Page(null, Item("heat-1995"))));

        var person = await ShownAsync();

        Assert.Equal(PersonViewModel.MaxLibraryPages, LibraryReads.Count);
        Assert.False(person.HasMoreTitles);
        Assert.True(person.IsReady);

        // Back does not read those pages again.
        person.Pause();
        await person.ShowAsync("7", isReturn: true);
        await person.LoadingMoreTitles;
        Assert.Equal(PersonViewModel.MaxLibraryPages, LibraryReads.Count);
    }

    [Fact]
    public async Task ALibraryThatEndsOnTheLastPageOfTheBound_StillGivesTheRow()
    {
        int page = 0;
        _silo.Map(CatalogPath, request => BrowseFakeSilo.Json(IsLibraryRead(request.RequestUri!)
            ? Page(++page < PersonViewModel.MaxLibraryPages ? "p" + page : null, LibraryItem("t" + page, "movie", "T" + page, 2000, "9" + page))
            : Page(null, Item("heat-1995"))));

        var person = await ShownAsync();

        Assert.Equal(PersonViewModel.MaxLibraryPages, LibraryReads.Count);
        Assert.Equal(4, person.MoreTitles.Count);
    }

    [Fact]
    public async Task WithoutASource_ThePageAsksNothingMore_AndShowsNoRow()
    {
        _source.IsAvailable = false;

        var person = await ShownAsync();

        Assert.False(person.HasMoreTitles);
        Assert.Empty(_source.Asked);
        Assert.Empty(LibraryReads);
        // Not even whether the server takes requests: without a key the page is as it was.
        Assert.Empty(_silo.To(StatusPath));
        Assert.Equal(["heat-1995"], person.Cards.Select(card => card.Id));
    }

    [Theory]
    [InlineData("""{ "requests_enabled": false }""")]
    [InlineData(null)]
    public async Task WhenTheServerTakesNoRequests_TheSourceIsNotAsked(string? status)
    {
        if (status is null)
        {
            _silo.Map(StatusPath, _ => BrowseFakeSilo.Problem(404, "not_found"));
        }
        else
        {
            _silo.Map(StatusPath, status);
        }

        var person = await ShownAsync();

        Assert.False(person.HasMoreTitles);
        Assert.Empty(_source.Asked);
        Assert.Empty(LibraryReads);
    }

    [Fact]
    public async Task ASourceThatGivesNothing_ShowsNoRow_AndTheLibraryIsNotRead()
    {
        _source.Titles = [];

        var person = await ShownAsync();

        Assert.False(person.HasMoreTitles);
        Assert.Empty(LibraryReads);
        Assert.True(person.IsReady);
    }

    [Fact]
    public async Task WhenTheLibrarysTitlesCannotBeRead_NoRowShows_AndThePageStands()
    {
        _silo.Map(CatalogPath, request => IsLibraryRead(request.RequestUri!)
            ? BrowseFakeSilo.Problem(503, "dependency_unavailable")
            : BrowseFakeSilo.Json(Page(null, Item("heat-1995"))));

        var person = await ShownAsync();

        Assert.False(person.HasMoreTitles);
        Assert.True(person.IsReady);
        Assert.Equal(["heat-1995"], person.Cards.Select(card => card.Id));
        Assert.False(person.HasFilmographyError);
    }

    [Fact]
    public async Task WhenEveryTitleIsInTheLibrary_NoRowShows()
    {
        _source.Titles = [Heat];
        _library = [LibraryItem("heat-1995", "movie", "Heat", 1995, "949")];

        var person = await ShownAsync();

        Assert.False(person.HasMoreTitles);
    }

    [Fact]
    public async Task TheFilter_PicksMoviesOrSeries_WithoutAskingAgain()
    {
        var person = await ShownAsync();

        person.Filter = person.Filters[1];
        await person.Loading;
        Assert.Equal(["Heat", "Looking for Richard", "Scarface"], person.MoreTitles.Select(card => card.Title));

        person.Filter = person.Filters[2];
        await person.Loading;
        Assert.Equal(["Hunters"], person.MoreTitles.Select(card => card.Title));

        person.Filter = person.Filters[0];
        await person.Loading;
        Assert.Equal(4, person.MoreTitles.Count);
        Assert.Single(_source.Asked);
        Assert.Single(LibraryReads);
    }

    [Fact]
    public async Task TheRow_ShowsTheBestKnownOnly()
    {
        _source.Titles = [.. Enumerable.Range(1, PersonViewModel.MaxMoreTitles + 15).Select(i => new PersonTitle("movie", i, "T" + i))];

        var person = await ShownAsync();

        Assert.Equal(PersonViewModel.MaxMoreTitles, person.MoreTitles.Count);
        Assert.Equal("T1", person.MoreTitles[0].Title);
    }

    [Fact]
    public async Task Back_KeepsTheRow_WithoutAskingAgain()
    {
        var person = await ShownAsync();

        person.Pause();
        await person.ShowAsync("7", isReturn: true);
        await person.LoadingMoreTitles;

        Assert.Equal(4, person.MoreTitles.Count);
        Assert.Single(_source.Asked);
        Assert.Single(LibraryReads);
    }

    [Fact]
    public async Task BackAfterAKeyWasSaved_ReadsTheRow()
    {
        _source.IsAvailable = false;
        var person = await ShownAsync();
        Assert.False(person.HasMoreTitles);

        // Settings → Title Pages, a token saved, and Back.
        person.Pause();
        _source.IsAvailable = true;
        await person.ShowAsync("7", isReturn: true);
        await person.LoadingMoreTitles;

        Assert.Equal(4, person.MoreTitles.Count);
    }

    [Fact]
    public async Task BackAfterTheKeyWasRemoved_TheRowIsGone_AndNothingIsAsked()
    {
        var person = await ShownAsync();
        Assert.True(person.HasMoreTitles);

        // Settings → Title Pages, Remove, and Back.
        person.Pause();
        _source.IsAvailable = false;
        await person.ShowAsync("7", isReturn: true);
        await person.LoadingMoreTitles;

        Assert.False(person.HasMoreTitles);
        Assert.Single(_source.Asked);
        Assert.Single(LibraryReads);

        // And with a key again, the row is read anew.
        person.Pause();
        _source.IsAvailable = true;
        await person.ShowAsync("7", isReturn: true);
        await person.LoadingMoreTitles;
        Assert.Equal(4, person.MoreTitles.Count);
    }

    [Fact]
    public async Task ATmdbIdThatComesWithARefresh_BringsTheRow()
    {
        // The provider has told little of the person yet, not even their TMDB id: the page refreshes them once, as ever,
        // and the row is read again when the id arrives.
        int reads = 0;
        _silo.Map(PersonPath, _ => BrowseFakeSilo.Json(++reads < 2 ? """{ "id": "7", "name": "Al Pacino" }""" : AlPacino));
        _silo.Map("api/v2/catalog/people/7/refresh", _ => BrowseFakeSilo.Json("""{ "person_id": "7", "status": "queued" }""", System.Net.HttpStatusCode.Accepted));
        _source.Titles = [];
        var person = await ShownAsync();
        Assert.False(person.HasMoreTitles);
        Assert.Null(Assert.Single(_source.Asked).TmdbId);

        _source.Titles = [Heat];
        await ReadAfterRefreshAsync(person);

        Assert.Equal("An American actor.", person.Bio);
        Assert.Equal(["Heat"], person.MoreTitles.Select(card => card.Title));
        Assert.Equal("1158", _source.Asked[^1].TmdbId);
    }

    [Fact]
    public async Task ARefreshThatBringsNoNewTmdbId_DoesNotAskTheSourceAgain()
    {
        int reads = 0;
        _silo.Map(PersonPath, _ => BrowseFakeSilo.Json(++reads < 2
            ? """{ "id": "7", "name": "Al Pacino", "tmdb_id": "1158" }"""
            : AlPacino));
        _silo.Map("api/v2/catalog/people/7/refresh", _ => BrowseFakeSilo.Json("""{ "person_id": "7", "status": "queued" }""", System.Net.HttpStatusCode.Accepted));
        _source.Titles = [];
        var person = await ShownAsync();

        await ReadAfterRefreshAsync(person);

        Assert.Equal("An American actor.", person.Bio);
        Assert.Single(_source.Asked);
    }

    [Fact]
    public async Task TitlesASourceGivesThatNoRequestPageCouldOpen_AreLeftOut()
    {
        // The port's own promise, kept here too: a card must open a movie's or a series' page by a real id.
        _source.Titles = [new PersonTitle("tv", 5, "TMDB's own word"), new PersonTitle("movie", 0, "No id"), new PersonTitle("movie", -3, "A negative id"),
            new PersonTitle("person", 9, "No title at all"), Heat];

        var person = await ShownAsync();

        Assert.Equal(["Heat"], person.MoreTitles.Select(card => card.Title));
    }

    [Fact]
    public async Task LeavingThePageWhileTheRowIsRead_ShowsNothingLate_AndBackReadsItAgain()
    {
        var gate = new TaskCompletionSource();
        _source.Gate = gate.Task;
        var person = Create();
        await person.ShowAsync("7", isReturn: false);

        person.Pause();
        gate.SetResult();
        await person.LoadingMoreTitles;
        Assert.False(person.HasMoreTitles);

        _source.Gate = Task.CompletedTask;
        await person.ShowAsync("7", isReturn: true);
        await person.LoadingMoreTitles;
        Assert.Equal(4, person.MoreTitles.Count);
    }

    [Fact]
    public async Task AnotherPerson_StartsWithoutTheLastOnesRow()
    {
        var person = await ShownAsync();
        _silo.Map("api/v2/catalog/people/8", """{ "id": "8", "name": "Robert De Niro", "bio": "b", "photo_url": "/p.webp", "birth_date": "1943-08-17" }""");
        _source.Titles = [];

        await person.ShowAsync("8", isReturn: false);
        await person.LoadingMoreTitles;

        Assert.False(person.HasMoreTitles);
        Assert.Equal("More with Robert De Niro", person.MoreTitlesHeading);
    }

    [Fact]
    public async Task WithTmdbAsTheSource_TheKeyGoesOnlyToTmdb_AndNothingOfTheServerGoesThere()
    {
        // The real source and key, over scripted networks: TMDB's on one side, the Silo server's on the other.
        var secrets = new InMemorySecretStore();
        secrets.Values[TmdbKey.SecretName] = TmdbFixtures.Token;
        var tmdb = TmdbFixtures.Answering(TmdbFixtures.Credits);
        var source = new TmdbPersonTitles(new TmdbKey(secrets, _silo.Logs.For<TmdbKey>()), new TmdbApi(new HttpClient(tmdb)),
            _silo.Logs.For<TmdbPersonTitles>());
        _library = [LibraryItem("heat-1995", "movie", "Heat", 1995, "949")];
        var person = new PersonViewModel(_session, _silo.Catalog, new AdminApi(_silo.Http), _silo.Images,
            new AccountPermissions(_session, new ProfilesApi(_silo.Http), _silo.Logs.For<AccountPermissions>()), _navigation,
            new ImmediateDispatcher(), _time, _silo.Logs.For<PersonViewModel>(), source,
            new RequestsFeature(_session, new RequestsApi(_silo.Http), _time, _silo.Logs.For<RequestsFeature>()));

        await person.ShowAsync("7", isReturn: false);
        await person.LoadingMoreTitles;

        // Heat is the library's; the series and the film directed are not.
        Assert.Equal(["Hunters", "Looking for Richard"], person.MoreTitles.Select(card => card.Title));
        // TMDB was asked once, for the person by their TMDB id: nothing of the server's address, of the session or of
        // the person's id on the server.
        var asked = Assert.Single(tmdb.Requests);
        Assert.Equal("https://api.themoviedb.org/3/person/1158/combined_credits?language=en-US", asked.RequestUri!.AbsoluteUri);
        Assert.Equal(["Accept", "Authorization"], asked.Headers.Select(header => header.Key).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("silo", asked.Headers.ToString(), StringComparison.OrdinalIgnoreCase);
        // The server was asked what the page asks it, and the key is in none of it: no address, body or header.
        Assert.NotEmpty(LibraryReads);
        Assert.All(_silo.Requests, request =>
        {
            Assert.Equal("silo.test", request.Uri.Host);
            Assert.DoesNotContain(TmdbFixtures.Token, request.Uri.AbsoluteUri, StringComparison.Ordinal);
            Assert.DoesNotContain(TmdbFixtures.Token, request.Body ?? "", StringComparison.Ordinal);
            Assert.DoesNotContain(TmdbFixtures.Token, request.Headers, StringComparison.Ordinal);
            Assert.DoesNotContain("themoviedb", request.Uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase);
        });
        Assert.DoesNotContain(TmdbFixtures.Token, _silo.Logs.All, StringComparison.Ordinal);
    }
}
