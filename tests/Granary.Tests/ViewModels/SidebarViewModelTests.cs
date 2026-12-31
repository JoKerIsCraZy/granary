using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Auth;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Profiles;
using Granary.Core.Api.Settings;
using Granary.Core.Auth;
using Granary.Core.Servers;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Tests.Fakes;

namespace Granary.Tests.ViewModels;

public sealed class SidebarViewModelTests
{
    private static readonly ServerEntry Server = new("srv1", new Uri("https://silo.test"), "Elena's Silo", null, default, default, null);
    private readonly FakeSessionManager _session = new();
    private readonly InMemoryServerRegistry _servers = new();
    private readonly RecordingNavigation _navigation = new();
    private readonly LogSink _logs = new();
    private readonly List<string> _requests = [];
    private Func<HttpResponseMessage> _profiles = () => FakeSiloServer.Json(200,
        """{"items":[{"id":"7","name":"Elena Moreau","is_primary":true,"has_pin":false,"is_child":false,"avatar_url":"/api/v2/artwork/a.webp?sig=x"}],"avatar_upload_enabled":false}""");

    private Func<HttpResponseMessage> _libraries = () => FakeSiloServer.Json(200,
        """{"items":[{"id":"2","name":"Serien","type":"series","sort_order":2},{"id":"1","name":"Filme","type":"movies","sort_order":1}]}""");

    // The profile's hidden libraries and order (ui.disabled_library_ids, ui.library_order): none by default.
    private Func<HttpResponseMessage> _settings = () => FakeSiloServer.Json(200,
        """{"items":[{"key":"ui.disabled_library_ids","value":null},{"key":"ui.library_order","value":null}],"revision":1}""");

    private readonly ManualTimeProvider _clock = new();

    // The next library read waits for this, answering as the libraries did when it was asked.
    private TaskCompletionSource? _holdLibraries;

    private SidebarViewModel Create(Granary.Core.Playback.AudioDelay? audioDelay = null)
    {
        var handler = new FakeHttpMessageHandler(async (request, _) =>
        {
            string path = request.RequestUri!.AbsolutePath;
            _requests.Add(path);
            if (path.EndsWith("/user/libraries", StringComparison.Ordinal))
            {
                var respond = _libraries;
                if (_holdLibraries is { } hold)
                {
                    _holdLibraries = null;
                    await hold.Task;
                }
                return respond();
            }
            return path.EndsWith("/settings/values/effective", StringComparison.Ordinal) ? _settings() : _profiles();
        });
        var http = new SiloHttp(new HttpClient(handler));
        var libraries = new VisibleLibraries(new CatalogApi(http), new SettingsApi(http), _logs.For<VisibleLibraries>());
        return new SidebarViewModel(_session, _servers, new ProfilesApi(http), libraries, _navigation, new ImmediateDispatcher(), _clock,
            _logs.For<SidebarViewModel>(), audioDelay);
    }

    private static Func<HttpResponseMessage> Hiding(string ids) => () => FakeSiloServer.Json(200,
        $$"""{"items":[{"key":"ui.disabled_library_ids","value":{{ids}}},{"key":"ui.library_order","value":null}],"revision":2}""");

    private void Ready(string profileId = "7")
    {
        _session.State = SessionState.Ready;
        _session.ActiveServer = Server;
        _session.Account = new Account("1", "elena", "", "admin", [], true, false, null);
        _session.ProfileId = profileId;
    }

    [Fact]
    public async Task Ready_ShowsServerAndActingProfile()
    {
        Ready();
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Elena's Silo", sidebar.ServerName);
        Assert.Equal("Elena Moreau", sidebar.ProfileName);
        Assert.Equal("EM", sidebar.ProfileInitials);
        Assert.Equal(new Uri("https://silo.test/api/v2/artwork/a.webp?sig=x"), sidebar.Profile!.AvatarUrl);
        Assert.Equal(new[] { "Filme", "Serien" }, sidebar.Libraries.Select(l => l.Name));
        Assert.Equal("movies", sidebar.Libraries[0].Type);
    }

