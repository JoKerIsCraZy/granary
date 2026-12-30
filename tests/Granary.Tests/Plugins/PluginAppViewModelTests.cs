using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.Api.Plugins;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Plugins;
using Granary.Core.ViewModels;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Plugins;

/// <summary>A plugin's page in Granary: its launch, what the browser is given, and the ways it fails.</summary>
public sealed class PluginAppViewModelTests
{
    private const string Page = "https://nas.example/silo/api/v2/plugin-content/plugins/3/app?theme=midnight-cinema";

    private readonly ScriptedSilo _silo = new();
    private readonly FakeSessionManager _session = new() { State = SessionState.Ready, ActiveServer = ScriptedSilo.Server, ProfileId = "7" };
    private readonly ManualTimeProvider _clock = new();
    private readonly LogSink _logs = new();
    private readonly RecordingNavigation _navigation = new();
    private readonly PluginApps _apps;
    private readonly PluginAppViewModel _app;
    private readonly List<PluginPage> _opened = [];

    public PluginAppViewModelTests()
    {
        var api = new PluginsApi(_silo.Http);
        _apps = new PluginApps(_session, api, _clock, _logs.For<PluginApps>());
        _app = new PluginAppViewModel(_session, _apps, api, _navigation, _logs.For<PluginAppViewModel>());
        _app.Opened += (_, page) => _opened.Add(page);
        _silo.ActingProfile = () => _session.ProfileId;
        _silo.On(HttpMethod.Get, PluginPayloads.ListPath, ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.MovieNight));
        _silo.On(HttpMethod.Post, PluginPayloads.LaunchPath, PluginPayloads.Launch());
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private int Launches => _silo.SentTo(HttpMethod.Post, PluginPayloads.LaunchPath).Count;

    [Fact]
    public async Task APage_OpensWithItsLaunchCookie_ForThePluginsPagesAlone()
    {
        await _apps.RefreshAsync(Cancel);

        await _app.OpenAsync("3:home");

        var page = Assert.Single(_opened);
        Assert.Equal(new Uri(Page), page.Address);
        Assert.Equal(ScriptedSilo.Base, page.Server);
        Assert.Equal(("silo_plugin_access", PluginPayloads.CookieValue), (page.Cookie.Name, page.Cookie.Value));
        Assert.Equal(("nas.example", "/silo/api/v2/plugin-content", true), (page.Cookie.Domain, page.Cookie.Path, page.Cookie.IsSecure));
        Assert.Equal("Movie Night", _app.Title);
        Assert.Equal(PluginAppState.Loading, _app.State);
        var launch = Assert.Single(_silo.SentTo(HttpMethod.Post, PluginPayloads.LaunchPath));
        Assert.Equal(("7", null), (launch.AsProfile, launch.Body));

        _app.PageShown();
        Assert.Equal(PluginAppState.Open, _app.State);
    }

