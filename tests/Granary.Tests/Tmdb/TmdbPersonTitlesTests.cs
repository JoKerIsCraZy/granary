using System.Net;
using System.Text.Json;
using Granary.Core.Api.Catalog;
using Granary.Core.People;
using Granary.Core.Tmdb;
using Granary.Tests.Fakes;

namespace Granary.Tests.Tmdb;

/// <summary>A person's titles from TMDB: asked only with a key, each title once, best known first, and nothing on a failure.</summary>
public sealed class TmdbPersonTitlesTests
{
    private static readonly Person AlPacino = new() { Id = "7", Name = "Al Pacino", TmdbId = "1158" };

    private readonly InMemorySecretStore _secrets = new();
    private readonly LogSink _logs = new();

    private TmdbPersonTitles Create(FakeHttpMessageHandler network, bool withKey = true)
    {
        if (withKey)
        {
            _secrets.Values[TmdbKey.SecretName] = TmdbFixtures.Token;
        }
        return new TmdbPersonTitles(new TmdbKey(_secrets, _logs.For<TmdbKey>()), new TmdbApi(new HttpClient(network)), _logs.For<TmdbPersonTitles>());
    }

    private static TmdbCombinedCredits Read(string json) => TmdbCombinedCredits.Read(System.Text.Encoding.UTF8.GetBytes(json));

    private static string Cast(params string[] credits) => $$"""{ "cast": [ {{string.Join(", ", credits)}} ] }""";

    private static string Movie(long id, string title, double popularity, string extra = "") =>
        $$"""{ "id": {{id}}, "media_type": "movie", "title": "{{title}}", "popularity": {{popularity.ToString(System.Globalization.CultureInfo.InvariantCulture)}}{{(extra.Length > 0 ? ", " + extra : "")}} }""";

