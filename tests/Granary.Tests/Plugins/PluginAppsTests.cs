using System.Net;
using Granary.Core.Api;
using Granary.Core.Api.Plugins;
using Granary.Core.Auth;
using Granary.Core.Plugins;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Plugins;

/// <summary>The sidebar's Apps: which plugin pages it lists, and when the list is read again.</summary>
public sealed class PluginAppsTests
{
    private readonly ScriptedSilo _silo = new();
    private readonly FakeSessionManager _session = new() { State = SessionState.Ready, ActiveServer = ScriptedSilo.Server, ProfileId = "7" };
    private readonly ManualTimeProvider _clock = new();
    private readonly LogSink _logs = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private int Reads => _silo.SentTo(HttpMethod.Get, PluginPayloads.ListPath).Count;

    private PluginApps Create() => new(_session, new PluginsApi(_silo.Http), _clock, _logs.For<PluginApps>());

    private void Answer(params string[] lists) =>
        _silo.On(HttpMethod.Get, PluginPayloads.ListPath, [.. lists.Select(list => ScriptedSilo.Json(HttpStatusCode.OK, list))]);

    [Fact]
    public async Task APluginsPageForViewers_IsListed_AndNoOther()
    {
        Answer(PluginPayloads.MovieNight);
        var apps = Create();

        await apps.RefreshAsync(Cancel);

        Assert.Equal([new PluginApp("3:home", "Movie Night", "movie-night", "3", "/app/*")], apps.Links);
        Assert.Equal(SiloAuth.Profile, Assert.Single(_silo.Sent).Auth);
    }

    [Fact]
    public async Task APageWithoutAName_ShowsThePluginsId_AndWithoutAnId_GoesByItsPath()
    {
        Answer("""
            { "items": [{ "id": "5", "plugin_id": "bare", "routes": [
                { "path": "/a", "navigable": true, "navigation_label": "", "navigation_kind": "user" },
                { "id": "", "path": "/b", "navigable": true, "navigation_kind": "user" }] }, { "id": "6", "plugin_id": "none" }] }
            """);
        var apps = Create();

        await apps.RefreshAsync(Cancel);

        Assert.Equal(["5:/a", "5:/b"], apps.Links.Select(link => link.Key));
        Assert.All(apps.Links, link => Assert.Equal("bare", link.Label));
    }

    [Fact]
    public async Task APageListedTwice_ShowsOnce()
    {
        Answer(PluginPayloads.List(PluginPayloads.Plugin("3", "a", "First"), PluginPayloads.Plugin("3", "a", "Second")));
        var apps = Create();

        await apps.RefreshAsync(Cancel);

        Assert.Equal("First", Assert.Single(apps.Links).Label);
    }

    [Fact]
    public async Task TheList_IsReadAgainOnlyOnceItIsStale_AndSaysSoOnlyWhenItChanged()
    {
        Answer(PluginPayloads.MovieNight, PluginPayloads.MovieNight, PluginPayloads.None);
        var apps = Create();
        int changes = 0;
        apps.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(PluginApps.Links) ? 1 : 0;

        await apps.RefreshAsync(Cancel);
        await apps.RefreshAsync(Cancel);
        Assert.Equal((1, 1), (Reads, changes));

        _clock.Advance(PluginApps.StaleAfter);
        await apps.RefreshAsync(Cancel);
        Assert.Equal((2, 1), (Reads, changes));

        _clock.Advance(PluginApps.StaleAfter);
        await apps.RefreshAsync(Cancel);
        Assert.Equal((3, 2), (Reads, changes));
        Assert.Empty(apps.Links);
    }

