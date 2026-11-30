using System.Net;
using Granary.Core.Api;
using Granary.Core.Api.Accounts;
using Granary.Core.Api.Auth;
using Granary.Core.Api.Discovery;
using Granary.Core.Auth.External;
using Granary.Core.Servers;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Auth;

/// <summary>
/// A provider sign-in in the browser against a scripted server behind a path prefix (<see cref="ScriptedSilo"/>): what opens,
/// which redirects count, and that a code is redeemed only for the flow, the origin and the server it was started for.
/// </summary>
public sealed class ExternalSignInFlowTests
{
    private const string Origin = "https://nas.example";
    private const string ServerId = "server-srv1";
    private const string Tokens = """{"access_token":"access-9","refresh_token":"refresh-9","expires_in":28800,"next":"/","user":{"id":"4","username":"sam","email":"","role":"user","permissions":[],"download_allowed":true,"password_change_required":false}}""";

    private static readonly AuthProvider Provider = new("oidc", "Authentik", "oauth", true, null)
    {
        InstallationId = "3",
        NativeStartPath = "/api/v2/auth/oauth/3/native/start",
    };

    private readonly ScriptedSilo _silo = new();
    private readonly FakeSessionManager _session = new();
    private readonly FakeSignInBrowser _browser = new();
    private readonly FakeSignInCallbacks _callbacks = new();
    private readonly ManualTimeProvider _time = new();
    private readonly LogSink _logs = new();
    private readonly InMemoryServerRegistry _registry = new();

