using System.Net;
using System.Text;
using System.Text.Json;
using Granary.Core;
using Granary.Core.Abstractions;
using Granary.Core.Tmdb;
using Granary.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Granary.Tests.Tmdb;

/// <summary>
/// The calls to TMDB itself, through the client as the app registers it with only its network swapped: what goes out is
/// the key and the person's id, to TMDB's one address, and nothing of a Silo server's sign-in or of this device.
/// </summary>
public sealed class TmdbApiTests
{
    private readonly LogSink _logs = new();

    // The app's own registration, so that a handler added to the client there would show here.
    private ServiceProvider Services(HttpMessageHandler network)
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace));
        services.AddSingleton<IUiDispatcher, ImmediateDispatcher>();
        services.AddSingleton<INavigationService, RecordingNavigation>();
        services.AddSingleton<IConfirmation, FakeConfirmation>();
        services.AddGranaryCore();
        services.AddSingleton(_logs.AsFactory());
        services.AddHttpClient(TmdbApi.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => network);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task APersonsCredits_AreAskedOfTmdbsOneAddress_WithTheKeyAsABearerToken()
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.Credits);
        using var services = Services(network);

        var credits = await services.GetRequiredService<TmdbApi>()
            .GetCombinedCreditsAsync(TmdbFixtures.Token, 1158, "de", TestContext.Current.CancellationToken);

        var request = Assert.Single(network.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(new Uri("https://api.themoviedb.org/3/person/1158/combined_credits?language=de"), request.RequestUri);
        Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
        Assert.Equal(TmdbFixtures.Token, request.Headers.Authorization?.Parameter);
        Assert.Equal(2, credits.Cast?.Count);
        Assert.Equal("Director", credits.Crew?[0]?.Job);
    }

    [Fact]
    public async Task ARequestToTmdb_CarriesNothingOfASiloSignInOrOfThisDevice()
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.Credits);
        using var services = Services(network);

        await services.GetRequiredService<TmdbApi>().GetCombinedCreditsAsync(TmdbFixtures.Token, 1158, null, TestContext.Current.CancellationToken);

        var request = Assert.Single(network.Requests);
        // The key and what is asked for; no device, client, profile or cookie header, and no address but the path.
        Assert.Equal(["Accept", "Authorization"], request.Headers.Select(header => header.Key).Order(StringComparer.Ordinal));
        Assert.Equal("/3/person/1158/combined_credits", request.RequestUri!.PathAndQuery);
        Assert.Null(request.Content);
    }

    [Fact]
    public async Task TheKey_IsInNoAddress_AndNothingOfTheCallIsLogged()
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.InvalidKey, HttpStatusCode.Unauthorized);
        using var services = Services(network);
        var api = services.GetRequiredService<TmdbApi>();

        var error = await Assert.ThrowsAsync<TmdbException>(() => api.ValidateAsync(TmdbFixtures.Token, TestContext.Current.CancellationToken));

        Assert.DoesNotContain(TmdbFixtures.Token, Assert.Single(network.Requests).RequestUri!.AbsoluteUri, StringComparison.Ordinal);
        Assert.DoesNotContain(TmdbFixtures.Token, error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(TmdbFixtures.Token, _logs.All, StringComparison.Ordinal);
        // The client's requests stay out of the log altogether.
        Assert.DoesNotContain("themoviedb", _logs.All, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AskingWhetherTmdbTakesTheKey_AsksItsAuthenticationCall()
    {
        var network = TmdbFixtures.Answering("""{ "success": true, "status_code": 1, "status_message": "Success." }""");
        using var services = Services(network);

        await services.GetRequiredService<TmdbApi>().ValidateAsync(TmdbFixtures.Token, TestContext.Current.CancellationToken);

        Assert.Equal(new Uri("https://api.themoviedb.org/3/authentication"), Assert.Single(network.Requests).RequestUri);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NoContent)]
    public async Task AnyAnswerBut200_IsAFailureThatKeepsOnlyTheStatus(HttpStatusCode status)
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.InvalidKey, status);
        using var services = Services(network);

        var error = await Assert.ThrowsAsync<TmdbException>(() => services.GetRequiredService<TmdbApi>()
            .GetCombinedCreditsAsync(TmdbFixtures.Token, 1158, null, TestContext.Current.CancellationToken));

        Assert.Equal((int)status, error.Status);
        Assert.DoesNotContain("Invalid API key", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARedirect_IsNotFollowed_SoTheKeyReachesNoOtherHost()
    {
        var network = new FakeHttpMessageHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("https://elsewhere.example/3/person/1158/combined_credits");
            return Task.FromResult(response);
        });
        using var services = Services(network);

        var error = await Assert.ThrowsAsync<TmdbException>(() => services.GetRequiredService<TmdbApi>()
            .GetCombinedCreditsAsync(TmdbFixtures.Token, 1158, null, TestContext.Current.CancellationToken));

        Assert.Equal(302, error.Status);
        Assert.Equal("api.themoviedb.org", Assert.Single(network.Requests).RequestUri!.Host);
    }

    [Fact]
    public void TheRegisteredClient_FollowsNoRedirect_KeepsNoCookies_AndIsBounded()
    {
        // The real network handler, as registered: a swapped one (above) cannot show how it is set up.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IUiDispatcher, ImmediateDispatcher>();
        services.AddSingleton<INavigationService, RecordingNavigation>();
        services.AddSingleton<IConfirmation, FakeConfirmation>();
        services.AddGranaryCore();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.Extensions.Http.HttpClientFactoryOptions>>()
            .Get(TmdbApi.HttpClientName);
        var builder = new RecordingHandlerBuilder();
        foreach (var action in options.HttpMessageHandlerBuilderActions)
        {
            action(builder);
        }

        var handler = Assert.IsType<SocketsHttpHandler>(builder.PrimaryHandler);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        // None of the Silo pipeline's handlers (identity, authentication, local route) sits on this client.
        Assert.Empty(builder.AdditionalHandlers);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(TmdbApi.HttpClientName);
        _ = new TmdbApi(client);
        Assert.Equal(TmdbApi.Timeout, client.Timeout);
        Assert.Equal(TmdbApi.MaxResponseBytes, client.MaxResponseContentBufferSize);
        Assert.Null(client.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task AnAnswerLargerThanTheBound_IsNotRead()
    {
        var network = new FakeHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new EndlessContent() }));
        using var services = Services(network);

        await Assert.ThrowsAsync<HttpRequestException>(() => services.GetRequiredService<TmdbApi>()
            .GetCombinedCreditsAsync(TmdbFixtures.Token, 1158, null, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "cast": [ { "id": "949" } ] }""")]
    [InlineData("""{ "cast": { "id": 949 } }""")]
    public async Task AnAnswerThatIsNotTheCredits_IsAJsonFailure(string body)
    {
        using var services = Services(TmdbFixtures.Answering(body));

        await Assert.ThrowsAnyAsync<JsonException>(() => services.GetRequiredService<TmdbApi>()
            .GetCombinedCreditsAsync(TmdbFixtures.Token, 1158, null, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task APersonIdThatIsNoId_IsNotAsked(long id)
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.Credits);
        using var services = Services(network);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => services.GetRequiredService<TmdbApi>()
            .GetCombinedCreditsAsync(TmdbFixtures.Token, id, null, TestContext.Current.CancellationToken));

        Assert.Empty(network.Requests);
    }

    [Theory]
    [InlineData("one.two.three\r\nX-Injected: 1")]
    [InlineData("has space.two.three")]
    [InlineData("")]
    public async Task WhatIsNoToken_IsNeverSent(string token)
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.Credits);
        using var services = Services(network);

        await Assert.ThrowsAsync<ArgumentException>(() => services.GetRequiredService<TmdbApi>()
            .GetCombinedCreditsAsync(token, 1158, null, TestContext.Current.CancellationToken));

        Assert.Empty(network.Requests);
    }

    [Fact]
    public async Task ALanguage_IsEscapedIntoTheQuery()
    {
        var network = TmdbFixtures.Answering(TmdbFixtures.Credits);
        using var services = Services(network);

        await services.GetRequiredService<TmdbApi>().GetCombinedCreditsAsync(TmdbFixtures.Token, 1158, "pt-BR&x=1", TestContext.Current.CancellationToken);

        Assert.Equal("?language=pt-BR%26x%3D1", Assert.Single(network.Requests).RequestUri!.Query);
    }

    // Records what the registration puts on the client, without making a network handler of its own.
    private sealed class RecordingHandlerBuilder : Microsoft.Extensions.Http.HttpMessageHandlerBuilder
    {
        public override string? Name { get; set; }

        public override HttpMessageHandler PrimaryHandler { get; set; } = new HttpClientHandler();

        public override IList<DelegatingHandler> AdditionalHandlers { get; } = [];

        public override HttpMessageHandler Build() => PrimaryHandler;
    }

    // A body without a length that never ends by itself.
    private sealed class EndlessContent : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            byte[] chunk = Encoding.UTF8.GetBytes(new string(' ', 1 << 20));
            for (int written = 0; written <= TmdbApi.MaxResponseBytes + chunk.Length; written += chunk.Length)
            {
                await stream.WriteAsync(chunk);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