    [Fact]
    public async Task AFailedRead_KeepsTheListShown_AndIsTriedAgainOnceStale()
    {
        _silo.On(HttpMethod.Get, PluginPayloads.ListPath, ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.MovieNight), ScriptedSilo.NetworkError(),
            ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.None));
        var apps = Create();
        await apps.RefreshAsync(Cancel);

        _clock.Advance(PluginApps.StaleAfter);
        await apps.RefreshAsync(Cancel);
        await apps.RefreshAsync(Cancel);

        Assert.Single(apps.Links);
        Assert.Equal(2, Reads);
        _clock.Advance(PluginApps.StaleAfter);
        await apps.RefreshAsync(Cancel);
        Assert.Empty(apps.Links);
    }

    [Fact]
    public async Task AServerWithoutTheCall_HasNoApps_AndIsNotAskedAgain()
    {
        _silo.On(HttpMethod.Get, PluginPayloads.ListPath, ScriptedSilo.Problem(404, "not_found"));
        var apps = Create();

        await apps.RefreshAsync(Cancel);
        _clock.Advance(PluginApps.StaleAfter * 2);
        await apps.RefreshAsync(Cancel);

        Assert.Empty(apps.Links);
        Assert.Equal(1, Reads);
    }

    [Fact]
    public async Task AnotherServersApps_AreGoneAtOnce_WhileItsOwnAreRead()
    {
        Answer(PluginPayloads.MovieNight);
        var apps = Create();
        await apps.RefreshAsync(Cancel);
        var other = ScriptedSilo.Entry("srv2", new Uri("https://other.example"));
        var held = new TaskCompletionSource<HttpResponseMessage>();
        _silo.On(HttpMethod.Get, ScriptedSilo.Url(PluginPayloads.ListPath, other.BaseUri), () => held.Task);

        _session.ActiveServer = other;
        var reading = apps.RefreshAsync(Cancel);

        Assert.Empty(apps.Links);
        held.SetResult(await ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.List(PluginPayloads.Plugin("9", "quiz", "Quiz")))());
        await reading;
        Assert.Equal("Quiz", Assert.Single(apps.Links).Label);
    }

    [Fact]
    public async Task AnAnswerForAProfileLeftSince_IsDropped()
    {
        var held = new TaskCompletionSource<HttpResponseMessage>();
        _silo.On(HttpMethod.Get, PluginPayloads.ListPath, () => held.Task, ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.None));
        var apps = Create();
        var first = apps.RefreshAsync(Cancel);

        _session.ProfileId = "8";
        await apps.RefreshAsync(Cancel);
        held.SetResult(await ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.MovieNight)());
        await first;

        Assert.Empty(apps.Links);
    }

    [Fact]
    public async Task AnOlderReadOfTheSameProfile_NeverReplacesANewerList()
    {
        var older = new TaskCompletionSource<HttpResponseMessage>();
        _silo.On(HttpMethod.Get, PluginPayloads.ListPath, () => older.Task, ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.None),
            ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.None));
        var apps = Create();
        var first = apps.RefreshAsync(Cancel);

        // Off to another profile and back before the first read ended.
        _session.ProfileId = "8";
        await apps.RefreshAsync(Cancel);
        _session.ProfileId = "7";
        await apps.RefreshAsync(Cancel);
        older.SetResult(await ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.MovieNight)());
        await first;

        Assert.Equal(3, Reads);
        Assert.Empty(apps.Links);
    }

    [Fact]
    public async Task TwoCallersAtOnce_ShareOneRead()
    {
        var held = new TaskCompletionSource<HttpResponseMessage>();
        _silo.On(HttpMethod.Get, PluginPayloads.ListPath, () => held.Task);
        var apps = Create();

        var first = apps.RefreshAsync(Cancel);
        var second = apps.RefreshAsync(Cancel);
        held.SetResult(await ScriptedSilo.Json(HttpStatusCode.OK, PluginPayloads.MovieNight)());
        await Task.WhenAll(first, second);

        Assert.Equal(1, Reads);
        Assert.Single(apps.Links);
    }

    [Fact]
    public async Task SignedOut_ThereAreNoApps()
    {
        Answer(PluginPayloads.MovieNight);
        var apps = Create();
        await apps.RefreshAsync(Cancel);

        _session.State = SessionState.SignedOut;
        await apps.RefreshAsync(Cancel);

        Assert.Empty(apps.Links);
        Assert.Equal(1, Reads);
    }
}
