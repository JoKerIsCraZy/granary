using System.Net;
using Granary.Core;
using Granary.Core.Api;
using Granary.Tests.Fakes;

namespace Granary.Tests.Api;

/// <summary>How API requests share connections: a page's reads one, a file one of its own.</summary>
public sealed class SiloHttpConnectionTests
{
    private static readonly Uri Server = new("https://nas.example/");

    private readonly FakeHttpMessageHandler _network = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, "{}");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnApiCall_AsksForHttp2_ButTakesLess()
    {
        await Http().GetAsync(Server, "api/v2/items", SiloAuth.Profile, SiloJsonContext.Default.ApiProblem, Token);

        var request = Assert.Single(_network.Requests);
        Assert.Equal(HttpVersion.Version20, request.Version);
        Assert.Equal(HttpVersionPolicy.RequestVersionOrLower, request.VersionPolicy);
    }

    // On the shared connection, a download's hours of bytes would stand between the app and its next page.
    [Fact]
    public async Task AFile_GetsAConnectionOfItsOwn()
    {
        using var download = await Http().OpenAsAccountProfileAsync(Server, "api/v2/downloads/1/file", "4", "7", null, null, Token);
        using var probe = await Http().OpenAsync(Server, new Uri(Server, "api/v2/probe"), SiloAuth.Profile, "application/octet-stream", Token);

        Assert.All(_network.Requests, request => Assert.Equal(HttpVersion.Version11, request.Version));
    }

    [Fact]
    public void TheApisConnection_OutlivesAMinuteOfReading()
    {
        using var handler = CoreServiceCollectionExtensions.CreateApiHandler();

        Assert.True(handler.PooledConnectionIdleTimeout > TimeSpan.FromMinutes(1));
        Assert.True(handler.PooledConnectionIdleTimeout < handler.PooledConnectionLifetime);
        // One that died silently is found by a ping, not by the next click.
        Assert.True(handler.KeepAlivePingDelay < TimeSpan.FromMinutes(1));
    }

    private SiloHttp Http() => new(new HttpClient(_network, disposeHandler: false));
}