    [Fact]
    public async Task WithoutAKey_NothingIsAsked_AndTheSourceIsNotAvailable()
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.Credits);
        var source = Create(network, withKey: false);

        Assert.False(await source.IsAvailableAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await source.ListAsync(AlPacino, TestContext.Current.CancellationToken));

        Assert.Empty(network.Requests);
    }

    [Fact]
    public async Task WithAKey_ThePersonsCreditsAreAskedByTheirTmdbId_InTheAppsLanguage()
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.Credits);
        var source = Create(network);

        Assert.True(await source.IsAvailableAsync(TestContext.Current.CancellationToken));
        var titles = await source.ListAsync(AlPacino, TestContext.Current.CancellationToken);

        Assert.Equal(new Uri("https://api.themoviedb.org/3/person/1158/combined_credits?language=en-US"), Assert.Single(network.Requests).RequestUri);
        // Best known first; TMDB's tv is Silo's series.
        Assert.Equal([("series", 1399L), ("movie", 949L), ("movie", 25047L)], titles.Select(t => (t.MediaType, t.TmdbId)));
        var heat = titles[1];
        Assert.Equal("Heat", heat.Title);
        Assert.Equal(1995, heat.Year);
        Assert.Equal("/heat.jpg", heat.PosterPath);
        Assert.Equal("Lt. Vincent Hanna", heat.Character);
        Assert.Null(heat.Job);
        Assert.Equal((2020, "Meyer Offerman"), (titles[0].Year, titles[0].Character));
        Assert.Equal(("Director", null), (titles[2].Job, titles[2].Character));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nm0000199")]
    [InlineData("-5")]
    [InlineData("0")]
    [InlineData("1158/../../account")]
    [InlineData("1158?append_to_response=images")]
    [InlineData(" 1158")]
    public async Task APersonWithoutATmdbIdOfDigits_IsNotAsked(string? tmdbId)
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.Credits);
        var source = Create(network);

        Assert.Empty(await source.ListAsync(AlPacino with { TmdbId = tmdbId }, TestContext.Current.CancellationToken));

        Assert.Empty(network.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "401")]
    [InlineData(HttpStatusCode.TooManyRequests, "429")]
    [InlineData(HttpStatusCode.BadGateway, "502")]
    public async Task AnAnswerThatIsNotTheCredits_GivesNoTitles_AndTheLogSaysOnlyTheStatus(HttpStatusCode status, string logged)
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.InvalidKey, status);
        var source = Create(network);

        Assert.Empty(await source.ListAsync(AlPacino, TestContext.Current.CancellationToken));

        // Asked once: a busy TMDB is not asked again.
        Assert.Single(network.Requests);
        Assert.Contains(logged, _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain(TmdbFixtures.Token, _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain("Invalid API key", _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoConnection_GivesNoTitles()
    {
        var network = new FakeHttpMessageHandler((_, _) => throw new HttpRequestException(HttpRequestError.NameResolutionError, "no such host"));
        var source = Create(network);

        Assert.Empty(await source.ListAsync(AlPacino, TestContext.Current.CancellationToken));

        Assert.DoesNotContain(TmdbFixtures.Token, _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATmdbThatDoesNotAnswerInTime_GivesNoTitles()
    {
        // As the client's own timeout ends a call: a cancellation the caller did not ask for.
        var network = new FakeHttpMessageHandler((_, _) => throw new TaskCanceledException("The request timed out.", new TimeoutException()));
        var source = Create(network);

        Assert.Empty(await source.ListAsync(AlPacino, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ACancelledRead_IsCancelled_NotAnEmptyAnswer()
    {
        using var cancelled = new CancellationTokenSource();
        var network = new FakeHttpMessageHandler(async (_, token) =>
        {
            await cancelled.CancelAsync();
            token.ThrowIfCancellationRequested();
            return TmdbFixtures.Json(TmdbFixtures.Credits);
        });
        var source = Create(network);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.ListAsync(AlPacino, cancelled.Token));
    }

    [Theory]
    [InlineData("<html>Service unavailable</html>")]
    [InlineData("""{ "cast": "none" }""")]
    public async Task AnAnswerThatCannotBeRead_GivesNoTitles(string body)
    {
        var source = Create(TmdbFixtures.Answering(body));

        Assert.Empty(await source.ListAsync(AlPacino, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ATitlePlayedInAndWorkedOn_ShowsOnce_WithThePartAndTheJob()
    {
        var credits = Read("""
            {
              "cast": [ { "id": 25047, "media_type": "movie", "title": "Looking for Richard", "popularity": 8.2, "character": "Richard III" },
                        { "id": 25047, "media_type": "movie", "title": "Looking for Richard", "popularity": 8.2, "character": "Himself" } ],
              "crew": [ { "id": 25047, "media_type": "movie", "title": "Looking for Richard", "popularity": 8.2, "job": "Director" },
                        { "id": 25047, "media_type": "movie", "title": "Looking for Richard", "popularity": 8.2, "job": "Producer" } ]
            }
            """);

        var title = Assert.Single(TmdbPersonTitles.Merge(credits));

        Assert.Equal(("Richard III", "Director"), (title.Character, title.Job));
    }

    [Fact]
    public void AMovieAndASeriesWithTheSameId_AreTwoTitles()
    {
        var credits = Read("""
            { "cast": [ { "id": 100, "media_type": "movie", "title": "One", "popularity": 2 }, { "id": 100, "media_type": "tv", "name": "Other", "popularity": 1 } ] }
            """);

        Assert.Equal([("movie", "One"), ("series", "Other")], TmdbPersonTitles.Merge(credits).Select(t => (t.MediaType, t.Title)));
    }

    [Fact]
    public void Titles_ComeBestKnownFirst_ThenByVotes_ThenNewest()
    {
        var credits = Read(Cast(
            Movie(1, "Little known", 1.5),
            Movie(2, "Best known", 90.25),
            Movie(3, "Same, fewer votes", 40, "\"vote_count\": 10"),
            Movie(4, "Same, more votes", 40, "\"vote_count\": 900"),
            Movie(5, "No popularity told", 0, "\"release_date\": \"2001-01-01\""),
            Movie(6, "No popularity told, newer", 0, "\"release_date\": \"2019-01-01\"")));

        Assert.Equal([2L, 4, 3, 1, 6, 5], TmdbPersonTitles.Merge(credits).Select(t => t.TmdbId));
    }

    [Fact]
    public void TalkAndNewsShows_AppearancesAsThemselves_ThanksAndAdultTitles_AreLeftOut()
    {
        var credits = Read("""
            {
              "cast": [
                { "id": 1, "media_type": "tv", "name": "A late show", "popularity": 900, "genre_ids": [10767], "character": "Self - Guest" },
                { "id": 2, "media_type": "tv", "name": "The news", "popularity": 800, "genre_ids": [10763, 99] },
                { "id": 3, "media_type": "movie", "title": "A documentary", "popularity": 700, "character": "Self (archive footage)" },
                { "id": 4, "media_type": "movie", "title": "An awards night", "popularity": 600, "character": "Himself" },
                { "id": 5, "media_type": "movie", "title": "Adult", "popularity": 500, "adult": true, "character": "Someone" },
                { "id": 6, "media_type": "movie", "title": "Selfless", "popularity": 5, "character": "Selfridge" },
                { "id": 8, "media_type": "movie", "title": "A talk genre on a film", "popularity": 4, "genre_ids": [10767] }
              ],
              "crew": [ { "id": 7, "media_type": "movie", "title": "Thanked", "popularity": 400, "job": "Thanks" } ]
            }
            """);

        Assert.Equal(["Selfless", "A talk genre on a film"], TmdbPersonTitles.Merge(credits).Select(t => t.Title));
    }

    [Fact]
    public void SomeoneWhoAlsoMadeATitle_KeepsIt_ThoughTheyAppearAsThemselves()
    {
        var credits = Read("""
            {
              "cast": [ { "id": 3, "media_type": "movie", "title": "A documentary", "popularity": 7, "character": "Self" } ],
              "crew": [ { "id": 3, "media_type": "movie", "title": "A documentary", "popularity": 7, "job": "Director" } ]
            }
            """);

        var title = Assert.Single(TmdbPersonTitles.Merge(credits));

        Assert.Equal((null, "Director"), (title.Character, title.Job));
    }

    [Fact]
    public void CreditsThatLackWhatACardNeeds_AreLeftOut_AndTheRestStays()
    {
        var credits = Read("""
            {
              "cast": [
                null,
                { "media_type": "movie", "title": "No id" },
                { "id": -4, "media_type": "movie", "title": "A negative id" },
                { "id": 10, "title": "No media type" },
                { "id": 11, "media_type": "person", "name": "A person" },
                { "id": 12, "media_type": "movie" },
                { "id": 13, "media_type": "movie", "title": "   " },
                { "id": 14, "media_type": "tv", "title": "A series named as a film is named" },
                { "id": 15, "media_type": "movie", "title": "Stays" }
              ]
            }
            """);

        var title = Assert.Single(TmdbPersonTitles.Merge(credits));

        Assert.Equal((15, "Stays", null, null, null), (title.TmdbId, title.Title, title.Year, title.PosterPath, title.Character));
    }

    [Fact]
    public void AnEmptyAnswer_HasNoTitles()
    {
        Assert.Empty(TmdbPersonTitles.Merge(Read("{}")));
        Assert.Empty(TmdbPersonTitles.Merge(Read("""{ "cast": null, "crew": [] }""")));
    }

    [Theory]
    [InlineData("\"poster_path\": \"/../../etc/passwd\"")]
    [InlineData("\"poster_path\": \"https://elsewhere.example/p.jpg\"")]
    [InlineData("\"poster_path\": \"/p.jpg?x=1\"")]
    [InlineData("\"poster_path\": \"//elsewhere.example/p.jpg\"")]
    [InlineData("\"poster_path\": \"/p.exe\"")]
    public void APosterThatIsNoTmdbImageFile_IsDropped(string member)
    {
        var title = Assert.Single(TmdbPersonTitles.Merge(Read(Cast(Movie(1, "Heat", 1, member)))));

        Assert.Null(title.PosterPath);
    }

    [Theory]
    [InlineData("\"release_date\": \"\"", null)]
    [InlineData("\"release_date\": \"soon\"", null)]
    [InlineData("\"release_date\": \"0001-01-01\"", null)]
    [InlineData("\"release_date\": \"99999-01-01\"", null)]
    [InlineData("\"release_date\": \"1972-03-14\"", 1972)]
    [InlineData("\"release_date\": \"2031\"", 2031)]
    public void AYear_IsReadFromADateThatStartsWithOne(string member, int? year)
    {
        var title = Assert.Single(TmdbPersonTitles.Merge(Read(Cast(Movie(1, "Heat", 1, member)))));

        Assert.Equal(year, title.Year);
    }

    [Fact]
    public void LongTexts_AreCut_AndTextsWithControlCharactersAreDropped()
    {
        string longTitle = new string('T', 5000);
        string longPart = new string('P', 5000);
        var credits = Read(Cast(
            Movie(1, longTitle, 2, $"\"character\": \"{longPart}\""),
            Movie(2, "Fine", 1, "\"character\": \"Line\\nbreak\""),
            Movie(3, "Bell\\u0007", 1)));

        var titles = TmdbPersonTitles.Merge(credits);

        Assert.Equal(TmdbPersonTitles.MaxTitleLength, titles[0].Title.Length);
        Assert.Equal(TmdbPersonTitles.MaxRoleLength, titles[0].Character!.Length);
        Assert.Equal(("Fine", null), (titles[1].Title, titles[1].Character));
        Assert.Equal(2, titles.Count);
    }

    [Fact]
    public void MoreCreditsOrTitlesThanTheBounds_AreCut()
    {
        var many = Read(Cast([.. Enumerable.Range(1, TmdbPersonTitles.MaxCredits + 50).Select(i => Movie(i, "T" + i, TmdbPersonTitles.MaxCredits + 50 - i))]));

        var titles = TmdbPersonTitles.Merge(many);

        Assert.Equal(TmdbPersonTitles.MaxTitles, titles.Count);
        Assert.Equal(1, titles[0].TmdbId);
    }

    [Fact]
    public void CreditsBeyondTheBound_AreNotEvenRead()
    {
        // A small answer can name very many credits: they are passed over as they come, not kept and then cut.
        string many = string.Join(", ", Enumerable.Repeat("{}", TmdbPersonTitles.MaxCredits * 3));
        var credits = Read($$"""{ "id": 1, "cast": [ {{many}} ], "crew": [ {{many}}, { "id": 7, "media_type": "movie", "title": "Last" } ], "more": { "cast": [1] } }""");

        Assert.Equal(TmdbPersonTitles.MaxCredits, credits.Cast!.Count);
        Assert.Equal(TmdbPersonTitles.MaxCredits, credits.Crew!.Count);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("7")]
    [InlineData("""{ "cast": [ {} ], "crew": 5 }""")]
    [InlineData("""{ "cast": [ 5 ] }""")]
    [InlineData("""{ "cast": [ {} """)]
    [InlineData("""{ "cast": [ { "id": 1 } ] } trailing""")]
    public void WhatIsNotTheCredits_IsNotRead(string json)
    {
        Assert.ThrowsAny<JsonException>(() => Read(json));
    }

    [Theory]
    [InlineData("\"popularity\": 1e400")]
    [InlineData("\"popularity\": -3")]
    public void APopularityBeyondSense_CountsAsNone(string member)
    {
        var credits = Read(Cast(Movie(1, "Odd", 0).Replace("\"popularity\": 0", member, StringComparison.Ordinal), Movie(2, "Known", 3)));

        Assert.Equal(["Known", "Odd"], TmdbPersonTitles.Merge(credits).Select(t => t.Title));
    }

    [Theory]
    [InlineData("en", "en-US")]
    [InlineData("de", "de")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("zh-Hans", "zh-CN")]
    [InlineData("ar", "ar")]
    [InlineData("x&y=1", null)]
    [InlineData("", null)]
    public void TheAppsLanguage_IsNamedAsTmdbTakesIt(string tag, string? language)
    {
        Assert.Equal(language, TmdbPersonTitles.Language(tag));
    }
}
