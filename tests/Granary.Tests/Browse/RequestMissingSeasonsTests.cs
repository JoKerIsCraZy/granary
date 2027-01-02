using System.Net;
using System.Text.Json;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Requests;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Detail;
using Granary.Tests.Profiles;
using static Granary.Tests.Browse.ItemDetailFixture;
using static Granary.Tests.Browse.ItemDetailPayloads;

namespace Granary.Tests.Browse;

/// <summary>"Request Seasons" on a series the library has, as the web's SeriesContent.tsx and RequestSeasonsDialog.tsx.</summary>
public sealed class RequestMissingSeasonsTests
{
    private const string StatusPath = "api/v2/requests/status";
    private const string DetailPath = "api/v2/requests/detail/series/96677";
    private const string RequestsPath = "api/v2/requests";
    private const string Offered = """{ "requests_enabled": true, "allowed": true, "missing_seasons_requestable": true }""";

    /// <summary>Season 1 in the library, 2 and 3 aired and missing, 4 announced.</summary>
    private const string Detail = """
        {
          "tmdb_id": 96677, "media_type": "series", "title": "Lupin", "year": 2021, "overview": " ", "poster_path": "/lupin.jpg",
          "seasons": [
            { "season_number": 1, "air_date": "2021-01-08", "episode_count": 5, "availability": "available", "requested": false },
            { "season_number": 2, "air_date": "2021-06-11", "episode_count": 5, "availability": "missing", "requested": false },
            { "season_number": 3, "air_date": "2023-10-05", "episode_count": 7, "availability": "missing", "requested": false },
            { "season_number": 4, "air_date": "2999-01-01", "episode_count": 1, "availability": "missing", "requested": false }
          ],
          "availability": "available", "request": { "requestable": true, "following": false, "requested_by_viewer": false }
        }
        """;

    private const string Created = """{ "id": "r1", "media_type": "series", "tmdb_id": 96677, "title": "Lupin", "status": "pending" }""";

    private readonly ItemDetailFixture _fixture = new();
    private readonly SeasonRequests _chips;

