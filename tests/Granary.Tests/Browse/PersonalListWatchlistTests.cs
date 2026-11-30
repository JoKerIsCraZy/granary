using System.Net;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Browse;

/// <summary>A title taken off the watchlist leaves the Watchlist page at once, wherever its card was.</summary>
public sealed class PersonalListWatchlistTests
{
    private const string CatalogPath = LibraryHarness.CatalogPath;
    private const string AlienPath = "api/v2/watchlist/movie-alien";

    private const string Saved = """
        {
          "window_cursor": "w1",
          "items": [
            { "content_id": "movie-alien", "type": "movie", "title": "Alien", "year": 1979, "genres": [], "keywords": [], "status": "matched", "user_state": { "in_watchlist": true } },
            { "content_id": "movie-heat", "type": "movie", "title": "Heat", "year": 1995, "genres": [], "keywords": [], "status": "matched", "user_state": { "in_watchlist": true } }
          ],
          "page": { "has_more": false },
          "total": 2,
          "total_exact": true
        }
        """;

    private const string OnlyHeat = """
        {
          "window_cursor": "w1",
          "items": [
            { "content_id": "movie-heat", "type": "movie", "title": "Heat", "year": 1995, "genres": [], "keywords": [], "status": "matched", "user_state": { "in_watchlist": true } }
          ],
          "page": { "has_more": false },
          "total": 1,
          "total_exact": true
        }
        """;

    private readonly LibraryHarness _harness = new();
    private readonly MediaCardActions _actions;

    public PersonalListWatchlistTests()
    {
        _harness.Answer(WatchlistTitlesViewModelTests.StatusPath, """{ "requests_enabled": false }""");
        _harness.Answer(CatalogPath, Saved);
        _actions = new MediaCardActions(new CatalogApi(_harness.Silo.Http), _harness.Session, _harness.Navigation,
            _harness.Logs.For<MediaCardActions>(), _harness.ViewerState);
    }

    private PersonalListViewModel Create() => new(
        _harness.Session,
        new CatalogApi(_harness.Silo.Http),
        new ImageParameterCache(new ImagesApi(_harness.Silo.Http), _harness.Logs.For<ImageParameterCache>()),
        _harness.Navigation,
        WatchlistTitlesViewModelTests.CreateTitles(_harness, _harness.ViewerState),
        _harness.Logs.For<PersonalListViewModel>(),
        _harness.ViewerState,
        new CollectionsApi(_harness.Silo.Http),
        new FakeConfirmation(),
        _actions);

    private async Task<PersonalListViewModel> WatchlistAsync()
    {
        var list = Create();
        await list.ActivateAsync(CatalogSources.Watchlist);
        return list;
    }

    private static List<string> Titles(PersonalListViewModel list) => [.. list.Grid.Cards.Select(c => c.Title)];

    private static Func<Task<HttpResponseMessage>> Held(TaskCompletionSource release, Func<Task<HttpResponseMessage>> answer) => async () =>
    {
        await release.Task;
        return await answer();
    };

    [Fact]
    public async Task ARemovalFromItsCard_TakesTheTitleOffAtOnce()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Silo.On(HttpMethod.Delete, AlienPath, Held(release, ScriptedSilo.NoContent()));
        var list = await WatchlistAsync();

