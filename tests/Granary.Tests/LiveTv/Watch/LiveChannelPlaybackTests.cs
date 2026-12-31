using Granary.Core.Api.LiveTv;
using Granary.Core.Api.Playback;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>The picture of a live channel: at live or where the viewer went back to, and what it says when it stands still.</summary>
public sealed class LiveChannelPlaybackTests
{
    // Five minutes in segments of 2 seconds.
    private static readonly string Segments = "#EXTM3U\n#EXT-X-TARGETDURATION:2\n" + string.Concat(Enumerable.Repeat("#EXTINF:2,\nseg.ts\n", 150));

    private readonly ManualTimeProvider _clock = new();
    private readonly FakeChannelParts _parts;
    private readonly List<PlaybackNotice> _notices = [];
    private readonly List<bool> _failed = [];
    private string? _playlist = Segments;
    private int _settled;

    public LiveChannelPlaybackTests() => _parts = new FakeChannelParts(_clock, new LiveTvClock(_clock), _ => _playlist);

    private FakePlaybackEngine Engine => _parts.Engine;

    [Fact]
    public async Task AStream_IsLoadedThroughTheProxy_WithNoHeaderAndWithItsAddressKeptSecret()
    {
        // What the title before was played at.
        Engine.SetSpeed(2);
        var live = await StartAsync();
        Assert.Equal(1, Engine.Speed);
        var route = Assert.Single(_parts.Proxy.Routes);
        Assert.Equal(("/api/v2/tv/live/s/token-s1/master.m3u8", MediaRouteScope.SecretDirectory), (route.Upstream.AbsolutePath, route.Scope));
        Assert.Empty((await route.Credentials(false, TestContext.Current.CancellationToken)).Headers);
        var source = Assert.Single(Engine.Loaded);
        Assert.Equal((route.LocalUrl, 0), (source.Url, source.LiveSegmentsFromEnd));
        Assert.DoesNotContain("token-s1", _parts.Sources[0].ToString() + _parts.Sources[0].Session, StringComparison.Ordinal);
        Assert.Equal(ServerPlaybackPhase.Preparing, live.Status.Phase);
        Play(at: 0.1, loaded: 6);
        Assert.Equal((ServerPlaybackPhase.Playing, true), (live.Status.Phase, live.Timeline.IsAtLive));

        await live.StopAsync();
        Assert.True(route.Disposed);
        Assert.False(Engine.HasSubscribers);
    }

    [Fact]
    public async Task AfterAPause_ThePictureGoesOnWhereItWas_AndGoLiveCatchesUp()
    {
        var live = await StartAsync();
        PlayFor(60);
        live.Pause();
        Assert.Equal((true, false), (live.IsPaused, live.Timeline.IsAtLive));
        Pass(120, loadedAhead: 126);
        Assert.InRange(live.Timeline.Behind, 119, 122);
        live.Resume();
        Assert.False(live.IsPaused);
        Assert.Single(Engine.Loaded);
        Assert.InRange(live.Timeline.Behind, 119, 122);

        // The end is within what mpv holds: no other load.
        live.GoLive();
        Assert.True(live.Timeline.IsAtLive);
        Assert.Single(Engine.Loaded);
        Assert.InRange(Assert.Single(Engine.Seeks).TotalSeconds, 178, 182);
    }

    [Fact]
    public async Task FurtherBackThanMpvHolds_TheStreamIsLoadedFromAnOlderSegment()
    {
        var live = await StartAsync(windowStart: Tv.Start.AddMinutes(-20));
        PlayFor(10);
        live.GoBehind(200);
        Assert.Equal(2, Engine.Loaded.Count);
        Assert.InRange(Engine.Loaded[1].LiveSegmentsFromEnd ?? -1, 102, 104);
        Assert.Equal(ServerPlaybackPhase.Reconnecting, live.Status.Phase);
        Assert.InRange(live.Timeline.Behind, 199, 201);
        Play(at: 0.2, loaded: 30);
        Assert.Equal((ServerPlaybackPhase.Playing, false), (live.Status.Phase, live.Timeline.IsAtLive));
        Assert.InRange(live.Timeline.Behind, 198, 202);

        // The next move does not wait for the picture of this one.
        live.SkipForward();
        Assert.InRange(live.Timeline.Behind, 198 - live.Preferences.SkipForwardSeconds, 202 - live.Preferences.SkipForwardSeconds);
        live.GoBehind(1);
        Assert.True(live.Timeline.IsAtLive);
        Assert.Equal(0, Engine.Loaded[^1].LiveSegmentsFromEnd);
    }

