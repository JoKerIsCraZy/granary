using System.Net;
using Granary.Core;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.ViewModels;
using Granary.Player;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using Microsoft.Extensions.DependencyInjection;

namespace Granary.Tests.Browse;

public sealed class LibraryPageApiTests
{
    private readonly ScriptedSilo _silo = new();

    private LibraryPageApi Api => new(_silo.Http);

    [Fact]
    public async Task GetCollections_ReadsGroupsUngroupedAndTheFullList()
    {
        _silo.On(HttpMethod.Get, "api/v2/library/1/collections", ScriptedSilo.Json(HttpStatusCode.OK, LibraryPayloads.Collections));

        var tab = await Api.GetCollectionsAsync(ScriptedSilo.Base, "1", TestContext.Current.CancellationToken);

        Assert.Equal("1", tab.LibraryId);
        var group = Assert.Single(tab.Groups);
        Assert.Equal(LibraryCollectionGroupKinds.UserCollections, group.Kind);
        Assert.Equal("p-owner", Assert.Single(group.Collections).CreatorProfileId);
        Assert.Equal(9999, tab.Ungrouped!.SortOrder);
        Assert.Equal(12, Assert.Single(tab.Ungrouped.Collections).ItemCount);
        Assert.Equal("Oscar Winners", Assert.Single(tab.Collections).Title);
        Assert.Equal(SiloAuth.Profile, Assert.Single(_silo.Sent).Auth);
    }

    [Fact]
    public async Task GetCollections_EscapesTheLibraryId()
    {
        _silo.On(HttpMethod.Get, "api/v2/library/a%2Fb/collections", ScriptedSilo.Json(HttpStatusCode.OK, LibraryPayloads.NoCollections));

        var tab = await Api.GetCollectionsAsync(ScriptedSilo.Base, "a/b", TestContext.Current.CancellationToken);

        Assert.Empty(tab.Groups);
        Assert.Null(tab.Ungrouped);
        Assert.Equal("/silo/api/v2/library/a%2Fb/collections", Assert.Single(_silo.Sent).Uri.AbsolutePath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    public async Task GetCollections_RefusesIdsThatAreNotOne(string id) =>
        await Assert.ThrowsAsync<ArgumentException>(() => Api.GetCollectionsAsync(ScriptedSilo.Base, id, TestContext.Current.CancellationToken));

    [Fact]
    public async Task ShuffleCapability_AllowsOnlyAvailableScopes()
    {
        _silo.On(HttpMethod.Get, "api/v2/shuffles/capabilities", ScriptedSilo.Json(HttpStatusCode.OK, LibraryPayloads.ShuffleAvailable));

        var capability = await Api.GetShuffleCapabilityAsync(ScriptedSilo.Base, "7", TestContext.Current.CancellationToken);

        Assert.True(capability.CanShuffle(LibraryPageApi.LibraryScope));
        Assert.False(capability.CanShuffle("playlist"));
        Assert.False(new LibraryShuffleCapability { State = "available", Allowed = false, ScopeKinds = ["library"] }.CanShuffle("library"));
        Assert.False(new LibraryShuffleCapability { State = "disabled", Allowed = true, ScopeKinds = ["library"] }.CanShuffle("library"));
    }

    [Fact]
    public async Task StartLibraryShuffle_PostsTheLibraryScope()
    {
        _silo.On(HttpMethod.Post, "api/v2/shuffles", ScriptedSilo.Json(HttpStatusCode.Created, LibraryPayloads.Shuffle));

        var shuffle = await Api.StartShuffleAsync(ScriptedSilo.Base, "7", new LibraryShuffleScope("library", "1"), TestContext.Current.CancellationToken);

        Assert.Equal("17", shuffle.Id);
        Assert.Equal("movie:alien-1979", shuffle.Current!.ContentId);
        Assert.Equal("movie", shuffle.Current.Type);
        Assert.Equal("Filme", shuffle.Scope?.Title);
        Assert.Equal("movie:heat-1995", shuffle.Next?.ContentId);
        Assert.Equal("?image_size=large", Assert.Single(_silo.Sent).Uri.Query);
        Assert.Equal("""{"scope":{"kind":"library","id":"1"}}""", Assert.Single(_silo.Sent).Body);
    }

    [Fact]
    public async Task StartLibraryShuffle_NothingPlayable_IsAConflict()
    {
        _silo.On(HttpMethod.Post, "api/v2/shuffles", ScriptedSilo.Problem(409, ProblemCodes.Conflict));

        var error = await Assert.ThrowsAsync<SiloApiException>(() => Api.StartShuffleAsync(ScriptedSilo.Base, "7", new LibraryShuffleScope("library", "1"), TestContext.Current.CancellationToken));

        Assert.Equal(409, error.Status);
    }

    [Fact]
    public async Task ShuffleOperations_PinTheProfile_AndNameThePickTheyActOn()
    {
        const string path = "api/v2/shuffles/a%2Fb";
        var ok = ScriptedSilo.Json(HttpStatusCode.OK, LibraryPayloads.Shuffle);
        _silo.On(HttpMethod.Get, path, ok)
            .On(HttpMethod.Post, path + "/advance", ok)
            .On(HttpMethod.Post, path + "/skip", ok)
            .On(HttpMethod.Delete, path, ScriptedSilo.NoContent());
        var token = TestContext.Current.CancellationToken;

        await Api.GetShuffleAsync(ScriptedSilo.Base, "7", "a/b", token);
        await Api.AdvanceShuffleAsync(ScriptedSilo.Base, "7", "a/b", "playing", token);
        await Api.SkipShuffleItemAsync(ScriptedSilo.Base, "7", "a/b", "offered", token);
        await Api.DeleteShuffleAsync(ScriptedSilo.Base, "7", "a/b", token);

        Assert.All(_silo.Sent, request =>
        {
            Assert.Equal(SiloAuth.Profile, request.Auth);
            Assert.Equal("7", request.AsProfile);
            Assert.Equal(request.Method == HttpMethod.Delete ? "" : "?image_size=large", request.Uri.Query);
        });
        Assert.Equal("""{"from_content_id":"playing"}""", _silo.Sent[1].Body);
        Assert.Equal("""{"next_content_id":"offered"}""", _silo.Sent[2].Body);
        Assert.Null(_silo.Sent[3].Body);
    }

    [Fact]
    public async Task ShuffleDelete_RefusesADotSegmentBeforeSending()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Api.DeleteShuffleAsync(ScriptedSilo.Base, "7", "..", TestContext.Current.CancellationToken));
        Assert.Empty(_silo.Sent);
    }

    [Fact]
    public void AddGranaryCore_RegistersTheLibraryPageAsTransientAndResolvable()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IUiDispatcher, ImmediateDispatcher>();
        services.AddSingleton<INavigationService, RecordingNavigation>();
        services.AddSingleton<IConfirmation, FakeConfirmation>();
        services.AddSingleton<IFileLauncher, RecordingFileLauncher>();
        services.AddSingleton<IDownloadOptionsDialog, FakeDownloadOptionsDialog>();
        services.AddGranaryCore();
        services.AddGranaryPlayer(new MpvEngineOptions { VideoOutput = VideoOutputKind.None });

        // Validation builds every constructor call without creating anything.
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.Equal(ServiceLifetime.Transient, Assert.Single(services, d => d.ServiceType == typeof(LibraryViewModel)).Lifetime);
        Assert.Equal(ServiceLifetime.Transient, Assert.Single(services, d => d.ServiceType == typeof(LibraryPageApi)).Lifetime);
    }
}
