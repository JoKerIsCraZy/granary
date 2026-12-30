using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.Api.Images;
using Granary.Core.Auth;
using Granary.Core.Servers;
using Granary.Core.ViewModels;
using Granary.Tests.Browse;
using Granary.Tests.Catalog;
using Granary.Tests.Fakes;

namespace Granary.Tests.ViewModels;

public sealed class ShellViewModelTests
{
    private static readonly ServerEntry Server = new("srv1", new Uri("https://silo.test"), "Living room", null, default, default, null);
    private readonly FakeSessionManager _session = new();
    private readonly RecordingNavigation _navigation = new();
    private readonly LogSink _logs = new();

    private ShellViewModel Create() => new(_session, _navigation, new ImmediateDispatcher(), _logs.For<ShellViewModel>());

    private void Become(SessionState state, string? profileId = null)
    {
        _session.State = state;
        _session.ActiveServer = state == SessionState.NoServer ? null : Server;
        _session.ProfileId = profileId;
        _session.RaiseChanged();
    }

    [Theory]
    [InlineData(SessionState.NoServer, AppRoute.AddServer)]
    [InlineData(SessionState.PasswordChangeRequired, AppRoute.ChangePassword)]
    [InlineData(SessionState.ProfileRequired, AppRoute.ProfilePicker)]
    public async Task Start_GoesWhereTheRestoredStateRequires(SessionState state, AppRoute expected)
    {
        _session.State = state;
        _session.ActiveServer = state == SessionState.NoServer ? null : Server;

        await Create().StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("initialize", Assert.Single(_session.Calls));
        Assert.Equal(expected, Assert.Single(_navigation.Navigations).Route);
    }

    [Fact]
    public async Task SignedOut_OpensSignInForTheActiveServer()
    {
        var shell = Create();
        await shell.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        Become(SessionState.SignedOut);

        Assert.Equal((AppRoute.SignIn, (object?)"srv1"), _navigation.Navigations[^1]);
        Assert.False(shell.IsSignedIn);
    }

    [Fact]
    public async Task Ready_GoesHomeOnceAndShowsTheNavigation()
    {
        var shell = Create();
        await shell.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        Become(SessionState.Ready, "7");
        Become(SessionState.Ready, "7");

        Assert.Single(_navigation.Navigations, r => r.Route == AppRoute.Home);
        Assert.True(shell.IsSignedIn);
    }

    // Home asks for its rows only once it knows the picture sizes the server has: that read is on its way before the page is.
    [Fact]
    public async Task AReadyStart_ReadsTheImageSizes_BeforeThePageAsks()
    {
        var ct = TestContext.Current.CancellationToken;
        var silo = new BrowseFakeSilo();
        var shell = new ShellViewModel(BrowseFakeSilo.ReadySession(), _navigation, new ImmediateDispatcher(), _logs.For<ShellViewModel>(),
            images: silo.Images);

        await shell.StartAsync(cancellationToken: ct);
        Assert.EndsWith("/api/v2/images/capabilities", Assert.Single(silo.Requests).Uri.AbsolutePath, StringComparison.Ordinal);

        var sizes = await silo.Images.GetAsync(BrowseFakeSilo.Server, ImageSizes.Default, ct);
        Assert.NotEqual(ImageParameters.None, sizes);
        Assert.Single(silo.Requests);
    }

    [Fact]
    public async Task ASignIn_ReadsTheImageSizes_WithTheWayHome()
    {
        var ct = TestContext.Current.CancellationToken;
        var silo = new BrowseFakeSilo();
        var shell = new ShellViewModel(_session, _navigation, new ImmediateDispatcher(), _logs.For<ShellViewModel>(), images: silo.Images);
        await shell.StartAsync(cancellationToken: ct);
        Assert.Empty(silo.Requests);

        _session.State = SessionState.Ready;
        _session.ActiveServer = BrowseFakeSilo.Server;
        _session.ProfileId = "7";
        _session.RaiseChanged();

        Assert.Single(silo.Requests);
        Assert.Equal(AppRoute.Home, _navigation.Navigations[^1].Route);
        Assert.NotEqual(ImageParameters.None, await silo.Images.GetAsync(BrowseFakeSilo.Server, ImageSizes.Default, ct));
        Assert.Single(silo.Requests);
    }

    // The server came up a moment later: the page is not left with the server's own sizes for the read that failed.
    [Fact]
    public async Task ImageSizesThatCouldNotBeReadAhead_AreReadByThePage()
    {
        var ct = TestContext.Current.CancellationToken;
        bool isUp = false;
        var silo = new BrowseFakeSilo().Map("api/v2/images/capabilities", (HttpRequestMessage _) => new HttpResponseMessage(
            isUp ? HttpStatusCode.OK : HttpStatusCode.BadGateway) { Content = new StringContent(CatalogPayloads.ImageCapabilities, null, "application/json") });
        var shell = new ShellViewModel(BrowseFakeSilo.ReadySession(), _navigation, new ImmediateDispatcher(), _logs.For<ShellViewModel>(),
            images: silo.Images);
        await shell.StartAsync(cancellationToken: ct);

        isUp = true;
        var sizes = await silo.Images.GetAsync(BrowseFakeSilo.Server, ImageSizes.Default, ct);

        Assert.NotEqual(ImageParameters.None, sizes);
    }

    [Fact]
    public async Task AnotherProfile_GoesHomeAgain()
    {
        await Create().StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        Become(SessionState.Ready, "7");

        Become(SessionState.ProfileRequired);
        Become(SessionState.Ready, "8");

        Assert.Equal(new[] { AppRoute.AddServer, AppRoute.Home, AppRoute.ProfilePicker, AppRoute.Home }, _navigation.Navigations.Select(r => r.Route));
        Assert.Equal(_navigation.Navigations.Select(r => r.Route), _navigation.Resets);
    }

    [Fact]
    public async Task SignedInAgain_LeavesNoWayBackToSignIn()
    {
        await Create().StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        Become(SessionState.SignedOut);

        Become(SessionState.Ready, "7");

        Assert.Equal(AppRoute.Home, _navigation.Current);
        Assert.False(_navigation.CanGoBack);
    }

    [Fact]
    public async Task InitialRoute_WinsOverTheSessionState()
    {
        _session.State = SessionState.Ready;
        _session.ActiveServer = Server;
        _session.ProfileId = "7";
        var shell = Create();

        await shell.StartAsync(AppRoute.Player, "movie.mkv", TestContext.Current.CancellationToken);
        _session.RaiseChanged();

        Assert.Equal((AppRoute.Player, (object?)"movie.mkv"), Assert.Single(_navigation.Navigations));
        Assert.True(shell.IsSignedIn);
    }

    [Fact]
    public async Task FailedRestore_IsLoggedAndStillRoutes()
    {
        _session.FailWith = new IOException("disk full");

        await Create().StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(AppRoute.AddServer, Assert.Single(_navigation.Navigations).Route);
        Assert.Contains(_logs.Lines, l => l.StartsWith("Error", StringComparison.Ordinal));
    }
}