    [Fact]
    public async Task APlaylistThatCannotBeRead_LeavesTheViewerAtLive()
    {
        var live = await StartAsync(windowStart: Tv.Start.AddMinutes(-20));
        PlayFor(10);
        _playlist = null;
        live.GoBehind(200);
        Assert.Equal((2, 0), (Engine.Loaded.Count, Engine.Loaded[1].LiveSegmentsFromEnd));
        Assert.True(live.Timeline.IsAtLive);
    }

    [Fact]
    public async Task APausedPictureWhosePlaylistCannotBeRead_GoesOnWhereItStands()
    {
        var live = await StartAsync(windowStart: Tv.Start.AddMinutes(-20));
        PlayFor(10);
        live.Pause();
        _playlist = null;
        live.GoBehind(200);
        Assert.Equal((2, 0), (Engine.Loaded.Count, Engine.Loaded[1].LiveSegmentsFromEnd));
        Play(at: 0.2, loaded: 6);
        Pass(120, loadedAhead: 126);

        live.Resume();
        PlayFor(5, loadedAhead: 126);

        Assert.False(live.Timeline.IsAtLive);
        Assert.InRange(live.Timeline.Behind, 110, 125);
        Assert.Equal((2, 0, 1.0), (Engine.Loaded.Count, Engine.Seeks.Count, Engine.Speed));
    }

    [Fact]
    public async Task AChannelWithoutRewind_GoesOnAtLiveAfterAPause_AndSaysSo()
    {
        var live = await StartAsync(window: 0);
        PlayFor(10);
        Assert.False(live.Timeline.IsSeekable);
        live.SkipBack();
        live.GoBehind(20);
        Assert.Empty(Engine.Seeks);
        live.Pause();
        Pass(60, loadedAhead: 66);
        live.Resume();
        Assert.True(live.Timeline.IsAtLive);
        Assert.Single(_notices);
    }

    [Fact]
    public async Task APictureTooCloseToTheEnd_IsSlowedALittle_AndOneTooFarSpedUp()
    {
        var live = await StartAsync();
        PlayFor(2, loadedAhead: 1);
        Assert.Equal(0.95, Engine.Speed);
        PlayFor(4, loadedAhead: 7);
        Assert.Equal(1, Engine.Speed);
        PlayFor(4, loadedAhead: 14);
        Assert.Equal(1.05, Engine.Speed);
        // The next file plays at its own speed.
        await live.StopAsync();
        Assert.Equal((1.0, 1.0), (Engine.Speed, live.Speed));
    }

