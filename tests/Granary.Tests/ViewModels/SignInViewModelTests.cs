using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Auth;
using Granary.Core.Api.Discovery;
using Granary.Core.Api.Theme;
using Granary.Core.Auth.External;
using Granary.Core.Servers;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Tests.Fakes;

namespace Granary.Tests.ViewModels;

public sealed class SignInViewModelTests
{
    private readonly FakeSessionManager _session = new();
    private readonly InMemoryServerRegistry _registry = new();
    private readonly RecordingNavigation _navigation = new();
    private readonly LogSink _logs = new();
    private readonly FakeSignInBrowser _browser = new();
    private readonly FakeSignInCallbacks _callbacks = new();
    private string _providers = """{"items":[],"password_login":true}""";
    private string _oauth = """{"state":"available","native":true}""";
    private string _branding = """{"server_name":"Living room","login_subtitle":""}""";
    private Task<HttpResponseMessage>? _brandingAnswer;

    private const string OidcProviders =
        """{"items":[{"id":"local","display_name":"Silo","mode":"credentials","default":false},{"id":"kc","display_name":"Keycloak","mode":"oauth","default":false,"installation_id":"4","native_start_path":"/api/v2/auth/oauth/4/native/start"},{"id":"ak","display_name":"Authentik","mode":"oauth","default":true,"installation_id":"3","native_start_path":"/api/v2/auth/oauth/3/native/start"},{"id":"web-only","display_name":"Web only","mode":"oauth","default":false,"installation_id":"5"}],"password_login":false}""";