    public ExternalSignInFlowTests()
    {
        _silo.On(HttpMethod.Get, "api/v2/system/identity", ScriptedSilo.Json(HttpStatusCode.OK, $$"""{"server_id":"{{ServerId}}"}"""));
        _silo.On(HttpMethod.Post, "api/v2/auth/oauth/complete", ScriptedSilo.Json(HttpStatusCode.OK, Tokens));
        _registry.Add(ScriptedSilo.Server);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ExternalSignInFlow Flow(SiloHttp? http = null, Core.Auth.ISessionManager? session = null, IServerRegistry? registry = null) =>
        new(new AuthApi(http ?? _silo.Http), new SystemApi(http ?? _silo.Http), session ?? _session, registry ?? _registry, _browser, _callbacks,
            _time, _logs.For<ExternalSignInFlow>());

    private async Task<(ExternalSignInFlow Flow, BrowserSignIn Arrived)> ArrivedAsync()
    {
        var flow = Flow();
        var waiting = flow.WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync()));
        return (flow, await waiting);
    }

    private static string Redirect(string state, string? code = "the-code", string server = ServerId, string? iss = Origin, string? error = null,
        bool link = false) =>
        "org.siloserver.silo:/auth/callback?" + string.Join('&', new[]
        {
            code is null ? null : "code=" + code,
            "state=" + state,
            "server=" + server,
            iss is null ? null : "iss=" + Uri.EscapeDataString(iss),
            error is null ? null : "error=" + error,
            link ? "link=1" : null,
        }.Where(p => p is not null));

    private IReadOnlyList<SentRequest> Completions => _silo.SentTo(HttpMethod.Post, "api/v2/auth/oauth/complete");

    [Fact]
    public async Task TheStart_OpensOnTheSavedBase_WithAChallengeAndNoVerifier()
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        string state = await _browser.StateAsync();
        var opened = await _browser.FirstOpened;
        _callbacks.Deliver(Redirect(state));
        var arrived = await waiting;

        Assert.StartsWith("https://nas.example/silo/api/v2/auth/oauth/3/native/start?code_challenge=", opened.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("&code_challenge_method=S256&app_state=", opened.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(state, Assert.Single(_callbacks.Listened));
        Assert.DoesNotContain(arrived.Verifier, opened.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("code_challenge=" + NativeSignInPkce.Challenge(arrived.Verifier), opened.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(1, _browser.Returns);
        Assert.True(_callbacks.Disposed);
        Assert.True(Assert.Single(_silo.SentTo(HttpMethod.Get, "api/v2/system/identity")).SavedAddressOnly);
    }

    [Fact]
    public async Task ASuccessfulRedirect_IsRedeemedAtTheSavedAddress_AndSignsIn()
    {
        var flow = Flow();
        var waiting = flow.WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync()));
        var arrived = await waiting;

        await flow.CompleteAsync(arrived, Token);

        var completion = Assert.Single(Completions);
        Assert.Equal("https://nas.example/silo/api/v2/auth/oauth/complete", completion.Uri.AbsoluteUri);
        Assert.True(completion.SavedAddressOnly);
        Assert.Equal(SiloAuth.Anonymous, completion.Auth);
        Assert.Equal($$"""{"code":"the-code","code_verifier":"{{arrived.Verifier}}"}""", completion.Body);
        Assert.Equal($"tokens:{ScriptedSilo.Server.Id}:sam", Assert.Single(_session.Calls));
        Assert.DoesNotContain("the-code", _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain(arrived.Verifier, _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain(arrived.Verifier, arrived.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARedirectOfAnotherFlow_IsIgnored_AndTheFlowKeepsWaiting()
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        string state = await _browser.StateAsync();

        _callbacks.Deliver(Redirect("someone-elses-state", code: "stolen"));
        _callbacks.Deliver("org.siloserver.silo:/auth/other?state=" + state);
        _callbacks.Deliver(Redirect(state));
        var arrived = await waiting;

        Assert.Equal("the-code", arrived.Code);
        Assert.Empty(Completions);
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("http://nas.example")]
    [InlineData("https://nas.example:8443")]
    [InlineData("https://nas.example/silo")]
    [InlineData(null)]
    public async Task ARedirectFromAnotherOrigin_DropsTheCode(string? iss)
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync(), iss: iss));

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => waiting);

        Assert.Equal(ExternalSignInReasons.DifferentServer, refused.Reason);
        Assert.Equal("This sign-in came back from a different server. Nothing was signed in.", refused.Message);
        Assert.Empty(Completions);
        Assert.Empty(_session.Calls);
    }

    [Theory]
    [InlineData("HTTPS://NAS.EXAMPLE")]
    [InlineData("https://nas.example:443")]
    [InlineData("https://nas.example/")]
    public async Task TheSavedOrigin_WrittenAnotherWay_StillCounts(string iss)
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync(), iss: iss));

        Assert.Equal("the-code", (await waiting).Code);
    }

    [Fact]
    public async Task AnIPv6Address_ComparesInTheBrowsersForm()
    {
        var server = ScriptedSilo.Entry("v6", new Uri("http://[fd00:0:0:0:0:0:0:5]:8096")) with { ServerId = "server-v6" };
        _registry.Add(server);
        _silo.On(HttpMethod.Get, ScriptedSilo.Url("api/v2/system/identity", server.BaseUri),
            ScriptedSilo.Json(HttpStatusCode.OK, """{"server_id":"server-v6"}"""));
        var waiting = Flow().WaitForBrowserAsync(server, Provider, Token);
        string state = await _browser.StateAsync();
        Assert.StartsWith("http://[fd00::5]:8096/api/v2/auth/oauth/3/native/start?", (await _browser.FirstOpened).AbsoluteUri, StringComparison.Ordinal);

        _callbacks.Deliver(Redirect(state, server: "server-v6", iss: "http://[fd00::5]:8096"));

        Assert.Equal("the-code", (await waiting).Code);
    }

    [Fact]
    public async Task ARedirectNamingAnotherServer_DropsTheCode()
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync(), server: "server-elsewhere"));

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => waiting);

        Assert.Equal(ExternalSignInReasons.DifferentServer, refused.Reason);
        Assert.Empty(Completions);
    }

    [Theory]
    [InlineData("not_permitted", "Your account at the sign-in provider isn't allowed to use this server.")]
    [InlineData("account_required", "You don't have an account on this server yet. Ask an admin to add you.")]
    [InlineData("email_in_use", "An account with this email already exists. Ask an admin to connect it to the sign-in provider.")]
    [InlineData("provider_unavailable", "The sign-in provider can't be reached right now. Try again later.")]
    [InlineData("session_expired", "The sign-in took too long. Try again.")]
    [InlineData("state_invalid", "The sign-in didn't finish in the browser. Try again.")]
    [InlineData("something_new", "Sign-in with the provider failed. Try again.")]
    public async Task TheServersError_IsWordedAsTheWebAndTheAppsWordIt(string error, string text)
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync(), code: null, error: error));

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => waiting);

        Assert.Equal(text, refused.Message);
        Assert.Empty(Completions);
    }

    [Fact]
    public async Task AnUnknownError_IsLoggedAsUnknown_NotAsWritten()
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync(), code: null, error: "forged%0Aline"));

        await Assert.ThrowsAsync<ExternalSignInException>(() => waiting);

        Assert.DoesNotContain("forged", _logs.All, StringComparison.Ordinal);
        Assert.Contains("failed: unknown", _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnErrorFromAnotherOrigin_IsNotBelieved()
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync(), code: null, error: "not_permitted", iss: "https://evil.example"));

        Assert.Equal(ExternalSignInReasons.DifferentServer, (await Assert.ThrowsAsync<ExternalSignInException>(() => waiting)).Reason);
    }

    [Fact]
    public async Task ALinkingCode_DoesNotSignIn()
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync(), link: true));

        Assert.Equal(ExternalSignInReasons.LoginFailed, (await Assert.ThrowsAsync<ExternalSignInException>(() => waiting)).Reason);
    }

    [Fact]
    public async Task ARedirectThatNeverComes_EndsTheFlowAfterTenMinutes()
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        await _browser.StateAsync();
        await _time.WaitForTimerAsync(Token);

        _time.Advance(NativeSignIn.Lifetime);

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => waiting);
        Assert.Equal(ExternalSignInReasons.SessionExpired, refused.Reason);
        Assert.True(_callbacks.Disposed);
    }

    [Fact]
    public async Task Cancelling_StopsWaiting_AndRedeemsNothing()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, cancel.Token);
        await _browser.StateAsync();

        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.True(_callbacks.Disposed);
        Assert.Empty(Completions);
    }

    [Theory]
    [InlineData(SignInBrowserOpening.Failed, ExternalSignInReasons.BrowserUnavailable)]
    [InlineData(SignInBrowserOpening.SchemeTaken, ExternalSignInReasons.SchemeTaken)]
    public async Task ABrowserThatDoesNotOpen_SaysWhy(SignInBrowserOpening answer, string reason)
    {
        _browser.Answer = answer;

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token));

        Assert.Equal(reason, refused.Reason);
        Assert.True(_callbacks.Disposed);
    }

    [Fact]
    public async Task AProviderWithoutAUsableStart_OpensNothing()
    {
        var provider = Provider with { NativeStartPath = "https://evil.example/api/v2/auth/oauth/3/native/start" };

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => Flow().WaitForBrowserAsync(ScriptedSilo.Server, provider, Token));

        Assert.Equal(ExternalSignInReasons.InvalidStartUrl, refused.Reason);
        Assert.Empty(_browser.Opened);
    }

    [Fact]
    public async Task AnAddressThatAnswersAsAnotherServer_StartsNothing()
    {
        _silo.On(HttpMethod.Get, "api/v2/system/identity", ScriptedSilo.Json(HttpStatusCode.OK, """{"server_id":"server-other"}"""));

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token));

        Assert.Equal(ExternalSignInReasons.ServerIdentityUnavailable, refused.Reason);
        Assert.Empty(_browser.Opened);
    }

    [Fact]
    public async Task AServerSavedWithoutAnId_IsCheckedAgainstWhatItAnswersNow()
    {
        var server = ScriptedSilo.Server with { ServerId = null };
        var waiting = Flow().WaitForBrowserAsync(server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync()));

        Assert.Equal("the-code", (await waiting).Code);
    }

    [Fact]
    public async Task NoIdAtAll_StartsNothing()
    {
        _silo.On(HttpMethod.Get, "api/v2/system/identity", ScriptedSilo.NetworkError());

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() =>
            Flow().WaitForBrowserAsync(ScriptedSilo.Server with { ServerId = null }, Provider, Token));

        Assert.Equal(ExternalSignInReasons.ServerIdentityUnavailable, refused.Reason);
        Assert.Empty(_browser.Opened);
    }

    [Fact]
    public async Task AnIdentityReadThatFails_StartsNothing_EvenWithASavedId()
    {
        _silo.On(HttpMethod.Get, "api/v2/system/identity", ScriptedSilo.NetworkError());

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token));

        Assert.Equal(ExternalSignInReasons.ServerIdentityUnavailable, refused.Reason);
        Assert.Equal("Couldn't confirm which server this is. Check the connection and try again.", refused.Message);
        Assert.Empty(_browser.Opened);
        Assert.Empty(_callbacks.Listened);
    }

    [Fact]
    public async Task AnAnswerWithoutAnId_StartsNothing_EvenWithASavedId()
    {
        _silo.On(HttpMethod.Get, "api/v2/system/identity", ScriptedSilo.Json(HttpStatusCode.OK, """{"server_id":""}"""));

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token));

        Assert.Equal(ExternalSignInReasons.ServerIdentityUnavailable, refused.Reason);
        Assert.Empty(_browser.Opened);
    }

    [Fact]
    public async Task AServerSavedForAnotherServerMeanwhile_GetsNoCodeRedeemedAndNoSession()
    {
        var (flow, arrived) = await ArrivedAsync();
        await _registry.UpdateAsync(ScriptedSilo.Server.Id, e => e with { ServerId = "server-other" }, Token);

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => flow.CompleteAsync(arrived, Token));

        Assert.Equal(ExternalSignInReasons.DifferentServer, refused.Reason);
        Assert.Empty(Completions);
        Assert.Empty(_session.Calls);
    }

    [Fact]
    public async Task AServerRemovedMeanwhile_GetsNoCodeRedeemed()
    {
        var (flow, arrived) = await ArrivedAsync();
        await _registry.RemoveAsync(ScriptedSilo.Server.Id, Token);

        Assert.Equal(ExternalSignInReasons.DifferentServer, (await Assert.ThrowsAsync<ExternalSignInException>(() => flow.CompleteAsync(arrived, Token))).Reason);
        Assert.Empty(Completions);
    }

    [Fact]
    public async Task ASessionThatCannotBeStored_SaysTheSignInFailed_WithoutItsSecrets()
    {
        var (flow, arrived) = await ArrivedAsync();
        _session.FailWith = new IOException("the secret store said access-9");

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => flow.CompleteAsync(arrived, Token));

        Assert.Equal(ExternalSignInReasons.LoginFailed, refused.Reason);
        Assert.Equal("Sign-in with the provider failed. Try again.", refused.Message);
        Assert.Single(Completions);
        Assert.Contains("could not be stored (IOException)", _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain("access-9", _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain("the-code", _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARejectedIssuer_IsNotLogged()
    {
        var waiting = Flow().WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync(), iss: "https://someone:secret@evil.example"));

        await Assert.ThrowsAsync<ExternalSignInException>(() => waiting);

        Assert.DoesNotContain("evil.example", _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", _logs.All, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(400, "invalid_grant", ExternalSignInReasons.StateInvalid)]
    [InlineData(401, "invalid_token", ExternalSignInReasons.SessionExpired)]
    [InlineData(403, "not_permitted", ExternalSignInReasons.NotPermitted)]
    [InlineData(403, "permission_denied", ExternalSignInReasons.AccountDisabled)]
    [InlineData(409, "email_in_use", ExternalSignInReasons.EmailInUse)]
    public async Task ARefusedCode_IsWordedAsTheAppsWordIt(int status, string code, string reason)
    {
        _silo.On(HttpMethod.Post, "api/v2/auth/oauth/complete", ScriptedSilo.Problem(status, code));
        var flow = Flow();
        var waiting = flow.WaitForBrowserAsync(ScriptedSilo.Server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync()));
        var arrived = await waiting;

        var refused = await Assert.ThrowsAsync<ExternalSignInException>(() => flow.CompleteAsync(arrived, Token));

        Assert.Equal(reason, refused.Reason);
        Assert.Empty(_session.Calls);
    }

    [Fact]
    public async Task ACompletedSignIn_IsStoredAsAPasswordSignInIs()
    {
        var pipeline = new AuthPipeline();
        var server = await pipeline.AddServerAsync();
        pipeline.Server.Intercept = r => r.Path switch
        {
            "/api/v2/system/identity" => FakeSiloServer.Json(200, """{"server_id":"server-1"}"""),
            "/api/v2/auth/oauth/complete" => FakeSiloServer.Json(200, Tokens),
            _ => null,
        };
        using var session = pipeline.CreateSessionManager();
        var flow = Flow(pipeline.Http, session, pipeline.Registry);
        var waiting = flow.WaitForBrowserAsync(server, Provider, Token);
        _callbacks.Deliver(Redirect(await _browser.StateAsync(), server: "server-1", iss: "https://silo.test"));

        await flow.CompleteAsync(await waiting, Token);

        var stored = await pipeline.Credentials.GetAsync(server.Id, Token);
        Assert.Equal("access-9", stored!.AccessToken);
        Assert.Equal("refresh-9", stored.RefreshToken);
        Assert.Equal("sam", stored.Account!.Username);
        Assert.Equal(Core.Auth.SessionState.ProfileRequired, session.State);
        // The saved server stays as it was saved.
        Assert.Equal(server with { LastUsedAt = pipeline.Registry.Find(server.Id)!.LastUsedAt }, pipeline.Registry.Find(server.Id));
        var completion = pipeline.Server.RequestsTo("/api/v2/auth/oauth/complete").Single();
        Assert.Null(completion.Authorization);
        Assert.Equal("device-1", completion.Header("X-Silo-Device-Id"));
    }
}