    [Fact]
    public async Task TheCookie_IsInNoLogAndNoText()
    {
        await _app.OpenAsync("3:home");

        Assert.DoesNotContain(PluginPayloads.CookieValue, Assert.Single(_opened).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(PluginPayloads.CookieValue, _opened[0].Cookie.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(_logs.Lines, line => line.Contains(PluginPayloads.CookieValue, StringComparison.Ordinal));
    }

    [Fact]
    public async Task APageOpenedBeforeTheListIsRead_ReadsIt()
    {
        await _app.OpenAsync("3:home");

        Assert.Single(_opened);
    }

    [Fact]
    public async Task AServerWithoutTls_GetsAPlainCookie()
    {
        _silo.On(HttpMethod.Post, PluginPayloads.LaunchPath, PluginPayloads.Launch("other=1; Path=/", PluginPayloads.Cookie(secure: false)));

        await _app.OpenAsync("3:home");

        Assert.False(Assert.Single(_opened).Cookie.IsSecure);
    }

    [Fact]
    public async Task ALaunchThatFails_SaysSo_AndTryAgainOpensThePage()
    {
        _silo.On(HttpMethod.Post, PluginPayloads.LaunchPath, ScriptedSilo.NetworkError(), PluginPayloads.Launch());

        await _app.OpenAsync("3:home");
        Assert.Equal(PluginAppState.Failed, _app.State);
        Assert.Equal("Unable to open the plugin. Please try again.", _app.FailureText);
        Assert.Empty(_opened);

        await _app.RetryCommand.ExecuteAsync(null);
        Assert.Equal(PluginAppState.Loading, _app.State);
        Assert.Equal("", _app.FailureText);
        Assert.Single(_opened);
    }

    [Theory]
    [InlineData]
    [InlineData("other=1; Path=/")]
    [InlineData("silo_plugin_access=; Path=/api/v2/plugin-content")]
    public async Task ALaunchWithoutItsCookie_Fails(params string[] cookies)
    {
        _silo.On(HttpMethod.Post, PluginPayloads.LaunchPath, PluginPayloads.Launch(cookies));

        await _app.OpenAsync("3:home");

        Assert.Equal(PluginAppState.Failed, _app.State);
        Assert.Empty(_opened);
    }

    [Theory]
    [InlineData("4:gone")]
    [InlineData("")]
    public async Task APageTheServerDoesNotList_Fails_WithoutALaunch(string key)
    {
        await _app.OpenAsync(key);

        Assert.Equal(PluginAppState.Failed, _app.State);
        Assert.Equal(0, Launches);
    }

    [Fact]
    public async Task APageThatDoesNotShow_Fails_AndTryAgainLaunchesItAnew()
    {
        await _app.OpenAsync("3:home");

        _app.PageFailed();
        Assert.Equal(PluginAppState.Failed, _app.State);
        await _app.RetryCommand.ExecuteAsync(null);

        Assert.Equal(2, _opened.Count);
        Assert.Equal(2, Launches);
    }

    [Fact]
    public async Task ATitleThePageStarts_PlaysInGranary_AndThePageStaysOpenUnderIt()
    {
        await _app.OpenAsync("3:home");
        _app.PageShown();

        _app.Play(PlayRequest.FromStart("movie-1"));

        Assert.Equal((AppRoute.Player, PlayRequest.FromStart("movie-1")), Assert.Single(_navigation.Navigations));
        Assert.Equal(PluginAppState.Open, _app.State);
    }

    [Fact]
    public async Task ATitle_PlaysOnlyFromAPageThatShows()
    {
        await _app.OpenAsync("3:home");
        _app.Play(PlayRequest.FromStart("movie-1"));
        _app.PageShown();
        _app.Close();
        _app.Play(PlayRequest.FromStart("movie-1"));

        Assert.Empty(_navigation.Navigations);
    }

    [Theory]
    [InlineData("8", "nas")]
    [InlineData("7", "other")]
    public async Task ATitleAskedForOnceAnotherSignInActs_DoesNotPlay(string profile, string server)
    {
        await _app.OpenAsync("3:home");
        _app.PageShown();

        _session.ProfileId = profile;
        if (server != "nas")
        {
            _session.ActiveServer = ScriptedSilo.Server with { Id = server };
        }
        _app.Play(PlayRequest.FromStart("movie-1"));

        Assert.Empty(_navigation.Navigations);
    }

    // As the web: an answer for a profile that no longer acts opens nothing.
    [Fact]
    public async Task ALaunchAnsweredAfterAnotherProfileTookOver_OpensNothing()
    {
        await _apps.RefreshAsync(Cancel);
        var held = new TaskCompletionSource<HttpResponseMessage>();
        _silo.On(HttpMethod.Post, PluginPayloads.LaunchPath, () => held.Task);
        var opening = _app.OpenAsync("3:home");

        _session.ProfileId = "8";
        held.SetResult(await PluginPayloads.Launch()());
        await opening;

        Assert.Empty(_opened);
    }

    [Fact]
    public async Task APageLeftWhileItLaunches_OpensNothing_AndNothingItsBrowserSaysCounts()
    {
        await _apps.RefreshAsync(Cancel);
        var held = new TaskCompletionSource<HttpResponseMessage>();
        _silo.On(HttpMethod.Post, PluginPayloads.LaunchPath, () => held.Task);
        var opening = _app.OpenAsync("3:home");

        _app.Close();
        held.SetResult(await PluginPayloads.Launch()());
        await opening;
        _app.PageShown();
        _app.PageFailed();

        Assert.Empty(_opened);
        Assert.Equal(PluginAppState.Closed, _app.State);
    }
}
