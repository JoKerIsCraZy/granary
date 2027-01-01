using Granary.Core.Playback;
using Granary.Core.Plugins;

namespace Granary.Tests.Plugins;

/// <summary>Where a plugin's page may go, what opens in the browser, which keys it may hand on, and when it counts as failed.</summary>
public sealed class PluginWebPolicyTests
{
    private static readonly Uri Server = new("https://nas.example/silo");
    private static readonly Uri Root = new("http://192.168.1.20:8080");

    [Theory]
    [InlineData("/app/*", "https://nas.example/silo/api/v2/plugin-content/plugins/3/app?theme=midnight-cinema")]
    [InlineData("/app", "https://nas.example/silo/api/v2/plugin-content/plugins/3/app?theme=midnight-cinema")]
    [InlineData("/", "https://nas.example/silo/api/v2/plugin-content/plugins/3/?theme=midnight-cinema")]
    [InlineData("/*", "https://nas.example/silo/api/v2/plugin-content/plugins/3?theme=midnight-cinema")]
    [InlineData("/app?tab=now", "https://nas.example/silo/api/v2/plugin-content/plugins/3/app?tab=now&theme=midnight-cinema")]
    public void APagesAddress_IsTheWebs_UnderTheServersOwn(string path, string expected) =>
        Assert.Equal(expected, PluginWebPolicy.PageOf(Server, App(path))?.AbsoluteUri);

    [Theory]
    [InlineData("/../../../auth/plugin-launch")]
    [InlineData("/%2e%2e/%2e%2e/%2e%2e/%2e%2e/settings")]
    [InlineData("app")]
    [InlineData("")]
    [InlineData("@evil.example/")]
    public void APathThatLeavesThePluginsPages_HasNoAddress(string path) => Assert.Null(PluginWebPolicy.PageOf(Server, App(path)));

