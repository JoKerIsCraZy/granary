using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Tests.Profiles;

namespace Granary.Tests.Browse;

public sealed class LibraryShuffleTests
{
    private const string CapabilityPath = "api/v2/shuffles/capabilities";
    private const string ShufflesPath = "api/v2/shuffles";

    private readonly LibraryHarness _harness = new();

    [Fact]
    public async Task Shuffle_PlaysTheServersFirstPickFromTheStartForThisProfile()
    {
        _harness.Silo.On(HttpMethod.Post, ShufflesPath, ScriptedSilo.Json(HttpStatusCode.Created, LibraryPayloads.Shuffle));
        var library = _harness.Create();
        await library.ActivateAsync("1");
        Assert.True(library.Shuffle.IsAvailable);

        await library.Shuffle.StartCommand.ExecuteAsync(null);

        var sent = Assert.Single(_harness.Silo.SentTo(HttpMethod.Post, ShufflesPath));
        Assert.Equal("""{"scope":{"kind":"library","id":"1"}}""", sent.Body);
        Assert.Equal(SiloAuth.Profile, sent.Auth);
        Assert.Equal("7", sent.AsProfile);
        var (route, parameter) = Assert.Single(_harness.Navigation.Navigations);
        Assert.Equal(AppRoute.Player, route);
        var request = Assert.IsType<PlayRequest>(parameter);
        Assert.Equal("movie:alien-1979", request.ContentId);
        Assert.True(request.FromBeginning);
        Assert.Equal("srv1", request.OnlyForServer);
        Assert.Equal("7", request.OnlyForProfile);
        Assert.Equal("17", request.Shuffle?.Id);
        Assert.Equal("Heat", request.Shuffle?.Next?.Title);
        Assert.False(library.HasShuffleMessage);
    }

    [Fact]
    public async Task ServerThatCannotShuffle_HidesShuffle()
    {
        _harness.Answer(CapabilityPath, LibraryPayloads.ShuffleNotConfigured);
        var library = _harness.Create();

        await library.ActivateAsync("1");

        Assert.False(library.Shuffle.IsAvailable);
    }

    [Fact]
    public async Task AudiobookLibrary_HasNoShuffle()
    {
        _harness.Answer("api/v2/library/3/sections", LibraryPayloads.Sections);
        _harness.Answer("api/v2/library/3/sections/recently_added/items", LibraryPayloads.RecentlyAddedItems);
        var library = _harness.Create();

        await library.ActivateAsync("3");

        Assert.Equal("LIBRARY / HÖRBÜCHER", library.Breadcrumb);
        Assert.False(library.Shuffle.IsAvailable);
        Assert.Equal(0, _harness.Count(CapabilityPath));
    }

    [Fact]
    public async Task Capability_IsAskedOncePerServerAndProfile()
    {
        _harness.Answer("api/v2/library/2/sections", LibraryPayloads.Sections);
        _harness.Answer("api/v2/library/2/sections/recently_added/items", LibraryPayloads.RecentlyAddedItems);
        var library = _harness.Create();

        await library.ActivateAsync("1");
        await library.ActivateAsync("2");

        Assert.True(library.Shuffle.IsAvailable);
        Assert.Equal(1, _harness.Count(CapabilityPath));
    }

    [Fact]
    public async Task FailedCapability_HidesShuffleAndAsksAgainNextTime()
    {
        _harness.Answer(CapabilityPath, ScriptedSilo.NetworkError(), ScriptedSilo.Json(HttpStatusCode.OK, LibraryPayloads.ShuffleAvailable));
        _harness.Answer("api/v2/library/2/sections", LibraryPayloads.Sections);
        _harness.Answer("api/v2/library/2/sections/recently_added/items", LibraryPayloads.RecentlyAddedItems);
        var library = _harness.Create();

        await library.ActivateAsync("1");
        Assert.False(library.Shuffle.IsAvailable);
        await library.ActivateAsync("2");

        Assert.True(library.Shuffle.IsAvailable);
        Assert.Equal(LibraryLoadState.Ready, library.State);
    }

    [Fact]
    public async Task NothingPlayable_SaysSoAndStays()
    {
        _harness.Silo.On(HttpMethod.Post, ShufflesPath, ScriptedSilo.Problem(409, ProblemCodes.Conflict));
        var library = _harness.Create();
        await library.ActivateAsync("1");
        int navigations = _harness.Navigation.Navigations.Count;

        await library.Shuffle.StartCommand.ExecuteAsync(null);

        Assert.Equal(ShuffleAction.NothingPlayable, library.ShuffleMessage);
        Assert.True(library.HasShuffleMessage);
        Assert.Equal(navigations, _harness.Navigation.Navigations.Count);

        library.HasShuffleMessage = false;

        Assert.Equal("", library.ShuffleMessage);
    }

