using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Playback;
using Granary.Tests.Profiles;
using static Granary.Tests.Browse.ItemDetailFixture;
using static Granary.Tests.Browse.ItemDetailPayloads;

namespace Granary.Tests.Browse;

/// <summary>The other ways to begin a shuffle: More on a series or season, and a collection's own page.</summary>
public sealed class ShuffleEntryTests
{
    private readonly LibraryHarness _harness = new();

    private ItemDetailFixture Detail() => new(_harness.Silo, _harness.Session) { Shuffles = new LibraryPageApi(_harness.Silo.Http) };

    [Theory]
    [InlineData(SeriesId, "series")]
    [InlineData(Season3Id, "season")]
    public async Task More_PlaysTheSeriesOrSeason(string id, string kind)
    {
        _harness.Silo.On(HttpMethod.Post, "api/v2/shuffles", ScriptedSilo.Json(HttpStatusCode.Created, LibraryPayloads.Shuffle));
        var fixture = Detail().Series().Season();
        var page = await fixture.LoadAsync(id);

        Assert.True(page.Shuffle.IsAvailable);
        Assert.True(page.ShowsMoreMenu);
        await page.Shuffle.StartCommand.ExecuteAsync(null);

        AssertScope(kind, id);
        Assert.Equal(AppRoute.Player, Assert.Single(fixture.Navigation.Navigations).Route);
    }

    [Fact]
    public async Task ASeasonNeedsTwoEpisodesWithReadableFiles()
    {
        var episodes = SeasonEpisodes.Replace("\"file_id\": \"902\"", "\"file_id\": \"902\", \"unreadable\": true", StringComparison.Ordinal);
        var page = await Detail().Season().Get(SeasonItemEpisodesPath(Season3Id), Ok(episodes)).LoadAsync(Season3Id);

        Assert.False(page.Shuffle.IsAvailable);
        Assert.False(page.Shuffle.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheOfferedKindsAndTheTitleBothMatter()
    {
        _harness.Answer("api/v2/shuffles/capabilities", """{"state":"available","allowed":true,"scope_kinds":["season"]}""");
        var fixture = Detail().Series().Movie().Season();
        var page = await fixture.LoadAsync(SeriesId);
        Assert.False(page.Shuffle.IsAvailable);
        await page.LoadCommand.ExecuteAsync(Season3Id);
        Assert.True(page.Shuffle.IsAvailable);
        await page.LoadCommand.ExecuteAsync(MovieId);
        Assert.False(page.Shuffle.IsAvailable);
    }

    [Theory]
    [InlineData(CatalogSources.LibraryCollection)]
    [InlineData(CatalogSources.UserCollection)]
    public async Task TheCollectionsOwnPage_PlaysTheCollectionThenDropsTheActionOnOtherLists(string kind)
    {
        _harness.Silo.On(HttpMethod.Post, "api/v2/shuffles", ScriptedSilo.Json(HttpStatusCode.Created, LibraryPayloads.Shuffle));
        _harness.Answer("api/v2/collections/19", ScriptedSilo.Problem(404, "not_found"));
        _harness.Answer("api/v2/collections/server", """{ "libraries": [] }""");
        var page = WatchlistTitlesViewModelTests.CreateList(_harness, _harness.ViewerState);
        await page.ShowCollectionAsync(new CollectionRouteParameter(kind, "19", "Rainy days"));

        Assert.True(page.Shuffle.IsAvailable);
        await page.Shuffle.StartCommand.ExecuteAsync(null);

        AssertScope(kind, "19");
        Assert.IsType<PlayRequest>(Assert.Single(_harness.Navigation.Navigations).Parameter);
        await page.ActivateAsync(CatalogSources.Favorites);
        Assert.False(page.Shuffle.IsAvailable);
    }

    [Fact]
    public async Task LeavingADetailDuringAStart_DropsTheAnswer()
    {
        var release = new TaskCompletionSource();
        _harness.Silo.On(HttpMethod.Post, "api/v2/shuffles", LibraryHarness.Held(release, LibraryPayloads.Shuffle));
        var fixture = Detail().Series();
        var page = await fixture.LoadAsync(SeriesId);
        var start = page.Shuffle.StartCommand.ExecuteAsync(null);

        page.Deactivate();
        release.SetResult();
        await start;

        Assert.Empty(fixture.Navigation.Navigations);
    }

    [Fact]
    public async Task StartingPlaybackOverTheSamePage_CancelsALateShuffle()
    {
        var release = new TaskCompletionSource();
        _harness.Silo.On(HttpMethod.Post, "api/v2/shuffles", LibraryHarness.Held(release, LibraryPayloads.Shuffle));
        var fixture = Detail().Series();
        var page = await fixture.LoadAsync(SeriesId);
        var start = page.Shuffle.StartCommand.ExecuteAsync(null);

        page.PlayCommand.Execute(null);
        release.SetResult();
        await start;

        var request = Assert.IsType<PlayRequest>(Assert.Single(fixture.Navigation.Navigations).Parameter);
        Assert.Null(request.Shuffle);
    }

    private void AssertScope(string kind, string id)
    {
        var sent = Assert.Single(_harness.Silo.SentTo(HttpMethod.Post, "api/v2/shuffles"));
        Assert.Equal($$$"""{"scope":{"kind":"{{{kind}}}","id":"{{{id}}}"}}""", sent.Body);
        Assert.Equal("7", sent.AsProfile);
    }
}