    public RequestMissingSeasonsTests()
    {
        _chips = new SeasonRequests(new CatalogApi(_fixture.Silo.Http), new RequestsApi(_fixture.Silo.Http), _fixture.Session, _fixture.Logs.For<SeasonRequests>());
        _fixture.Series().Season().Get(DetailPath, Ok(Detail));
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, ScriptedSilo.Json(HttpStatusCode.Created, Created));
    }

    private RequestMissingSeasonsViewModel Create()
    {
        var api = new RequestsApi(_fixture.Silo.Http);
        var feature = new RequestsFeature(_fixture.Session, api, _fixture.Clock, _fixture.Logs.For<RequestsFeature>());
        return new RequestMissingSeasonsViewModel(feature, api, _chips, _fixture.Session, _fixture.Clock, _fixture.Logs.For<RequestMissingSeasonsViewModel>());
    }

    private async Task<(ItemDetailViewModel Page, RequestMissingSeasonsViewModel Request)> ShownAsync(string status = Offered, string id = SeriesId)
    {
        _fixture.Get(StatusPath, Ok(status));
        var page = await _fixture.LoadAsync(id);
        var request = Create();
        request.Attach(page);
        await request.Refreshing;
        return (page, request);
    }

    private async Task<(ItemDetailViewModel Page, RequestMissingSeasonsViewModel Request)> OpenedAsync()
    {
        var shown = await ShownAsync();
        Assert.True(shown.Request.Open());
        await shown.Request.Loading;
        return shown;
    }

    [Theory]
    [InlineData(Offered, true)]
    [InlineData("""{ "requests_enabled": false, "allowed": true, "missing_seasons_requestable": true }""", false)]
    [InlineData("""{ "requests_enabled": true, "allowed": false, "missing_seasons_requestable": true }""", false)]
    [InlineData("""{ "requests_enabled": true, "allowed": true, "missing_seasons_requestable": false }""", false)]
    // A server from before it could.
    [InlineData("""{ "requests_enabled": true }""", false)]
    public async Task ASeries_OffersItWhileTheServerCanFetchSingleSeasons(string status, bool offered) =>
        Assert.Equal(offered, (await ShownAsync(status)).Request.IsOffered);

    [Fact]
    public async Task ASeason_AndASeriesWithoutATmdbId_DoNotOfferIt()
    {
        Assert.False((await ShownAsync(id: Season3Id)).Request.IsOffered);
        _fixture.Get(ItemPath(SeriesId), Ok(Series.Replace("\"tmdb_id\": \"96677\"", "\"tmdb_id\": \"\"", StringComparison.Ordinal)));
        Assert.False((await ShownAsync()).Request.IsOffered);
    }

    [Fact]
    public async Task TheDialog_ReadsTheSeasons_AndPicksTheAiredMissingOnes()
    {
        var (held, gate) = Held();
        _fixture.Get(DetailPath, held);
        var (_, request) = await ShownAsync();

        Assert.True(request.Open());

        Assert.True(request.IsLoading);
        Assert.Equal(("Choose the seasons of Lupin to request.", "Request", false), (request.Intro, request.SubmitLabel, request.SubmitCommand.CanExecute(null)));
        gate.SetResult(await Ok(Detail)());
        await request.Loading;
        Assert.False(request.IsLoading);
        Assert.NotNull(request.Picker);
        Assert.Equal([false, true, true, false], request.Picker.Seasons.Select(s => s.IsPicked));
        Assert.Equal(request.Picker.SubmitLabel, request.SubmitLabel);
        Assert.True(request.SubmitCommand.CanExecute(null));
        foreach (var season in request.Picker.Seasons.Where(s => s.IsChoosable))
        {
            season.IsPicked = false;
        }
        Assert.False(request.SubmitCommand.CanExecute(null));
    }

    [Fact]
    public async Task PickedSeasons_AreRequested_AndThePageSaysSo()
    {
        var (page, request) = await OpenedAsync();
        request.Picker!.Seasons[1].IsPicked = false;

        await request.SubmitCommand.ExecuteAsync(null);

        var body = JsonDocument.Parse(Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, RequestsPath)).Body!).RootElement;
        Assert.Equal(("series", 96677L, "Lupin", "/lupin.jpg"), (body.GetProperty("media_type").GetString(), body.GetProperty("tmdb_id").GetInt64(),
            body.GetProperty("title").GetString(), body.GetProperty("poster_path").GetString()));
        Assert.Equal([3], body.GetProperty("seasons").EnumerateArray().Select(s => s.GetInt32()));
        Assert.False(body.TryGetProperty("overview", out _));
        Assert.True(request.IsDone);
        Assert.Equal("Request submitted", page.ActionNotice);
    }

    [Fact]
    public async Task ARequestTheServerRefuses_StaysInTheDialog_AndIsNotSentAgain()
    {
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, ScriptedSilo.Problem(429, "quota_exceeded"));
        var (page, request) = await OpenedAsync();

        await request.SubmitCommand.ExecuteAsync(null);

        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, RequestsPath));
        Assert.Equal(("Failed to submit request", false), (request.Error, request.IsDone));
        Assert.False(page.HasActionNotice);
        Assert.True(request.SubmitCommand.CanExecute(null));
    }

    [Fact]
    public async Task ADialogClosedWhileSending_LeavesTheAnswerToThePage()
    {
        var (held, gate) = Held();
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, held);
        var (page, request) = await OpenedAsync();

        var sending = request.SubmitCommand.ExecuteAsync(null);
        Assert.False(request.SubmitCommand.CanExecute(null));
        request.Close();
        gate.SetResult(await ScriptedSilo.Problem(500, "internal")());
        await sending;

        Assert.Equal("Failed to submit request", page.ActionError);
        Assert.Equal("", request.Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARequestOfTheDialogBefore_LeavesTheNextOneAlone(bool isTaken)
    {
        var (held, gate) = Held();
        _fixture.Silo.On(HttpMethod.Post, RequestsPath, held);
        var (page, request) = await OpenedAsync();
        var sending = request.SubmitCommand.ExecuteAsync(null);
        request.Close();
        Assert.True(request.Open());
        await request.Loading;

        gate.SetResult(await (isTaken ? ScriptedSilo.Json(HttpStatusCode.Created, Created) : ScriptedSilo.Problem(500, "internal"))());
        await sending;

        Assert.Equal((false, ""), (request.IsDone, request.Error));
        Assert.Equal(isTaken ? "" : "Failed to submit request", page.ActionError);
        Assert.Equal(isTaken, page.HasActionNotice);
    }

    [Fact]
    public async Task SeasonsThatCannotBeRead_SaySo_AndAreReadAgainNextTime()
    {
        _fixture.Get(DetailPath, Busy(), Ok(Detail));
        var (_, request) = await ShownAsync();
        Assert.True(request.Open());
        await request.Loading;
        Assert.Equal((true, false, false), (request.HasLoadError, request.IsLoading, request.SubmitCommand.CanExecute(null)));

        request.Close();
        Assert.True(request.Open());
        await request.Loading;
        Assert.Equal((false, true), (request.HasLoadError, request.HasPicker));
    }

    [Fact]
    public async Task AnotherProfileMeanwhile_IsNotAskedFor()
    {
        var (_, request) = await OpenedAsync();
        _fixture.Session.ProfileId = "8";

        await request.SubmitCommand.ExecuteAsync(null);

        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Post, RequestsPath));
        Assert.True(request.IsDone);
    }

    [Fact]
    public async Task APageLeft_ClosesTheDialog_AndOffersNothing()
    {
        var (_, request) = await OpenedAsync();

        request.Detach();

        Assert.Equal((true, false), (request.IsDone, request.IsOffered));
        Assert.False(request.Open());
    }

    [Fact]
    public async Task TheChipsOfMissingEpisodes_AreAskedAboutAgain()
    {
        const string state = "api/v2/catalog/items/" + Season3Id + "/request-state";
        _fixture.Get(state, Ok($$"""{ "state": "requestable", "season_number": 3, "request": {} }"""), Ok("""{ "state": "requested", "season_number": 3, "requested_by_viewer": true }"""));
        var chip = _chips.Of(ScriptedSilo.Server.BaseUri, "7", SeriesId, Season3Id, 3);
        chip.IsShown = true;
        await chip.ReadAsync();
        Assert.Equal(SeasonRequestKind.Requestable, chip.Kind);
        var (_, request) = await OpenedAsync();

        await request.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(SeasonRequestKind.Requested, chip.Kind);
    }
}