    [Fact]
    public async Task FailedShuffle_IsWordedWithoutTheExceptionText()
    {
        _harness.Silo.On(HttpMethod.Post, ShufflesPath, ScriptedSilo.NetworkError());
        var library = _harness.Create();
        await library.ActivateAsync("1");

        await library.Shuffle.StartCommand.ExecuteAsync(null);

        Assert.Equal(ShuffleAction.StartFailed, library.ShuffleMessage);
    }

    [Fact]
    public async Task ShuffleAnsweredAfterLeaving_DoesNotNavigate()
    {
        var release = new TaskCompletionSource();
        _harness.Silo.On(HttpMethod.Post, ShufflesPath, async () =>
        {
            await release.Task;
            return await ScriptedSilo.Json(HttpStatusCode.Created, LibraryPayloads.Shuffle)();
        });
        var library = _harness.Create();
        await library.ActivateAsync("1");
        int navigations = _harness.Navigation.Navigations.Count;

        var shuffle = library.Shuffle.StartCommand.ExecuteAsync(null);
        library.Deactivate();
        // Coming straight back to the same cached page must not revive the abandoned start.
        await library.ActivateAsync("1");
        release.SetResult();
        await shuffle;

        Assert.Equal(navigations, _harness.Navigation.Navigations.Count);
    }

    [Fact]
    public async Task AProfileSwitch_DropsALateShuffleEvenBeforeTheShellLeaves()
    {
        var release = new TaskCompletionSource();
        _harness.Silo.On(HttpMethod.Post, ShufflesPath, LibraryHarness.Held(release, LibraryPayloads.Shuffle));
        var library = _harness.Create();
        await library.ActivateAsync("1");

        var start = library.Shuffle.StartCommand.ExecuteAsync(null);
        _harness.Session.ProfileId = "8";
        release.SetResult();
        await start;

        Assert.Empty(_harness.Navigation.Navigations);
        Assert.False(library.HasShuffleMessage);
    }

    [Fact]
    public async Task TheSameIdInBothKindsOfCollection_PlaysTheOneThatOpened()
    {
        _harness.Answer("api/v2/library/1/collections", LibraryPayloads.Collections.Replace("u1", "c1", StringComparison.Ordinal));
        _harness.Silo.On(HttpMethod.Post, ShufflesPath, ScriptedSilo.Json(HttpStatusCode.Created, LibraryPayloads.Shuffle));
        var library = _harness.Create();
        await library.ActivateAsync("1");
        await library.SelectTabCommand.ExecuteAsync(LibraryTab.Collections);
        await library.Collections.OpenCommand.ExecuteAsync(library.Collections.Shelves[0].Cards[0]);

        await library.Shuffle.StartCommand.ExecuteAsync(null);

        Assert.StartsWith("source=user_collection&collection_id=c1&", Assert.Single(_harness.Queries(LibraryHarness.CatalogPath)), StringComparison.Ordinal);
        Assert.Equal("""{"scope":{"kind":"user_collection","id":"c1"}}""", Assert.Single(_harness.Silo.SentTo(HttpMethod.Post, ShufflesPath)).Body);
    }

    [Theory]
    [InlineData(0, "user_collection", "u1")]
    [InlineData(1, "library_collection", "c1")]
    public async Task AnOpenCollection_SendsItsOwnScope_AndClosingRestoresTheLibrary(int shelf, string kind, string id)
    {
        _harness.Silo.On(HttpMethod.Post, ShufflesPath, ScriptedSilo.Json(HttpStatusCode.Created, LibraryPayloads.Shuffle));
        var library = _harness.Create();
        await library.ActivateAsync("1");
        await library.SelectTabCommand.ExecuteAsync(LibraryTab.Collections);
        await library.Collections.OpenCommand.ExecuteAsync(library.Collections.Shelves[shelf].Cards[0]);

        await library.Shuffle.StartCommand.ExecuteAsync(null);
        library.Collections.CloseCommand.Execute(null);
        await library.Shuffle.StartCommand.ExecuteAsync(null);

        var posts = _harness.Silo.SentTo(HttpMethod.Post, ShufflesPath);
        Assert.Equal($$$"""{"scope":{"kind":"{{{kind}}}","id":"{{{id}}}"}}""", posts[0].Body);
        Assert.Equal("""{"scope":{"kind":"library","id":"1"}}""", posts[1].Body);
    }
}
