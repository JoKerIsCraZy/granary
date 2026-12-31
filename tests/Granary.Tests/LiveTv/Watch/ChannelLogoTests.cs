using Granary.Core.Api.Images;
using Granary.Core.Api.Playback;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>The logo over the picture of the channel being watched: whose it is, and when it is up.</summary>
public sealed class ChannelLogoTests : IDisposable
{
    private const string Url = "/images/logo.webp?sig=1";

    private readonly WatchHarness _tv = new();
    private ChannelWatchViewModel? _watch;

    public ChannelLogoTests()
    {
        _tv.Scheduled.UnionWith(["c3", "c4"]);
        _tv.Tv.Settings.Set(LiveTvScreenLogos.Key, "true", "default");
        Give(3, Url);
        Give(4, "/images/other.webp?sig=1");
    }

    private ChannelWatchViewModel Watch => _watch!;

    public void Dispose()
    {
        _watch?.Dispose();
        _tv.Dispose();
    }

    [Fact]
    public void AScheduledChannelsLogo_ComesWithItsPicture_AndIsUpAsItsSettingsSay()
    {
        _watch = _tv.Open("c3");
        Watch.ControlsShown(false);
        Assert.Null(Watch.ScreenLogo);

        Play(600);
        Assert.Equal(ArtworkUrl.Resolve(_tv.Tv.Library.Session.ActiveServer!.BaseUri, Url), Watch.ScreenLogo!.Url);
        Assert.Equal((10, "bottom_right"), (Watch.ScreenLogo.Logo.WidthPercent, Watch.ScreenLogo.Logo.Corner));
        Assert.False(Watch.IsScreenLogoUp);
        Watch.PictureMoved(900, 3600, isPlaying: true);
        Assert.True(Watch.IsScreenLogoUp);
        Watch.PictureMoved(921, 3600, isPlaying: true);
        Assert.False(Watch.IsScreenLogoUp);

        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, "Busy", CanRetry: true));
        Assert.Null(Watch.ScreenLogo);
    }

    [Fact]
    public void TheControls_AndTheMarkedParts_HideIt()
    {
        _watch = _tv.Open("c3");
        Play(905);
        // The controls that come with a channel stand in its corners.
        Assert.False(Watch.IsScreenLogoUp);
        Watch.ControlsShown(false);
        Assert.True(Watch.IsScreenLogoUp);

        _tv.Parts.Program.RaiseMarkers([new PlaybackMarker(WatchMarkerKinds.Credits, 906, 915)]);
        Watch.PictureMoved(906, 3600, isPlaying: true);
        Assert.False(Watch.IsScreenLogoUp);
        Watch.PictureMoved(915, 3600, isPlaying: true);
        Assert.True(Watch.IsScreenLogoUp);
    }

    [Fact]
    public void ComingToTheChannel_ShowsItOnce_FromWhenItCanBeSeen()
    {
        Give(3, Url, onTune: true);
        _watch = _tv.Open("c3");
        Play(500);
        _tv.Clock.Advance(TimeSpan.FromSeconds(30));
        Watch.PictureMoved(530, 3600, isPlaying: false);
        Watch.ControlsShown(false);
        Assert.False(Watch.IsScreenLogoUp);

        Watch.PictureMoved(531, 3600, isPlaying: true);
        Assert.True(Watch.IsScreenLogoUp);
        _tv.Clock.Advance(TimeSpan.FromSeconds(19));
        Assert.True(Watch.IsScreenLogoUp);
        _tv.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(Watch.IsScreenLogoUp);

        // The program again after a failure is not a new visit.
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, "Busy", CanRetry: true));
        _tv.Clock.Advance(TimeSpan.FromSeconds(5));
        Play(560);
        Assert.False(Watch.IsScreenLogoUp);

        Watch.ChannelUpCommand.Execute(null);
        Play(500);
        Assert.Contains("other", Watch.ScreenLogo!.Url.AbsoluteUri);
        Assert.False(Watch.IsScreenLogoUp);
        Watch.ChannelDownCommand.Execute(null);
        Play(500);
        Assert.True(Watch.IsScreenLogoUp);
    }

    [Fact]
    public void WithTheProfilesLogosOff_OrNotReadYet_ThereIsNone()
    {
        _tv.Tv.Settings.Set(LiveTvScreenLogos.Key, "false");
        _watch = _tv.Open("c3");
        Play(600);
        Assert.Null(Watch.ScreenLogo);
        Watch.Dispose();

        _tv.Tv.Settings.Values.Remove(LiveTvScreenLogos.Key);
        _watch = _tv.Open("c3");
        Play(600);
        Assert.Null(Watch.ScreenLogo);
    }

    [Fact]
    public void ALookGranaryDoesNotKnow_IsNotDrawn()
    {
        Give(3, Url, style: "outline");
        _watch = _tv.Open("c3");
        Play(600);
        Assert.Null(Watch.ScreenLogo);
    }

    // The clock moves it, also while the picture stands.
    [Fact]
    public void ItsPlaceMoves_WithTheClock()
    {
        _watch = _tv.Open("c3");
        Play(600);
        Assert.Equal(ScreenLogos.StepAt(_tv.Clock.GetUtcNow()), Watch.ScreenLogoStep);
        _tv.Clock.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(ScreenLogos.StepAt(_tv.Clock.GetUtcNow()), Watch.ScreenLogoStep);
    }

    private void Play(double at)
    {
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        Watch.PictureMoved(at, 3600, isPlaying: true);
    }

    // The channel's logo, as the server lists it.
    private void Give(int number, string url, bool onTune = false, string style = "color") => _tv.Tv.Channels[number - 1] = new LiveTvHarness.Entry("c" + number,
        TvPayloads.Item(TvPayloads.Channel($"c{number}", $"Channel {number}", $"{number}", more: $$"""
            , "on_screen_logo_url": "{{url}}", "on_screen_logo": {"enabled": true, "corner": "bottom_right", "anchor": "picture", "style": "{{style}}",
            "width_percent": 10, "margin_x_percent": 4, "margin_y_percent": 4, "opacity_percent": 60, "every_seconds": 900, "show_seconds": 20,
            "avoid_credits": true, "show_on_tune": {{(onTune ? "true" : "false")}} }
            """)));
}