        var removing = _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);

        // Before the server answered.
        Assert.Equal(["Heat"], Titles(list));
        Assert.Equal(1, list.Grid.Total);
        release.SetResult();
        Assert.True(await removing);
        Assert.Equal(["Heat"], Titles(list));
        Assert.False(list.HasRemovalNotice);
    }

    [Fact]
    public async Task ItsOwnRemoval_NeedsNoReload_WhenTheWatchlistShowsAgain()
    {
        _harness.Silo.On(HttpMethod.Delete, AlienPath, ScriptedSilo.NoContent());
        var list = await WatchlistAsync();

        await _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);
        list.Deactivate();
        await list.ActivateAsync(CatalogSources.Watchlist);

        Assert.Single(_harness.Queries(CatalogPath));
        Assert.Equal(["Heat"], Titles(list));
    }

    [Fact]
    public async Task ARemovalFromAnotherRowsCard_WhileTheWatchlistShows_TakesTheTitleOffToo()
    {
        _harness.Silo.On(HttpMethod.Delete, AlienPath, ScriptedSilo.NoContent());
        var list = await WatchlistAsync();
        // The same title's card in another row, read on its own.
        var elsewhere = list.Grid.Cards[0] with { };

        await _actions.ToggleWatchlistAsync(elsewhere);

        Assert.Equal(["Heat"], Titles(list));
        Assert.Single(_harness.Queries(CatalogPath));
    }

    [Fact]
    public async Task AFailedRemoval_BringsTheTitleBack_AndSaysSo()
    {
        _harness.Silo.On(HttpMethod.Delete, AlienPath, ScriptedSilo.Problem(403, "forbidden"));
        var list = await WatchlistAsync();

        Assert.False(await _actions.ToggleWatchlistAsync(list.Grid.Cards[0]));

        Assert.Equal(["Alien", "Heat"], Titles(list));
        Assert.Equal(2, list.Grid.Total);
        Assert.True(list.RemovalFailed);
        Assert.Equal("Failed to update your watchlist", list.RemovalNotice);
        Assert.True(list.ShowsWatchlistNotice);
        Assert.Single(_harness.Queries(CatalogPath));
    }

    [Fact]
    public async Task TheLastTitleTakenOff_LeavesTheWatchlistEmpty_AndAFailureFillsItAgain()
    {
        _harness.Answer(CatalogPath, OnlyHeat);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Silo.On(HttpMethod.Delete, "api/v2/watchlist/movie-heat", Held(release, ScriptedSilo.Problem(403, "forbidden")));
        var list = await WatchlistAsync();

        var removing = _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);
        Assert.True(list.Grid.IsEmpty);

        release.SetResult();
        await removing;
        Assert.True(list.Grid.IsReady);
        Assert.Equal(["Heat"], Titles(list));
    }

    [Fact]
    public async Task OnAnotherList_ACardsWatchlistRemoval_LeavesTheTitle()
    {
        _harness.Silo.On(HttpMethod.Delete, AlienPath, ScriptedSilo.NoContent());
        var list = Create();
        await list.ActivateAsync(CatalogSources.Favorites);

        await _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);

        Assert.Equal(["Alien", "Heat"], Titles(list));
    }

    [Fact]
    public async Task ARemovalStillOnItsWay_WhenTheWatchlistLeft_ReadsTheListOnTheNextVisit()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Silo.On(HttpMethod.Delete, AlienPath, Held(release, ScriptedSilo.Problem(403, "forbidden")));
        var list = await WatchlistAsync();

        var removing = _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);
        list.Deactivate();
        release.SetResult();
        await removing;
        await list.ActivateAsync(CatalogSources.Watchlist);

        Assert.Equal(2, _harness.Queries(CatalogPath).Count);
        Assert.Equal(["Alien", "Heat"], Titles(list));
    }

    [Fact]
    public async Task ARemovalOnTheTitlesPage_ShowsWhenTheWatchlistShowsAgain()
    {
        var list = await WatchlistAsync();
        list.Deactivate();
        _harness.Answer(CatalogPath, OnlyHeat);

        // The title's page takes it off and tells of the change, as ItemDetailViewModel does.
        _harness.ViewerState.Report();
        await list.ActivateAsync(CatalogSources.Watchlist);

        Assert.Equal(["Heat"], Titles(list));
    }

    [Fact]
    public async Task ATitleBackOnTheWatchlist_StaysWhenItsCardChangesSomethingElse()
    {
        _harness.Silo.On(HttpMethod.Delete, AlienPath, ScriptedSilo.NoContent());
        _harness.Silo.On(HttpMethod.Post, "api/v2/watched/movie-alien", ScriptedSilo.NoContent());
        var list = await WatchlistAsync();
        await _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);
        list.Deactivate();

        // The title's page puts it back; the list is read again with it.
        _harness.ViewerState.Report();
        await list.ActivateAsync(CatalogSources.Watchlist);
        Assert.Equal(["Alien", "Heat"], Titles(list));

        await _actions.ToggleWatchedAsync(list.Grid.Cards[0]);

        Assert.Equal(["Alien", "Heat"], Titles(list));
    }

    [Fact]
    public async Task AnotherChangeOfTheTitleAnswered_LeavesTheRemovalToItsOwnAnswer()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Silo.On(HttpMethod.Delete, AlienPath, Held(release, ScriptedSilo.Problem(403, "forbidden")));
        _harness.Silo.On(HttpMethod.Put, "api/v2/favorites/movie-alien", ScriptedSilo.NoContent());
        var list = await WatchlistAsync();
        var alien = list.Grid.Cards[0];

        var removing = _actions.ToggleWatchlistAsync(alien);
        Assert.True(await _actions.ToggleFavoriteAsync(alien));
        Assert.Equal(["Heat"], Titles(list));
        release.SetResult();
        await removing;

        Assert.Equal(["Alien", "Heat"], Titles(list));
        Assert.True(list.RemovalFailed);
    }

    [Fact]
    public async Task AListReadAgainWhileARemovalIsOnItsWay_LosesTheTitleWhenItGoesThrough()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Silo.On(HttpMethod.Delete, AlienPath, Held(release, ScriptedSilo.NoContent()));
        var list = await WatchlistAsync();

        var removing = _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);
        // Another sort reads the list while the server still has the title.
        await list.SetSortCommand.ExecuteAsync(LibrarySortOption.Title);
        Assert.Equal(["Alien", "Heat"], Titles(list));
        release.SetResult();
        await removing;

        Assert.Equal(["Heat"], Titles(list));
    }

    [Fact]
    public async Task AGridStartedOverWhileARemovalIsOnItsWay_LosesTheTitleWhenItGoesThrough()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Silo.On(HttpMethod.Delete, AlienPath, Held(release, ScriptedSilo.NoContent()));
        var list = await WatchlistAsync();

        var removing = _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);
        // The grid reads its listing again by itself (Retry, or a refused cursor), while the server still has the title.
        await list.Grid.RetryCommand.ExecuteAsync(null);
        Assert.Equal(["Alien", "Heat"], Titles(list));
        release.SetResult();
        await removing;

        Assert.Equal(["Heat"], Titles(list));
    }

    [Fact]
    public async Task ARemovalAnsweredBeforeARereadShows_ReadsTheListOnTheNextVisit()
    {
        var removed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Silo.On(HttpMethod.Delete, AlienPath, Held(removed, ScriptedSilo.NoContent()));
        var list = await WatchlistAsync();
        // The next read was made before the removal went through and comes back after it.
        _harness.Answer(CatalogPath, Held(read, ScriptedSilo.Json(HttpStatusCode.OK, Saved)));

        var removing = _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);
        var sorting = list.SetSortCommand.ExecuteAsync(LibrarySortOption.Title);
        removed.SetResult();
        await removing;
        read.SetResult();
        await sorting;
        list.Deactivate();
        _harness.Answer(CatalogPath, OnlyHeat);
        await list.ActivateAsync(CatalogSources.Watchlist);

        Assert.Equal(3, _harness.Queries(CatalogPath).Count);
        Assert.Equal(["Heat"], Titles(list));
    }

    [Fact]
    public async Task AFailureTheServerMayHaveTakenAnyway_ReadsTheListOnTheNextVisit()
    {
        _harness.Silo.On(HttpMethod.Delete, AlienPath, ScriptedSilo.NetworkError());
        var list = await WatchlistAsync();

        await _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);
        list.Deactivate();
        await list.ActivateAsync(CatalogSources.Watchlist);

        Assert.Equal(2, _harness.Queries(CatalogPath).Count);
    }

    [Fact]
    public async Task AnotherChangeMeanwhile_StillReadsTheListAgain()
    {
        _harness.Silo.On(HttpMethod.Delete, AlienPath, ScriptedSilo.NoContent());
        var list = await WatchlistAsync();

        // Another device's change arrives too.
        _harness.ViewerState.Report();
        await _actions.ToggleWatchlistAsync(list.Grid.Cards[0]);
        list.Deactivate();
        await list.ActivateAsync(CatalogSources.Watchlist);

        Assert.Equal(2, _harness.Queries(CatalogPath).Count);
    }
}