    [Theory]
    [InlineData("https://nas.example/silo/api/v2/plugin-content/plugins/3/app/")]
    [InlineData("https://nas.example/silo/api/v2/plugin-content/plugins/3/app/vote?film=1#top")]
    [InlineData("https://NAS.example/silo/api/v2/plugin-content/plugin-assets/3/index.html")]
    public void ThePage_GoesWhereThePluginsPagesAre(string url) => Assert.True(PluginWebPolicy.AllowsNavigation(Server, url));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("about:blank")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("http://nas.example/silo/api/v2/plugin-content/plugins/3/app/")]
    [InlineData("https://nas.example:8443/silo/api/v2/plugin-content/plugins/3/app/")]
    [InlineData("https://nas.example/api/v2/plugin-content/plugins/3/app/")]
    [InlineData("https://nas.example/silo/")]
    [InlineData("https://nas.example/silo/api/v2/plugin-content")]
    [InlineData("https://nas.example/silo/api/v2/plugin-contents/plugins/3/")]
    [InlineData("https://nas.example/silo/api/v2/plugin-content/../auth/logout")]
    [InlineData("https://nas.example/silo/api/v2/plugin-content/%2e%2e/auth/logout")]
    [InlineData("https://user@nas.example/silo/api/v2/plugin-content/plugins/3/")]
    [InlineData("https://nas.example.evil.example/silo/api/v2/plugin-content/plugins/3/")]
    [InlineData("https://evil.example/silo/api/v2/plugin-content/plugins/3/")]
    public void ThePage_GoesNowhereElse(string? url) => Assert.False(PluginWebPolicy.AllowsNavigation(Server, url));

    [Fact]
    public void AServerOnTheLocalNetwork_KeepsItsPort()
    {
        Assert.True(PluginWebPolicy.AllowsNavigation(Root, "http://192.168.1.20:8080/api/v2/plugin-content/plugins/3/app"));
        Assert.False(PluginWebPolicy.AllowsNavigation(Root, "http://192.168.1.20/api/v2/plugin-content/plugins/3/app"));
    }

    // As the web's player route (pages/WatchRoute.tsx) reads its address.
    [Theory]
    [InlineData("https://nas.example/silo/watch/movie-1", "movie-1")]
    [InlineData("https://nas.example/silo/watch/movie-1/", "movie-1")]
    [InlineData("https://NAS.example/silo/watch/movie-1?libraryId=2&line=90#top", "movie-1")]
    [InlineData("https://nas.example/silo/watch/tmdb%3Amovie%3A1", "tmdb:movie:1")]
    [InlineData("https://nas.example/silo/watch/movie-1?restart=0", "movie-1")]
    [InlineData("https://nas.example/silo/watch/movie-1?restart=true&t=-5&fileId=x", "movie-1")]
    [InlineData("https://nas.example/silo/watch/movie-1?t=1.5e3&t=20", "movie-1")]
    public void ALinkToTheWebsPlayer_ResumesTheTitle(string url, string contentId) =>
        Assert.Equal(PlayRequest.Resume(contentId), PluginWebPolicy.PlayOf(Server, url));

    [Fact]
    public void ALinkToTheWebsPlayer_CarriesItsRestartItsTimeAndItsVersion()
    {
        const string Watch = "https://nas.example/silo/watch/movie-1";

        Assert.Equal(PlayRequest.FromStart("movie-1"), PluginWebPolicy.PlayOf(Server, Watch + "?restart=1"));
        Assert.Equal(PlayRequest.At("movie-1", 90.5), PluginWebPolicy.PlayOf(Server, Watch + "?t=90.5"));
        // A time says where to start whatever else the link says.
        Assert.Equal(PlayRequest.At("movie-1", 0), PluginWebPolicy.PlayOf(Server, Watch + "?restart=1&t=0"));
        Assert.Equal(PlayRequest.FromStart("movie-1", new PrePlayChoice("12", false)), PluginWebPolicy.PlayOf(Server, Watch + "?fileId=12&restart=1"));
    }

    [Fact]
    public void AServerOnTheLocalNetwork_PlaysItsOwnLinksAlone()
    {
        Assert.Equal(PlayRequest.FromStart("movie-1"), PluginWebPolicy.PlayOf(Root, "http://192.168.1.20:8080/watch/movie-1?restart=1"));
        Assert.Null(PluginWebPolicy.PlayOf(Root, "http://192.168.1.20/watch/movie-1?restart=1"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://evil.example/silo/watch/movie-1")]
    [InlineData("http://nas.example/silo/watch/movie-1")]
    [InlineData("https://nas.example:8443/silo/watch/movie-1")]
    [InlineData("https://user@nas.example/silo/watch/movie-1")]
    [InlineData("https://nas.example/watch/movie-1")]
    [InlineData("https://nas.example/silo/watch")]
    [InlineData("https://nas.example/silo/watch/")]
    [InlineData("https://nas.example/silo/watch//movie-1")]
    [InlineData("https://nas.example/silo/watch/movie-1/more")]
    [InlineData("https://nas.example/silo/watch/movie%201")]
    [InlineData("https://nas.example/silo/watch/%252e%252e/x")]
    [InlineData("https://nas.example/silo/watch/movie%0A1")]
    [InlineData("https://nas.example/silo/item/movie-1")]
    [InlineData("https://nas.example/silo/watch-party/movie-1")]
    // A Watch Party's room and a shuffle are more than one title: they stay the web's.
    [InlineData("https://nas.example/silo/watch/movie-1?room_id=5&room_token=x")]
    [InlineData("https://nas.example/silo/watch/movie-1?shuffle=9")]
    public void AnyOtherLink_PlaysNothing(string? url) => Assert.Null(PluginWebPolicy.PlayOf(Server, url));

    [Theory]
    [InlineData("https://nas.example:8443/silo", "nas.example")]
    [InlineData("http://192.168.1.20:8080", "192.168.1.20")]
    [InlineData("http://[fd00::1]:8080", "[fd00::1]")]
    public void TheLaunchCookie_GoesToTheServersHost(string server, string domain) => Assert.Equal(domain, PluginWebPolicy.CookieDomainOf(new Uri(server)));

    [Theory]
    [InlineData("https://www.themoviedb.org/movie/1", true)]
    [InlineData("http://example.org/", true)]
    [InlineData("https://nas.example/silo/", true)]
    [InlineData("https://user:pass@example.org/", false)]
    [InlineData("mailto:a@example.org", false)]
    [InlineData("ms-settings:", false)]
    [InlineData("file:///C:/x.exe", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData(null, false)]
    public void ALinkElsewhere_OpensInTheBrowser_OnlyAsAWebPage(string? url, bool opens) => Assert.Equal(opens, PluginWebPolicy.BrowserTarget(url) is not null);

    [Theory]
    [InlineData("""{ "key": "back" }""", PluginPageKey.Back)]
    [InlineData("""{ "key": "leave" }""", PluginPageKey.Leave)]
    [InlineData("""{ "key": "fullscreen" }""", PluginPageKey.FullScreen)]
    public void ThePage_HandsOnTheWindowsKeys(string json, PluginPageKey key) =>
        Assert.Equal(key, PluginWebPolicy.KeyOf(Server, "https://nas.example/silo/api/v2/plugin-content/plugins/3/app/", json));

    [Theory]
    [InlineData("""{ "key": "close" }""")]
    [InlineData("""{ "key": 1 }""")]
    [InlineData("""{ "other": "back" }""")]
    [InlineData("\"back\"")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("")]
    [InlineData(null)]
    public void AnythingElseThePageSays_IsNotHeard(string? json) =>
        Assert.Null(PluginWebPolicy.KeyOf(Server, "https://nas.example/silo/api/v2/plugin-content/plugins/3/app/", json));

    [Fact]
    public void AnotherPage_IsNotHeard() => Assert.Null(PluginWebPolicy.KeyOf(Server, "https://evil.example/", """{ "key": "back" }"""));

    [Theory]
    // The first page: anything but a page.
    [InlineData(true, true, 200, false, false)]
    [InlineData(true, false, 0, false, true)]
    [InlineData(true, false, 0, true, true)]
    [InlineData(true, false, 404, false, true)]
    [InlineData(true, false, 502, false, true)]
    [InlineData(true, false, 200, true, false)]
    // Later ones: a plugin's own error page stays, a download breaks its navigation off, and a launch that ran out starts again.
    [InlineData(false, true, 200, false, false)]
    [InlineData(false, false, 422, false, false)]
    [InlineData(false, false, 0, true, false)]
    [InlineData(false, false, 0, false, true)]
    [InlineData(false, false, 401, false, true)]
    [InlineData(false, false, 403, false, true)]
    public void APageThatDoesNotShow_Fails(bool isFirst, bool isSuccess, int status, bool isAborted, bool fails) =>
        Assert.Equal(fails, PluginWebPolicy.Fails(isFirst, isSuccess, status, isAborted));

    private static PluginApp App(string path) => new("3:home", "Movie Night", "movie-night", "3", path);
}