    [Fact]
    public async Task ReadAgain_ShowsAProfileChangedInSettingsAtOnce()
    {
        Ready();
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        _profiles = () => FakeSiloServer.Json(200,
            """{"items":[{"id":"7","name":"Elena","is_primary":true,"has_pin":false,"is_child":false}],"avatar_upload_enabled":false}""");

        sidebar.ReadAgain();

        await WaitUntil(() => sidebar.ProfileName == "Elena");
        Assert.Null(sidebar.Profile!.AvatarUrl);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (int i = 0; i < 200 && !condition(); i++)
        {
            await Task.Yield();
        }
        Assert.True(condition());
    }

    [Fact]
    public async Task TheProfilesHiddenLibraries_AreLeftOut_AndItsOrderKept()
    {
        Ready();
        _libraries = () => FakeSiloServer.Json(200,
            """{"items":[{"id":"1","name":"Filme","type":"movies","sort_order":1},{"id":"2","name":"Serien","type":"series","sort_order":2},{"id":"3","name":"Filme-4k","type":"movies","sort_order":3}]}""");
        _settings = () => FakeSiloServer.Json(200,
            """{"items":[{"key":"ui.disabled_library_ids","value":[2]},{"key":"ui.library_order","value":"[3,1]"}],"revision":1}""");
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Filme-4k", "Filme"], sidebar.Libraries.Select(l => l.Name));
    }

    [Fact]
    public async Task PreferencesThatFail_HideNoLibrary()
    {
        Ready();
        _settings = () => FakeSiloServer.Problem(503, ProblemCodes.DependencyUnavailable);
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Filme", "Serien"], sidebar.Libraries.Select(l => l.Name));
    }

    [Fact]
    public async Task HiddenLibrariesThatCouldNotBeRead_AreAskedForAgain_AndThenLeftOut()
    {
        Ready();
        _settings = () => FakeSiloServer.Problem(503, ProblemCodes.DependencyUnavailable);
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["Filme", "Serien"], sidebar.Libraries.Select(l => l.Name));

        _settings = Hiding("[2]");
        _clock.Advance(SidebarViewModel.RetryAfter);