    private SignInViewModel Create()
    {
        var handler = new FakeHttpMessageHandler((request, _) => request.RequestUri!.AbsolutePath == "/api/v2/theme/branding" && _brandingAnswer is { } late
            ? late
            : Task.FromResult(request.RequestUri!.AbsolutePath switch
        {
            "/api/v2/auth/oauth/capabilities" => _oauth.Length == 0 ? FakeSiloServer.Problem(404, "not_found") : FakeSiloServer.Json(200, _oauth),
            "/api/v2/system/identity" => FakeSiloServer.Json(200, """{"server_id":"server-1"}"""),
            "/api/v2/theme/branding" => _branding.Length == 0 ? FakeSiloServer.Problem(500, "internal")
                : _branding.StartsWith('<') ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(_branding) }
                : FakeSiloServer.Json(200, _branding),
            "/api/v2/auth/oauth/complete" => FakeSiloServer.Json(200,
                """{"access_token":"a","refresh_token":"r","expires_in":60,"next":"/","user":{"id":"4","username":"sam","email":"","role":"user","permissions":[],"download_allowed":true,"password_change_required":false}}"""),
            _ => _providers.Length == 0 ? FakeSiloServer.Problem(404, "not_found") : FakeSiloServer.Json(200, _providers),
        }));
        var http = new SiloHttp(new HttpClient(handler));
        var flow = new ExternalSignInFlow(new AuthApi(http), new SystemApi(http), _session, _registry, _browser, _callbacks, new ManualTimeProvider(),
            _logs.For<ExternalSignInFlow>());
        return new SignInViewModel(_session, _registry, new AuthApi(http), new BrandingApi(http), flow, _navigation, _logs.For<SignInViewModel>());
    }

    private async Task<(SignInViewModel ViewModel, ServerEntry Server)> LoadedAsync()
    {
        var server = await _registry.AddOrUpdateAsync(new Uri("https://silo.test"), "Living room", "server-1", TestContext.Current.CancellationToken);
        var viewModel = Create();
        await viewModel.LoadAsync(server.Id, TestContext.Current.CancellationToken);
        await viewModel.BrandingRead;
        return (viewModel, server);
    }

    [Fact]
    public async Task Load_ShowsTheServerAndWhetherPasswordsWork()
    {
        _providers = """{"items":[{"id":"oidc","display_name":"SSO","mode":"redirect","default":true}],"password_login":false}""";

        var (viewModel, server) = await LoadedAsync();

        Assert.Equal(server, viewModel.Server);
        Assert.Equal("Living room", viewModel.ServerName);
        Assert.False(viewModel.IsPasswordSignInAvailable);
    }

    [Fact]
    public async Task Load_ShowsTheServersOwnMark()
    {
        _branding = """{"server_name":"Living room","login_subtitle":"","mark_url":"/api/v2/branding/assets/mark?v=abc"}""";

        var (viewModel, _) = await LoadedAsync();

        Assert.Equal(new Uri("https://silo.test/api/v2/branding/assets/mark?v=abc"), viewModel.ServerMark);
    }

    [Fact]
    public async Task Load_AServerWithoutAMark_LeavesSilosMark()
    {
        var (viewModel, _) = await LoadedAsync();

        Assert.Null(viewModel.ServerMark);
    }

    [Fact]
    public async Task Load_AMarkOnAnotherHost_IsNotShown()
    {
        _branding = """{"server_name":"Living room","login_subtitle":"","mark_url":"https://elsewhere.test/mark.webp"}""";

        var (viewModel, _) = await LoadedAsync();

        Assert.Null(viewModel.ServerMark);
    }

    [Fact]
    public async Task Load_ABrandingReadThatFails_KeepsTheMarkLastSeen()
    {
        _branding = "";
        var server = await _registry.AddOrUpdateAsync(new Uri("https://silo.test"), "Living room", "server-1", TestContext.Current.CancellationToken);
        await _registry.UpdateAsync(server.Id, entry => entry with { Branding = new SavedBranding("#ff0000", null, "https://silo.test/api/v2/branding/assets/mark?v=old") },
            TestContext.Current.CancellationToken);
        var viewModel = Create();

        await viewModel.LoadAsync(server.Id, TestContext.Current.CancellationToken);
        await viewModel.BrandingRead;

        Assert.Equal(new Uri("https://silo.test/api/v2/branding/assets/mark?v=old"), viewModel.ServerMark);
        Assert.True(viewModel.IsPasswordSignInAvailable);
    }

    [Fact]
    public async Task Load_ShowsTheServersLoginBackground_OnlyFromTheServer()
    {
        _branding = """{"server_name":"Living room","login_subtitle":"","login_bg_url":"/api/v2/branding/assets/login_bg?v=1"}""";

        var (viewModel, _) = await LoadedAsync();

        Assert.Equal(new Uri("https://silo.test/api/v2/branding/assets/login_bg?v=1"), viewModel.LoginBackground);
    }

    [Fact]
    public async Task Load_ALoginBackgroundOnAnotherHost_IsNotShown()
    {
        _branding = """{"server_name":"Living room","login_subtitle":"","login_bg_url":"https://elsewhere.test/bg.webp"}""";

        var (viewModel, _) = await LoadedAsync();

        Assert.Null(viewModel.LoginBackground);
    }

    [Fact]
    public async Task Load_BrandingThatIsNoJson_KeepsTheDefaults()
    {
        _branding = "<html>captive portal</html>";

        var (viewModel, _) = await LoadedAsync();

        Assert.Null(viewModel.ServerMark);
        Assert.Equal(AppText.Get("web.auth.loginSubtitle.default"), viewModel.LoginSubtitle);
        Assert.True(viewModel.IsPasswordSignInAvailable);
    }

    [Fact]
    public async Task Load_DoesNotWaitForTheBranding()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _brandingAnswer = answer.Task;
        var server = await _registry.AddOrUpdateAsync(new Uri("https://silo.test"), "Living room", "server-1", TestContext.Current.CancellationToken);
        var viewModel = Create();

        await viewModel.LoadAsync(server.Id, TestContext.Current.CancellationToken);

        Assert.False(viewModel.BrandingRead.IsCompleted);
        answer.SetResult(FakeSiloServer.Json(200, """{"server_name":"Living room","login_subtitle":"Late"}"""));
        await viewModel.BrandingRead;
        Assert.Equal("Late", viewModel.LoginSubtitle);
    }

    [Fact]
    public async Task Load_TheAdminsSubtitle_ReplacesTheDefault()
    {
        _branding = """{"server_name":"Living room","login_subtitle":"Family movies only"}""";

        var (viewModel, _) = await LoadedAsync();

        Assert.Equal("Family movies only", viewModel.LoginSubtitle);
    }

    [Fact]
    public async Task Load_TheServersEnglishDefaultSubtitle_ShowsTheTranslatedDefault()
    {
        _branding = """{"server_name":"Living room","login_subtitle":"Sign in with an existing account."}""";
        using var german = AppText.Use(TextLanguage.Load("de"));

        var (viewModel, _) = await LoadedAsync();

        Assert.Equal(AppText.Get("web.auth.loginSubtitle.default"), viewModel.LoginSubtitle);
        Assert.NotEqual("Sign in with an existing account.", viewModel.LoginSubtitle);
    }

    [Fact]
    public async Task Load_NoSubtitleOfTheAdmins_ShowsTheWebsDefault()
    {
        var (viewModel, _) = await LoadedAsync();

        Assert.Equal(AppText.Get("web.auth.loginSubtitle.default"), viewModel.LoginSubtitle);
    }

    [Fact]
    public async Task Load_ShowsAButtonPerProviderAnAppCanUse_DefaultFirst_AndHidesThePasswordForm()
    {
        _providers = OidcProviders;

        var (viewModel, _) = await LoadedAsync();

        Assert.Equal(["Authentik", "Keycloak"], viewModel.Providers.Select(p => p.Name));
        Assert.Equal(["Sign in with Authentik", "Sign in with Keycloak"], viewModel.Providers.Select(p => p.Label));
        Assert.True(viewModel.HasProviders);
        Assert.False(viewModel.IsPasswordSignInAvailable);
    }

    [Fact]
    public async Task Load_AServerThatServesNoAppSignIn_ShowsNoProviders()
    {
        _providers = OidcProviders;
        _oauth = """{"state":"available","native":false}""";

        var (viewModel, _) = await LoadedAsync();

        Assert.Empty(viewModel.Providers);
    }

    [Fact]
    public async Task Load_AServerWithoutTheDocuments_OffersThePasswordOnly()
    {
        _providers = "";
        _oauth = "";

        var (viewModel, _) = await LoadedAsync();

        Assert.Empty(viewModel.Providers);
        Assert.True(viewModel.IsPasswordSignInAvailable);
    }

    [Fact]
    public async Task Load_AReadThatTimesOut_KeepsTheForm()
    {
        var server = await _registry.AddOrUpdateAsync(new Uri("https://silo.test"), "Living room", "server-1", TestContext.Current.CancellationToken);
        var handler = new FakeHttpMessageHandler((_, _) => Task.FromException<HttpResponseMessage>(new TaskCanceledException("timed out")));
        var http = new SiloHttp(new HttpClient(handler));
        var flow = new ExternalSignInFlow(new AuthApi(http), new SystemApi(http), _session, _registry, _browser, _callbacks, new ManualTimeProvider(),
            _logs.For<ExternalSignInFlow>());
        var viewModel = new SignInViewModel(_session, _registry, new AuthApi(http), new BrandingApi(http), flow, _navigation, _logs.For<SignInViewModel>());

        await viewModel.LoadAsync(server.Id, TestContext.Current.CancellationToken);

        Assert.True(viewModel.IsPasswordSignInAvailable);
        Assert.Empty(viewModel.Providers);
    }

    [Fact]
    public async Task Load_AServerThatDoesNotSayWhetherPasswordsWork_KeepsTheForm()
    {
        _providers = """{"items":[]}""";

        var (viewModel, _) = await LoadedAsync();

        Assert.True(viewModel.IsPasswordSignInAvailable);
    }

    [Fact]
    public async Task AProvider_WaitsForTheBrowser_ThenSignsIn()
    {
        _providers = OidcProviders;
        var (viewModel, server) = await LoadedAsync();
        var button = viewModel.Providers[0];

        var running = viewModel.SignInWithProviderCommand.ExecuteAsync(button);
        string state = await _browser.StateAsync();

        Assert.True(viewModel.IsBrowserSignInRunning);
        Assert.True(viewModel.CancelBrowserSignInCommand.CanExecute(null));
        Assert.Equal("Waiting for sign-in…", button.Label);
        _callbacks.Deliver($"org.siloserver.silo:/auth/callback?code=c&state={state}&server=server-1&iss=https%3A%2F%2Fsilo.test");
        await running;

        Assert.Equal($"tokens:{server.Id}:sam", Assert.Single(_session.Calls));
        Assert.Equal("", viewModel.Status);
        Assert.False(viewModel.IsBrowserSignInRunning);
        Assert.Equal("Sign in with Authentik", button.Label);
    }

    [Fact]
    public async Task Load_AServerWithoutTheHandshakeDocument_OffersThePasswordOnly_WhateverTheProvidersSay()
    {
        _providers = OidcProviders;
        _oauth = "";

        var (viewModel, _) = await LoadedAsync();

        Assert.Empty(viewModel.Providers);
        Assert.True(viewModel.IsPasswordSignInAvailable);
    }

    [Fact]
    public async Task ThePasswordForm_CannotSignInWhileAProviderSignInRuns()
    {
        _providers = OidcProviders.Replace("\"password_login\":false", "\"password_login\":true", StringComparison.Ordinal);
        var (viewModel, _) = await LoadedAsync();
        viewModel.Username = "alex";
        viewModel.Password = "pw";
        Assert.True(viewModel.SignInCommand.CanExecute(null));

        var running = viewModel.SignInWithProviderCommand.ExecuteAsync(viewModel.Providers[0]);
        await _browser.StateAsync();

        Assert.False(viewModel.SignInCommand.CanExecute(null));
        viewModel.CancelBrowserSignInCommand.Execute(null);
        await running;
        Assert.True(viewModel.SignInCommand.CanExecute(null));
    }

    [Fact]
    public async Task ACancelBeforeTheSignInFinishes_RedeemsNothing()
    {
        _providers = OidcProviders;
        var (viewModel, _) = await LoadedAsync();
        var ui = new QueuedContext();
        var previous = SynchronizationContext.Current;
        Task running;
        SynchronizationContext.SetSynchronizationContext(ui);
        try
        {
            running = viewModel.SignInWithProviderCommand.ExecuteAsync(viewModel.Providers[0]);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        // The redirect comes and is checked. The view model's continuation is the only thing posted to the UI queue, and only
        // once the check returned: Cancel comes after that post and before the queue runs anything.
        string state = await _browser.StateAsync();
        _callbacks.Deliver($"org.siloserver.silo:/auth/callback?code=c&state={state}&server=server-1&iss=https%3A%2F%2Fsilo.test");
        await ui.FirstPost.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        viewModel.CancelBrowserSignInCommand.Execute(null);
        await ui.PumpUntilAsync(() => running.IsCompleted);
        await running;

        Assert.Empty(_session.Calls);
        Assert.Equal("", viewModel.Status);
        Assert.False(viewModel.IsBrowserSignInRunning);
    }

    /// <summary>A UI thread stand-in: continuations wait in a queue until the test runs them.</summary>
    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _work = new();
        private readonly TaskCompletionSource _firstPost = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Done once something was posted, before it runs.</summary>
        public Task FirstPost => _firstPost.Task;

        public override void Post(SendOrPostCallback d, object? state)
        {
            _work.Enqueue((d, state));
            _firstPost.TrySetResult();
        }

        /// <summary>Runs what was posted, and what that posts, until <paramref name="done"/>.</summary>
        public async Task PumpUntilAsync(Func<bool> done)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!done())
            {
                Assert.True(DateTime.UtcNow < deadline, "timed out");
                var previous = Current;
                SetSynchronizationContext(this);
                try
                {
                    while (_work.TryDequeue(out var item))
                    {
                        item.Callback(item.State);
                    }
                }
                finally
                {
                    SetSynchronizationContext(previous);
                }
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }
    }

    [Fact]
    public async Task AProvider_Cancelled_SignsNothingIn_AndSaysNothing()
    {
        _providers = OidcProviders;
        var (viewModel, _) = await LoadedAsync();

        var running = viewModel.SignInWithProviderCommand.ExecuteAsync(viewModel.Providers[0]);
        await _browser.StateAsync();
        viewModel.CancelBrowserSignInCommand.Execute(null);
        await running;

        Assert.Empty(_session.Calls);
        Assert.Equal("", viewModel.Status);
        Assert.False(viewModel.IsBrowserSignInRunning);
        Assert.True(_callbacks.Disposed);
    }

    [Fact]
    public async Task AProvider_Refused_SaysWhy()
    {
        _providers = OidcProviders;
        var (viewModel, _) = await LoadedAsync();

        var running = viewModel.SignInWithProviderCommand.ExecuteAsync(viewModel.Providers[0]);
        string state = await _browser.StateAsync();
        _callbacks.Deliver($"org.siloserver.silo:/auth/callback?error=not_permitted&state={state}&server=server-1&iss=https%3A%2F%2Fsilo.test");
        await running;

        Assert.Equal("Your account at the sign-in provider isn't allowed to use this server.", viewModel.Status);
        Assert.Empty(_session.Calls);
    }

    [Fact]
    public async Task AProvider_OnAnUnencryptedServer_WaitsForConsent()
    {
        _providers = OidcProviders;
        var server = await _registry.AddOrUpdateAsync(new Uri("http://nas.local:8090"), "NAS", "server-1", TestContext.Current.CancellationToken);
        var viewModel = Create();
        await viewModel.LoadAsync(server.Id, TestContext.Current.CancellationToken);

        await viewModel.SignInWithProviderCommand.ExecuteAsync(viewModel.Providers[0]);

        Assert.Empty(_browser.Opened);
    }

    [Fact]
    public async Task SignIn_LocalLoginDisabled_WithProviders_NamesThem()
    {
        _providers = OidcProviders.Replace("\"password_login\":false", "\"password_login\":true", StringComparison.Ordinal);
        var (viewModel, _) = await LoadedAsync();
        viewModel.Username = "alex";
        viewModel.Password = "pw";
        _session.FailWith = new SiloApiException(403, new ApiProblem(ApiProblem.TypeOrigin + ProblemCodes.LocalLoginDisabled, null, 403, null, null, null));

        await viewModel.SignInCommand.ExecuteAsync(null);

        Assert.Equal("Password sign-in is turned off on this server. Sign in with Authentik or Keycloak instead.", viewModel.Status);
        Assert.False(viewModel.IsPasswordSignInAvailable);
    }

    [Fact]
    public async Task Load_UnknownServer_SaysSo()
    {
        var viewModel = Create();

        await viewModel.LoadAsync("missing", TestContext.Current.CancellationToken);

        Assert.Null(viewModel.Server);
        // Empty, not null: the page's title is bound to it, and says "Sign in" for an empty name.
        Assert.Equal("", viewModel.ServerName);
        Assert.Contains("no longer saved", viewModel.Status, StringComparison.Ordinal);
        Assert.False(viewModel.SignInCommand.CanExecute(null));
    }

    [Fact]
    public async Task SignIn_NeedsUsernameAndPassword()
    {
        var (viewModel, _) = await LoadedAsync();
        Assert.False(viewModel.SignInCommand.CanExecute(null));

        viewModel.Username = "alex";
        Assert.False(viewModel.SignInCommand.CanExecute(null));

        viewModel.Password = "pw";
        Assert.True(viewModel.SignInCommand.CanExecute(null));
    }

    [Fact]
    public async Task SignIn_PassesTrimmedUsernameAndClearsThePassword()
    {
        var (viewModel, server) = await LoadedAsync();
        viewModel.Username = "  alex ";
        viewModel.Password = "pw";

        await viewModel.SignInCommand.ExecuteAsync(null);

        Assert.Equal($"password:{server.Id}:alex", Assert.Single(_session.Calls));
        Assert.Equal("", viewModel.Password);
        Assert.Equal("", viewModel.Status);
    }

    [Theory]
    [InlineData(401, ProblemCodes.InvalidToken, null, "Incorrect username or password.")]
    [InlineData(403, ProblemCodes.PermissionDenied, null, "This account is disabled.")]
    [InlineData(429, ProblemCodes.RateLimited, 900, "Too many attempts. Try again in 15 minutes.")]
    [InlineData(429, ProblemCodes.RateLimited, 30, "Too many attempts. Try again in a minute.")]
    [InlineData(503, ProblemCodes.DependencyUnavailable, 1, "The server is busy. Try again in a moment.")]
    [InlineData(500, "internal", null, "Sign-in failed (error 500).")]
    public async Task SignIn_ExplainsServerAnswers(int status, string code, int? retryAfterSeconds, string expected)
    {
        var (viewModel, _) = await LoadedAsync();
        viewModel.Username = "alex";
        viewModel.Password = "pw";
        _session.FailWith = new SiloApiException(status, new ApiProblem(ApiProblem.TypeOrigin + code, null, status, null, null, null),
            retryAfterSeconds is { } s ? TimeSpan.FromSeconds(s) : null);

        await viewModel.SignInCommand.ExecuteAsync(null);

        Assert.Equal(expected, viewModel.Status);
        Assert.Equal("", viewModel.Password);
    }

    [Fact]
    public async Task SignIn_DirectoryRefusal_ShowsTheServersText()
    {
        var (viewModel, _) = await LoadedAsync();
        viewModel.Username = "alex";
        viewModel.Password = "pw";
        _session.FailWith = new SiloApiException(403,
            new ApiProblem(ApiProblem.TypeOrigin + "password_expired", null, 403, "Your directory password has expired.", null, null));

        await viewModel.SignInCommand.ExecuteAsync(null);

        Assert.Equal("Your directory password has expired.", viewModel.Status);
    }

    [Fact]
    public async Task SignIn_LocalLoginDisabled_HidesThePasswordForm()
    {
        var (viewModel, _) = await LoadedAsync();
        viewModel.Username = "alex";
        viewModel.Password = "pw";
        _session.FailWith = new SiloApiException(403, new ApiProblem(ApiProblem.TypeOrigin + ProblemCodes.LocalLoginDisabled, null, 403, null, null, null));

        await viewModel.SignInCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsPasswordSignInAvailable);
        Assert.Contains("phone", viewModel.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignIn_Unreachable_SaysSoWithoutLeakingThePassword()
    {
        var (viewModel, _) = await LoadedAsync();
        viewModel.Username = "alex";
        viewModel.Password = "hunter2";
        _session.FailWith = new HttpRequestException("No such host is known.");

        await viewModel.SignInCommand.ExecuteAsync(null);

        Assert.Equal("Can't reach Living room. Check the connection and try again.", viewModel.Status);
        Assert.DoesNotContain("hunter2", _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnencryptedServer_NeedsConsentBeforeCredentialsAreSent()
    {
        var server = await _registry.AddOrUpdateAsync(new Uri("http://nas.local:8090"), "NAS", null, TestContext.Current.CancellationToken);
        var viewModel = Create();
        await viewModel.LoadAsync(server.Id, TestContext.Current.CancellationToken);
        viewModel.Username = "alex";
        viewModel.Password = "pw";

        Assert.True(viewModel.IsUnencrypted);
        Assert.False(viewModel.CanUseCredentials);
        Assert.False(viewModel.SignInCommand.CanExecute(null));

        viewModel.AcceptUnencryptedCommand.Execute(null);

        Assert.True(viewModel.CanUseCredentials);
        Assert.True(viewModel.SignInCommand.CanExecute(null));
    }

    [Fact]
    public async Task EncryptedServer_NeedsNoConsent()
    {
        var (viewModel, _) = await LoadedAsync();

        Assert.False(viewModel.IsUnencrypted);
        Assert.True(viewModel.CanUseCredentials);
    }

    [Fact]
    public async Task SignIn_UnusableAnswer_PointsAtTheAddress()
    {
        var (viewModel, _) = await LoadedAsync();
        viewModel.Username = "alex";
        viewModel.Password = "pw";
        _session.FailWith = new HttpRequestException(HttpRequestError.InvalidResponse, "not Silo");

        await viewModel.SignInCommand.ExecuteAsync(null);

        Assert.Equal("Living room answered in a way Granary does not understand. Check the server address.", viewModel.Status);
    }

    [Fact]
    public void UseAnotherServer_OpensTheServerList()
    {
        Create().UseAnotherServerCommand.Execute(null);

        Assert.Equal(AppRoute.Servers, Assert.Single(_navigation.Navigations).Route);
    }
}