    [Fact]
    public async Task APictureThatStandsStill_FailsOnce_AndOneThatPlaysIsSettled()
    {
        await StartAsync();
        PlayFor(61);
        Assert.Equal(1, _settled);
        Pass(44, loadedAhead: 0);
        Assert.Empty(_failed);
        Pass(3, loadedAhead: 0);
        Assert.Equal([false], _failed);
        Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "gone"));
        Assert.Single(_failed);
    }

    [Fact]
    public async Task HevcThatPlaysWithoutAPicture_IsAFailureOfThePicture()
    {
        await StartAsync(hevc: true);
        Engine.RaiseState(PlaybackSnapshot.Idle with { IsLoaded = true, HasStarted = true, IsAudioOnly = true });
        Assert.Equal([true], _failed);
    }

    [Fact]
    public async Task AStall_IsMeasured_ButNotOneOfTheViewersOwnMove()
    {
        var stalls = new List<TimeSpan>();
        var live = await StartAsync();
        live.Stalled += (_, length) => stalls.Add(length);
        PlayFor(10);
        Engine.RaiseState(Engine.Current with { IsBuffering = true, Sequence = 0 });
        _clock.Advance(TimeSpan.FromSeconds(4));
        Engine.RaiseState(Engine.Current with { IsBuffering = false, Sequence = 0 });
        Assert.Equal([TimeSpan.FromSeconds(4)], stalls);

        PlayFor(5);
        live.SkipBack();
        Engine.RaiseState(Engine.Current with { IsBuffering = true, Sequence = 0 });
        _clock.Advance(TimeSpan.FromSeconds(2));
        Engine.RaiseState(Engine.Current with { IsBuffering = false, Sequence = 0 });
        Assert.Single(stalls);
    }

    [Fact]
    public async Task Captions_AreListedOnceTheStreamCarriesThem_AndShownWhenTheViewerHadThemOn()
    {
        var live = await StartAsync(captions: true);
        PlayFor(2);
        Assert.Empty(live.SubtitleTracks);
        Engine.SubtitleTracks.Add(new EngineSubtitleTrack(1, "en", null, "eia_608", false, false));
        PlayFor(6);
        Assert.Equal(("stream:1", 1), (live.SubtitleTrack, Engine.SubtitleStreams[^1]));
        live.SelectSubtitle(null);
        Assert.Equal((0, false), (Engine.SubtitleStreams[^1], live.ShowsCaptions));
    }

    [Fact]
    public async Task CaptionsTheViewerPicked_AreShownAgainAfterAnotherLoad()
    {
        var live = await StartAsync(windowStart: Tv.Start.AddMinutes(-20));
        Engine.SubtitleTracks.Add(new EngineSubtitleTrack(1, "en", null, "eia_608", false, false));
        Engine.SubtitleTracks.Add(new EngineSubtitleTrack(2, "de", null, "eia_608", false, false));
        PlayFor(10);
        live.SelectSubtitle("stream:2");
        int changes = 0;
        live.TracksChanged += (_, _) => changes++;

        live.GoBehind(200);
        Play(at: 0.2, loaded: 30);
        Assert.Equal(("stream:2", 2, 0), (live.SubtitleTrack, Engine.SubtitleStreams[^1], changes));

        // The list can come back without one for a moment.
        Engine.SubtitleTracks.RemoveAt(1);
        PlayFor(6);
        Assert.Equal("stream:1", live.SubtitleTrack);
        Engine.SubtitleTracks.Add(new EngineSubtitleTrack(2, "de", null, "eia_608", false, false));
        PlayFor(6);
        Assert.Equal(("stream:2", 2), (live.SubtitleTrack, Engine.SubtitleStreams[^1]));

        // A load without captions leaves none in the menu.
        Engine.SubtitleTracks.Clear();
        live.GoBehind(400);
        Play(at: 0.2, loaded: 30);
        Assert.Equal((0, null, true), (live.SubtitleTracks.Count, live.SubtitleTrack, live.ShowsCaptions));
    }

    [Fact]
    public async Task LiveWhileAPausedPictureIsMoved_PlaysOn()
    {
        var live = await StartAsync(windowStart: Tv.Start.AddMinutes(-20));
        PlayFor(10);
        live.Pause();
        live.GoBehind(200);
        Assert.True(live.IsPaused);

        live.GoLive();
        Play(at: 0.2, loaded: 6);

        Assert.Equal((false, false, true), (live.IsPaused, Engine.IsPauseAsked, live.Timeline.IsAtLive));
    }

    [Fact]
    public async Task ASkipThatReachesLive_WhileAPausedPictureIsMoved_PlaysOn()
    {
        var live = await StartAsync(windowStart: Tv.Start.AddMinutes(-20));
        PlayFor(10);
        live.Pause();
        live.GoBehind(20);

        live.SkipForward();
        Play(at: 0.2, loaded: 6);

        Assert.Equal((false, false, true), (live.IsPaused, Engine.IsPauseAsked, live.Timeline.IsAtLive));
    }

    [Fact]
    public async Task AWindowCutShort_WhileAPausedPictureIsMoved_KeepsThePause()
    {
        var live = await StartAsync(windowStart: Tv.Start.AddMinutes(-20));
        PlayFor(10);
        live.Pause();
        live.GoBehind(200);

        live.Take(Tv.Session("s1", "c1", window: 0));

        Assert.Equal((true, true), (live.IsPaused, Engine.IsPauseAsked));
    }

    [Fact]
    public async Task AWindowCutShort_StopsAMoveOnItsWay()
    {
        var live = await StartAsync(windowStart: Tv.Start.AddMinutes(-20));
        PlayFor(10);
        live.GoBehind(200);
        Assert.Equal((true, true, true), (live.Timeline.IsSeekable, live.Timeline.CanBack, live.Timeline.CanForward));

        live.Take(Tv.Session("s1", "c1", window: 0));

        Assert.Equal((false, 0, false, false), (live.Timeline.IsSeekable, live.Timeline.Available, live.Timeline.CanBack, live.Timeline.CanForward));
        Assert.Equal(0, Engine.Loaded[^1].LiveSegmentsFromEnd);
        Play(at: 0.2, loaded: 6);
        Assert.True(live.Timeline.IsAtLive);
    }

    [Fact]
    public async Task AWindowCutShort_BringsAPictureLeftBehindBackToLive()
    {
        var live = await StartAsync(windowStart: Tv.Start.AddMinutes(-20));
        PlayFor(10);
        live.GoBehind(200);
        Play(at: 0.2, loaded: 30);
        live.Take(Tv.Session("s1", "c1", window: 0));
        Assert.True(live.Timeline.IsAtLive);
        Assert.False(live.Timeline.IsSeekable);
    }

    private async Task<LiveChannelPlayback> StartAsync(int window = 1800, DateTimeOffset? windowStart = null, bool hevc = false, bool captions = false)
    {
        var session = Tv.Session("s1", "c1", window: window, hevc: hevc) with { WindowStart = windowStart };
        var live = _parts.Live(new LiveChannelSource(new Uri("http://silo.test" + session.MasterUrl), session, "News", "", PlaybackPreferences.Default, captions));
        live.NoticeRaised += (_, notice) => _notices.Add(notice);
        live.Failed += (_, isPicture) => _failed.Add(isPicture);
        live.Settled += (_, _) => _settled++;
        await live.StartAsync(PlayRequest.Channel("c1"), TestContext.Current.CancellationToken);
        return live;
    }

    private void Play(double at, double loaded) => Engine.RaiseState(PlaybackSnapshot.Idle with
    {
        IsLoaded = true, HasStarted = true, IsPaused = Engine.IsPauseAsked, Position = TimeSpan.FromSeconds(at),
        Buffered = BufferedRanges.Of([new BufferedRange(0, loaded)]),
    });

    // The picture plays, half a second at a time, with so much loaded ahead of it.
    private void PlayFor(double seconds, double loadedAhead = 6)
    {
        for (double passed = 0; passed < seconds; passed += 0.5)
        {
            double at = Engine.Current.Position.TotalSeconds + 0.5;
            Play(at, at + loadedAhead);
            _clock.Advance(TimeSpan.FromSeconds(0.5));
        }
    }

    // Time passes and the picture stays where it is.
    private void Pass(double seconds, double loadedAhead)
    {
        double at = Engine.Current.Position.TotalSeconds;
        double before = Engine.Current.Buffered is [.., var last] ? last.EndSeconds : at;
        for (double passed = 0.5; passed <= seconds; passed += 0.5)
        {
            _clock.Advance(TimeSpan.FromSeconds(0.5));
            Play(at, Math.Max(before, at + (loadedAhead * passed / seconds)));
        }
    }
}