        await Auth.AuthPipeline.Eventually(() => sidebar.Libraries.Count == 1);
        Assert.Equal("Filme", sidebar.Libraries[0].Name);
        Assert.Equal("Elena Moreau", sidebar.ProfileName);
    }

    [Fact]
    public async Task ALibraryReadThatTimesOut_LeavesNothingStuck_AndIsTriedAgain()
    {
        Ready();
        _libraries = () => throw new TaskCanceledException("The request timed out.");
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Empty(sidebar.Libraries);
        Assert.False(sidebar.AreLibrariesLoaded);

        _libraries = () => FakeSiloServer.Json(200, """{"items":[{"id":"1","name":"Filme","type":"movies","sort_order":1}]}""");
        _clock.Advance(SidebarViewModel.RetryAfter);

        await Auth.AuthPipeline.Eventually(() => sidebar.Libraries.Count == 1);
        Assert.True(sidebar.AreLibrariesLoaded);
    }

    [Fact]
    public async Task HiddenLibrariesThatTimeOut_ShowEveryLibraryForNow_AndAreTriedAgain()
    {
        Ready();
        _settings = () => throw new TaskCanceledException("The request timed out.");
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, sidebar.Libraries.Count);

        _settings = Hiding("[1]");
        _clock.Advance(SidebarViewModel.RetryAfter);

        await Auth.AuthPipeline.Eventually(() => sidebar.Libraries.Count == 1);
        Assert.Equal("Serien", sidebar.Libraries[0].Name);
    }

    [Fact]
    public async Task OnceStale_TheLibrariesAreReadAgain_InPlace()
    {
        Ready();
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        int asked = _requests.Count;
        _settings = Hiding("[2]");
        var cleared = false;
        sidebar.Libraries.CollectionChanged += (_, e) => cleared |= sidebar.Libraries.Count == 0;

        _clock.Advance(SidebarViewModel.StaleAfter - TimeSpan.FromSeconds(1));
        Assert.Equal(asked, _requests.Count);
        _clock.Advance(TimeSpan.FromSeconds(1));

        await Auth.AuthPipeline.Eventually(() => sidebar.Libraries.Count == 1);
        Assert.Equal("Elena Moreau", sidebar.ProfileName);
        // Only the list that changed was redrawn; the profile never went away.
        Assert.True(cleared);
        Assert.NotNull(sidebar.Profile);
    }

    [Fact]
    public async Task AnOlderRefreshThatFails_LeavesTheNewerProfileLoaded()
    {
        Ready();
        _libraries = () => FakeSiloServer.Problem(503, ProblemCodes.DependencyUnavailable);
        var hold = new TaskCompletionSource();
        _holdLibraries = hold;
        using var sidebar = Create();
        var older = sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        _libraries = () => FakeSiloServer.Json(200, """{"items":[{"id":"1","name":"Filme","type":"movies","sort_order":1}]}""");
        _session.ProfileId = "8";
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        hold.SetResult();
        await older;
        int asked = _requests.Count;

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal(asked, _requests.Count);
        Assert.Equal("Filme", Assert.Single(sidebar.Libraries).Name);
    }

    [Fact]
    public async Task FailedLibraries_LeaveTheListEmptyAndTryAgainLater()
    {
        Ready();
        _libraries = () => FakeSiloServer.Problem(503, ProblemCodes.DependencyUnavailable);
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Empty(sidebar.Libraries);

        _libraries = () => FakeSiloServer.Json(200, """{"items":[{"id":"1","name":"Filme","type":"movies","sort_order":1}]}""");
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Filme", Assert.Single(sidebar.Libraries).Name);
    }

    [Fact]
    public async Task SameSession_IsNotLoadedTwice()
    {
        Ready();
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        // The profile, its libraries and their preferences, once.
        Assert.Equal(3, _requests.Count);
    }

    [Fact]
    public async Task ProfileChange_ReloadsThroughTheSessionEvent()
    {
        Ready();
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        _session.ProfileId = "8";
        _session.RaiseChanged();
        await Auth.AuthPipeline.Eventually(() => _requests.Count == 6);

        Assert.Null(sidebar.Profile);
        Assert.Equal("elena", sidebar.ProfileName);
    }

    [Fact]
    public async Task NotReady_ShowsNoProfileAndAsksNothing()
    {
        _session.State = SessionState.ProfileRequired;
        _session.ActiveServer = Server;
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Elena's Silo", sidebar.ServerName);
        Assert.Null(sidebar.Profile);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task FailedProfileList_FallsBackToTheAccountName()
    {
        Ready();
        _profiles = () => FakeSiloServer.Problem(503, ProblemCodes.DependencyUnavailable);
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal("elena", sidebar.ProfileName);
        Assert.Equal("E", sidebar.ProfileInitials);
        Assert.Contains(_logs.Lines, l => l.StartsWith("Warning", StringComparison.Ordinal));
    }

    private const string AudioDelayPath = "api/v2/settings/values/player.audio_sync_ms";

    // This device's audio delay on a server of its own, acting as profile 7, with a change waiting to be saved.
    private Granary.Core.Playback.AudioDelay WaitingAudioDelay(Profiles.ScriptedSilo silo)
    {
        _session.State = SessionState.Ready;
        _session.ActiveServer = Profiles.ScriptedSilo.Server;
        _session.ProfileId = "7";
        var delay = new Granary.Core.Playback.AudioDelay(new SettingsApi(silo.Http), _session, new ImmediateDispatcher(), _clock,
            _logs.For<Granary.Core.Playback.AudioDelay>());
        delay.Set(250);
        return delay;
    }

    [Fact]
    public async Task SwitchProfile_FirstSavesAnAudioDelayChangedAMomentBefore_AsTheProfileItWasMadeFor()
    {
        var silo = new Profiles.ScriptedSilo();
        int callsAtSave = -1;
        silo.On(HttpMethod.Put, AudioDelayPath, () =>
        {
            callsAtSave = _session.Calls.Count;
            return Profiles.ScriptedSilo.NoContent()();
        });
        using var sidebar = Create(WaitingAudioDelay(silo));

        await sidebar.SwitchProfileCommand.ExecuteAsync(null);

        var save = Assert.Single(silo.SentTo(HttpMethod.Put, AudioDelayPath));
        Assert.Equal("7", save.AsProfile);
        Assert.Equal(0, callsAtSave);
        Assert.Equal(["clear-profile"], _session.Calls);
    }

    [Fact]
    public async Task SignOut_FirstSavesAnAudioDelayChangedAMomentBefore()
    {
        var silo = new Profiles.ScriptedSilo();
        int callsAtSave = -1;
        silo.On(HttpMethod.Put, AudioDelayPath, () =>
        {
            callsAtSave = _session.Calls.Count;
            return Profiles.ScriptedSilo.NoContent()();
        });
        using var sidebar = Create(WaitingAudioDelay(silo));

        await sidebar.SignOutCommand.ExecuteAsync(null);

        Assert.Equal("7", Assert.Single(silo.SentTo(HttpMethod.Put, AudioDelayPath)).AsProfile);
        Assert.Equal(0, callsAtSave);
        Assert.Equal(["sign-out:active"], _session.Calls);
    }

    [Fact]
    public async Task ReadsThatFail_LogTheirKind_NeverTheErrorsText()
    {
        Ready();
        _profiles = () => throw new HttpRequestException(HttpRequestError.ConnectionError, "No answer from nas.example:8096");
        _libraries = () => throw new HttpRequestException(HttpRequestError.ConnectionError, "No answer from nas.example:8096");
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Contains("Could not load the acting profile for the sidebar", _logs.All, StringComparison.Ordinal);
        Assert.Contains("Could not load the libraries for the sidebar", _logs.All, StringComparison.Ordinal);
        Assert.Contains("ConnectionError", _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain("nas.example", _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASignOutThatFails_SaysSo_WithoutTheErrorsOwnText()
    {
        using var sidebar = Create();
        _session.FailWith = new InvalidOperationException(@"C:\Users\elena\AppData secret detail");

        await sidebar.SignOutCommand.ExecuteAsync(null);

        Assert.Equal("Couldn't sign out. Try again.", sidebar.SignOutError);
        Assert.DoesNotContain("secret detail", _logs.All, StringComparison.Ordinal);
        Assert.Contains("Signing out failed", _logs.All, StringComparison.Ordinal);

        _session.FailWith = null;
        await sidebar.SignOutCommand.ExecuteAsync(null);

        Assert.Equal("", sidebar.SignOutError);
    }

    [Fact]
    public async Task ASignOutThatFails_SaysSo_InTheLanguageOnScreen()
    {
        using var german = AppText.Use(TextLanguage.Load("de"));
        using var sidebar = Create();
        _session.FailWith = new InvalidOperationException("no");

        await sidebar.SignOutCommand.ExecuteAsync(null);

        Assert.Equal("Die Abmeldung ist fehlgeschlagen. Versuche es erneut.", sidebar.SignOutError);
        Assert.Equal("Menü von Elena. Die Abmeldung ist fehlgeschlagen. Versuche es erneut.",
            SidebarViewModel.ProfileMenuName("Elena", signingOut: false, sidebar.SignOutError));
    }

    [Fact]
    public void TheProfileEntry_WhileASignOutRuns_SaysSo_AsTheWebsSignOutDoes()
    {
        Assert.Equal("Signing out…", SidebarViewModel.ProfileLabel("Elena", signingOut: true));
        Assert.Equal("Signing out…", SidebarViewModel.ProfileMenuName("Elena", signingOut: true, ""));
        Assert.Equal("Elena", SidebarViewModel.ProfileLabel("Elena", signingOut: false));
        Assert.Equal("Elena menu", SidebarViewModel.ProfileMenuName("Elena", signingOut: false, ""));
        Assert.Equal("Elena menu. Couldn't sign out. Try again.",
            SidebarViewModel.ProfileMenuName("Elena", signingOut: false, "Couldn't sign out. Try again."));

        using var japanese = AppText.Use(TextLanguage.Load("ja"));
        Assert.Equal("サインアウト中…", SidebarViewModel.ProfileLabel("Elena", signingOut: true));
        Assert.Equal("Elenaのメニュー。サインアウトできませんでした。もう一度お試しください。",
            SidebarViewModel.ProfileMenuName("Elena", signingOut: false, SidebarViewModel.SignOutFailed));
    }

    [Fact]
    public async Task AFailedSignOut_IsNotShownUnderTheNextProfile()
    {
        Ready();
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        _session.FailWith = new InvalidOperationException("no");
        await sidebar.SignOutCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't sign out. Try again.", sidebar.SignOutError);

        _session.ProfileId = "8";
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal("", sidebar.SignOutError);
    }

    // The profile menu shows the sign-out as under way while the command runs, and offers it once at a time.
    [Fact]
    public async Task ASignOutUnderWay_IsRunning_AndCannotBeStartedAgain()
    {
        using var sidebar = Create();
        var held = new TaskCompletionSource();
        _session.SignOutHeld = held.Task;

        var signingOut = sidebar.SignOutCommand.ExecuteAsync(null);

        Assert.True(sidebar.SignOutCommand.IsRunning);
        Assert.False(sidebar.SignOutCommand.CanExecute(null));
        held.SetResult();
        await signingOut;
        Assert.False(sidebar.SignOutCommand.IsRunning);
        Assert.True(sidebar.SignOutCommand.CanExecute(null));
        Assert.Equal(["sign-out:active"], _session.Calls);
    }

    [Fact]
    public async Task AnAudioDelaySaveThatDoesNotAnswer_HoldsSwitchProfileTwoSecondsAtMost()
    {
        var silo = new Profiles.ScriptedSilo();
        var never = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        silo.On(HttpMethod.Put, AudioDelayPath, () => never.Task);
        using var sidebar = Create(WaitingAudioDelay(silo));

        var switching = sidebar.SwitchProfileCommand.ExecuteAsync(null);
        await Playback.ServerPlaybackFixture.Until(() => silo.SentTo(HttpMethod.Put, AudioDelayPath).Count == 1, "the save goes out");
        _clock.Advance(TimeSpan.FromSeconds(1.9));
        Assert.Empty(_session.Calls);
        _clock.Advance(TimeSpan.FromSeconds(0.1));
        await switching;

        Assert.Equal(["clear-profile"], _session.Calls);
        never.SetResult(new HttpResponseMessage(System.Net.HttpStatusCode.NoContent));
    }

    [Fact]
    public async Task AnAudioDelaySaveThatFails_DoesNotStopSwitchProfile()
    {
        var silo = new Profiles.ScriptedSilo();
        silo.On(HttpMethod.Put, AudioDelayPath, Profiles.ScriptedSilo.Problem(503, "unavailable"));
        using var sidebar = Create(WaitingAudioDelay(silo));

        await sidebar.SwitchProfileCommand.ExecuteAsync(null);

        Assert.Single(silo.SentTo(HttpMethod.Put, AudioDelayPath));
        Assert.Equal(["clear-profile"], _session.Calls);
    }

    [Fact]
    public async Task Commands_ChangeTheSessionOrNavigate()
    {
        using var sidebar = Create();

        await sidebar.SwitchProfileCommand.ExecuteAsync(null);
        await sidebar.SignOutCommand.ExecuteAsync(null);
        sidebar.OpenServersCommand.Execute(null);

        Assert.Equal(new[] { "clear-profile", "sign-out:active" }, _session.Calls);
        // The servers are in Settings → Servers now.
        Assert.Equal((AppRoute.Settings, (object?)"servers"), _navigation.Navigations[^1]);
    }

    [Fact]
    public async Task ChangeServer_IsOfferedOnlyWithMoreThanOneSavedServer()
    {
        using var sidebar = Create();
        Assert.False(sidebar.HasOtherServers);

        await _servers.AddOrUpdateAsync(new Uri("https://silo.test"), "Elena's Silo", null, TestContext.Current.CancellationToken);
        Assert.False(sidebar.HasOtherServers);

        var second = await _servers.AddOrUpdateAsync(new Uri("https://nas.test"), "NAS", null, TestContext.Current.CancellationToken);
        Assert.True(sidebar.HasOtherServers);

        await _servers.RemoveAsync(second.Id, TestContext.Current.CancellationToken);
        Assert.False(sidebar.HasOtherServers);
    }

    [Fact]
    public async Task ServersReadAfterTheSidebarWasMade_OfferChangeServerOnceTheSessionIsReady()
    {
        using var sidebar = Create();
        // The registry says nothing when it reads its file at the start; the session does once it is restored.
        _servers.Add(Server);
        _servers.Add(Server with { Id = "srv2", BaseUri = new Uri("https://nas.test"), Name = "NAS" });
        Ready();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.True(sidebar.HasOtherServers);
    }

    [Fact]
    public async Task AdminAccount_OffersAdmin_OthersDoNot()
    {
        Ready();
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.True(sidebar.IsAdmin);

        // Another account on the same server and profile: the role is read again, not kept with the loaded sidebar.
        _session.Account = new Account("2", "kim", "", "user", [], true, false, null);
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.False(sidebar.IsAdmin);

        _session.Account = new Account("1", "elena", "", "admin", [], true, false, null);
        _session.State = SessionState.SignedOut;
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.False(sidebar.IsAdmin);
    }

    // Profile 7 alone, with this name and picture.
    private static Func<HttpResponseMessage> OneProfile(string name, string? avatarUrl)
    {
        string avatar = avatarUrl is null ? "" : ",\"avatar_url\":\"" + avatarUrl + "\"";
        string json = "{\"items\":[{\"id\":\"7\",\"name\":\"" + name + "\",\"is_primary\":true,\"has_pin\":false,\"is_child\":false"
            + avatar + "}],\"avatar_upload_enabled\":true}";
        return () => FakeSiloServer.Json(200, json);
    }

    // As the web's AvatarFallback: the first letter of the profile's name, else of the account's, upper-case, else "?".
    [Fact]
    public async Task TheEntrysLetter_IsTheFirstOfTheName_AsTheWebsFallback()
    {
        _profiles = OneProfile("émile", null);
        using var sidebar = Create();
        Assert.Equal("?", sidebar.ProfileInitial);

        Ready();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal("É", sidebar.ProfileInitial);

        _profiles = () => FakeSiloServer.Problem(503, ProblemCodes.DependencyUnavailable);
        _session.ProfileId = "8";
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal("E", sidebar.ProfileInitial);
    }

    [Fact]
    public async Task ThePicture_IsTheActingProfiles_AndNoneWithoutOne()
    {
        Ready();
        using var sidebar = Create();
        Assert.Null(sidebar.Avatar);

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new AvatarImage(new Uri("https://silo.test/api/v2/artwork/a.webp?sig=x"), IsServerPreset: false) { Owner = "7" }, sidebar.Avatar);

        _profiles = OneProfile("Elena Moreau", null);
        _clock.Advance(SidebarViewModel.StaleAfter);
        await Auth.AuthPipeline.Eventually(() => sidebar.Avatar is null);
        Assert.Equal("Elena Moreau", sidebar.ProfileName);
    }

    // The server's own preset drawing is the one picture that may be drawn as SVG (AvatarSvg).
    [Fact]
    public async Task TheServersOwnPreset_IsMarkedAsOne()
    {
        Ready();
        _profiles = () => FakeSiloServer.Json(200,
            """{"items":[{"id":"7","name":"Elena Moreau","is_primary":true,"has_pin":false,"is_child":false,"avatar":"preset:avatar-1","avatar_source":"preset","avatar_url":"/profile-avatars/avatar-1.svg"}],"avatar_upload_enabled":true}""");
        using var sidebar = Create();

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new AvatarImage(new Uri("https://silo.test/profile-avatars/avatar-1.svg"), IsServerPreset: true) { Owner = "7" }, sidebar.Avatar);
    }

    // The sidebar reads the profile again once it is stale: a picture changed elsewhere, or its address signed anew, shows.
    [Fact]
    public async Task APictureChangedOnTheServer_ShowsAtTheNextRead()
    {
        Ready();
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        var changed = new List<string?>();
        sidebar.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _profiles = OneProfile("Elena Moreau", "/avatars/presets/fox.svg");
        _clock.Advance(SidebarViewModel.StaleAfter);

        await Auth.AuthPipeline.Eventually(() => sidebar.Avatar?.Url == new Uri("https://silo.test/avatars/presets/fox.svg"));
        Assert.Contains(nameof(SidebarViewModel.Avatar), changed);
    }

    // Another profile drops the last one's picture at once, before its own is read: no picture shows under another name.
    [Fact]
    public async Task AnotherProfile_DropsThePictureAtOnce()
    {
        Ready();
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        var shown = new List<Uri?>();
        sidebar.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SidebarViewModel.Avatar))
            {
                shown.Add(sidebar.Avatar?.Url);
            }
        };

        _profiles = () => FakeSiloServer.Json(200,
            """{"items":[{"id":"8","name":"Kim","is_primary":false,"has_pin":false,"is_child":false,"avatar_url":"/api/v2/artwork/k.webp?sig=y"}],"avatar_upload_enabled":true}""");
        _session.ProfileId = "8";
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal([null, new Uri("https://silo.test/api/v2/artwork/k.webp?sig=y")], shown);
        Assert.Equal("K", sidebar.ProfileInitial);
    }

    [Fact]
    public async Task SigningOut_DropsThePicture()
    {
        Ready();
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        _session.State = SessionState.SignedOut;
        _session.ActiveServer = null;
        _session.ProfileId = null;
        _session.RaiseChanged();

        await Auth.AuthPipeline.Eventually(() => sidebar.Avatar is null);
    }

    // An account renamed elsewhere comes back with the same server and profile (SessionManager.RefreshAccountAsync): the
    // menu's account line follows at once, though nothing is read again.
    [Fact]
    public async Task ARenamedAccount_ShowsInTheMenu_ThoughServerAndProfileStay()
    {
        Ready();
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        int asked = _requests.Count;
        var changed = new List<string?>();
        sidebar.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _session.Account = new Account("1", "elena.moreau", "", "admin", [], true, false, null);
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal("elena.moreau", sidebar.AccountName);
        Assert.Contains(nameof(SidebarViewModel.AccountName), changed);
        Assert.Equal(asked, _requests.Count);
    }

    // While the profile is unknown the account's name stands in for it, in the entry and its letter.
    [Fact]
    public async Task ARenamedAccount_NamesTheEntry_WhileTheProfileIsUnknown()
    {
        Ready();
        _profiles = () => FakeSiloServer.Problem(503, ProblemCodes.DependencyUnavailable);
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        var changed = new List<string?>();
        sidebar.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _session.Account = new Account("1", "kim", "", "admin", [], true, false, null);
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal("kim", sidebar.ProfileName);
        Assert.Contains(nameof(SidebarViewModel.ProfileName), changed);
        Assert.Contains(nameof(SidebarViewModel.ProfileInitial), changed);
    }

    // Nothing changed: nothing is announced again.
    [Fact]
    public async Task TheSameAccount_AnnouncesNoNames()
    {
        Ready();
        using var sidebar = Create();
        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        var changed = new List<string?>();
        sidebar.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain(nameof(SidebarViewModel.AccountName), changed);
        Assert.DoesNotContain(nameof(SidebarViewModel.ProfileName), changed);
    }

    // As the web's profile menu: the account's name under the profile's, only when it is another.
    [Fact]
    public async Task TheMenu_NamesTheAccount_OnlyWhenItIsNotTheProfilesName()
    {
        Ready();
        using var sidebar = Create();
        Assert.Equal("", sidebar.AccountName);

        await sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal("elena", sidebar.AccountName);

        _profiles = OneProfile("elena", null);
        _clock.Advance(SidebarViewModel.StaleAfter);
        await Auth.AuthPipeline.Eventually(() => sidebar.ProfileName == "elena");
        Assert.Equal("", sidebar.AccountName);
    }
}
