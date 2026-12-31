using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>A player's stream of a live channel: started once, kept alive, replaced by a change of channel, and never left behind.</summary>
public sealed class LiveSessionControllerTests : IDisposable
{
    private readonly ManualTimeProvider _clock = new();
    private readonly FakeLiveServer _server = new();
    private readonly LiveSessionController _live;
    private readonly List<LiveWatch> _shown = [];

    public LiveSessionControllerTests()
    {
        _live = new LiveSessionController(_server, new ImmediateDispatcher(), _clock, static () => 0.5);
        _live.Changed += (_, state) => _shown.Add(state);
    }

    private LiveWatch.Playing Playing => Assert.IsType<LiveWatch.Playing>(_live.State);

    private LiveRefusal Refusal => Assert.IsType<LiveWatch.Refused>(_live.State).Refusal;

    public void Dispose() => _live.Dispose();

    [Fact]
    public void AChannel_IsStartedOnce_ReadUntilReady_AndKeptAlive()
    {
        _server.OnStart = (channel, _) => Task.FromResult(Tv.Session("s1", channel, "starting"));
        _live.Watch("c1");
        _live.Watch("c1");
        Assert.IsType<LiveWatch.Starting>(_live.State);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(("s1", 1, 1), (Playing.Session.Id, _server.Starts.Count, _server.Reads.Count));

        _live.SetPaused(true);
        _live.Stalled(TimeSpan.FromSeconds(2));
        _clock.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(("s1", true, new LiveStalls(1, TimeSpan.FromSeconds(2))), _server.Beats[^1]);
        Assert.Single(_shown.OfType<LiveWatch.Playing>().Select(state => state.LoadKey).Distinct());
    }

    [Fact]
    public void AChangeOfChannel_NamesTheSessionItReplaces_WhichStaysUntilTheNewOneIsReady()
    {
        _live.Watch("c1");
        _server.OnStart = (channel, _) => Task.FromResult(Tv.Session("s2", channel, "starting"));
        _live.Unsettled("c2");
        _live.Watch("c2");
        Assert.Equal((null, "s1"), (_server.Starts[0].Start.ReplaceSessionId, _server.Starts[1].Start.ReplaceSessionId));
        Assert.Equal(_server.Starts[0].Start.PlayerInstanceId, _server.Starts[1].Start.PlayerInstanceId);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("c2", Playing.ChannelId);
        // The server ended the first one itself.
        Assert.Empty(_server.Stopped);
    }

    [Fact]
    public void ARefusedChange_NamesTheChannelToGoBackTo_WhoseSessionPlaysOn()
    {
        _live.Watch("c1");
        _server.OnStart = (_, _) => throw Tv.Problem(409, "tv_stream_limit_reached", "source");
        _live.Watch("c2");
        var refused = Assert.IsType<LiveWatch.Refused>(_live.State);
        Assert.Equal((LiveRefusalKind.StreamLimit, "source", "c1"), (refused.Refusal.Kind, refused.Refusal.Limit, refused.BackTo));

        // It is read first: the server may have ended it to make room.
        _live.Watch("c1");
        Assert.IsType<LiveWatch.Recovering>(_live.State);
        _clock.Advance(TimeSpan.Zero);
        Assert.Equal(("c1", "s1"), (Playing.ChannelId, Playing.Session.Id));
        Assert.Equal((2, 1), (_server.Starts.Count, _server.Reads.Count));
    }

    [Fact]
    public void ChannelsPickedInQuickSuccession_StartOnlyTheLast()
    {
        var first = new TaskCompletionSource<TvLiveSession>();
        _server.OnStart = (channel, _) => channel == "c1" ? first.Task : Task.FromResult(Tv.Session("s2", channel));
        _live.Watch("c1");
        _live.Watch("c2");
        _live.Watch("c3");
        _live.Watch("c4");
        Assert.Single(_server.Starts);
        _clock.Advance(LiveSessionController.QuickPick);
        Assert.Equal(["c1", "c4"], _server.Starts.Select(start => start.Channel));

        // What the one left behind made is stopped as soon as it is known.
        first.SetResult(Tv.Session("s1", "c1"));
        Assert.Equal("s1", Assert.Single(_server.Stopped));
        Assert.Equal("c4", Playing.ChannelId);
    }

    [Fact]
    public void AStartWithNoAnswer_IsAskedAgainExactlyAsItWas()
    {
        int asked = 0;
        _server.OnStart = (channel, _) => ++asked < 3 ? throw new HttpRequestException("reset") : Task.FromResult(Tv.Session("s1", channel));
        _live.Watch("c1");
        Assert.IsType<LiveWatch.Recovering>(_live.State);
        _clock.Advance(TimeSpan.FromSeconds(1));
        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal("c1", Playing.ChannelId);
        Assert.Single(_server.Starts.Select(start => start.Start.AttemptId).Distinct());
    }

    [Fact]
    public void ASourceThatDoesNotAnswer_IsTriedAgainWithLongerWaits_ForTenMinutes()
    {
        _server.OnStart = (_, _) => throw Tv.Problem(503, "dependency_unavailable", retryAfter: TimeSpan.FromSeconds(8));
        _live.Watch("c1");
        Assert.Equal(_clock.GetUtcNow().AddSeconds(8), Refusal.RetryAt);
        _clock.Advance(TimeSpan.FromSeconds(8));
        Assert.Equal((2, _clock.GetUtcNow().AddSeconds(15)), (_server.Starts.Count, Refusal.RetryAt));
        _clock.Advance(TimeSpan.FromMinutes(12));
        Assert.Null(Refusal.RetryAt);
        int tries = _server.Starts.Count;
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(tries, _server.Starts.Count);

        _server.OnStart = null;
        _live.Retry();
        Assert.Equal("c1", Playing.ChannelId);
    }

    [Fact]
    public void AChannelThatIsNeverReady_IsGivenUpAndStopped()
    {
        _server.OnStart = (channel, _) => Task.FromResult(Tv.Session("s1", channel, "starting"));
        _server.OnRead = id => Task.FromResult(Tv.Session(id, "c1", "starting"));
        _live.Watch("c1");
        _clock.Advance(LiveSessionController.StartGiveUp);
        Assert.Equal((LiveRefusalKind.Unavailable, "s1"), (Refusal.Kind, Assert.Single(_server.Stopped)));
    }

    [Fact]
    public void AStartRefusedAfterItWasAnswered_SaysWhy()
    {
        _server.OnStart = (channel, _) => Task.FromResult(Tv.Session("s1", channel, "starting"));
        _server.OnRead = id => Task.FromResult(Tv.Session(id, "c1", "ended", refusal: new TvLiveRefusal("tv_unsupported_source")));
        _live.Watch("c1");
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(LiveRefusalKind.Unsupported, Refusal.Kind);
    }

    [Fact]
    public void ASessionTheServerEnded_IsStartedAgain_ButNotForever()
    {
        _live.Watch("c1");
        for (int time = 0; time < LiveSessionController.MaxRestarts; time++)
        {
            _live.SessionEnded(Playing.Session.Id, TvEndReasons.UpstreamLost);
            Assert.Equal(time + 2, _server.Starts.Count);
        }
        _live.SessionEnded(Playing.Session.Id, TvEndReasons.UpstreamLost);
        Assert.Equal(TvEndReasons.UpstreamLost, Assert.IsType<LiveWatch.Ended>(_live.State).Reason);
        Assert.Equal(LiveSessionController.MaxRestarts + 1, _server.Starts.Count);
    }

    [Fact]
    public void ASessionAnAdministratorStopped_StaysStopped()
    {
        _live.Watch("c1");
        _live.SessionEnded("another", TvEndReasons.StoppedByAdmin);
        Assert.Equal("c1", Playing.ChannelId);
        _live.SessionEnded("s1", TvEndReasons.StoppedByAdmin);
        Assert.Equal(new LiveWatch.Ended("c1", TvEndReasons.StoppedByAdmin), _live.State);
        Assert.Single(_server.Starts);
    }

    [Fact]
    public void APausedPictureWhoseSessionEnds_RestsUntilTheViewerPlays()
    {
        _live.Watch("c1");
        _live.SetPaused(true);
        _live.SessionEnded("s1", TvEndReasons.Expired);
        Assert.True(Playing.IsResting);
        Assert.Single(_server.Starts);
        _live.Retry();
        Assert.Equal((false, "s2"), (Playing.IsResting, Playing.Session.Id));
    }

    [Fact]
    public void APlayerThatCannotGoOn_ReadsTheSession_AndLoadsItAgain()
    {
        _live.Watch("c1");
        string load = Playing.LoadKey;
        _live.PlayerFailed();
        Assert.IsType<LiveWatch.Recovering>(_live.State);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(("s1", 1), (Playing.Session.Id, _server.Starts.Count));
        Assert.NotEqual(load, Playing.LoadKey);
    }

    [Fact]
    public void AnHevcPictureThisPcCannotShow_IsAskedForAsH264()
    {
        _server.Capabilities = new TvClientCapabilities(["hevc"]);
        _server.OnStart = (channel, start) => Task.FromResult(Tv.Session("s" + _server.Starts.Count, channel, hevc: start.ClientCapabilities.TakesHevc));
        _live.Watch("c1");
        Assert.True(Playing.Session.IsHevc);
        _live.PlayerFailed(isPicture: true);
        Assert.Equal((false, 2), (Playing.Session.IsHevc, _server.Starts.Count));
        Assert.Equal("s1", _server.Starts[1].Start.ReplaceSessionId);
    }

    [Fact]
    public void AHeartbeatForASessionThatIsGone_FindsOutWhy()
    {
        _live.Watch("c1");
        _server.OnBeat = _ => throw Tv.Problem(410, "tv_session_ended");
        _server.OnRead = id => Task.FromResult(Tv.Session(id, "c1", "ended", endReason: TvEndReasons.Outranked));
        _clock.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(TvEndReasons.Outranked, Assert.IsType<LiveWatch.Ended>(_live.State).Reason);
    }

    [Fact]
    public void AChannelLeftWithNoWord_IsGivenUpAfterAWhile_AndLeavingStopsEverything()
    {
        _live.Watch("c1");
        _live.Unsettled("c2");
        _clock.Advance(LiveSessionController.LeftBehind - TimeSpan.FromSeconds(1));
        Assert.Empty(_server.Stopped);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["s1"], _server.Stopped);
        Assert.IsType<LiveWatch.Idle>(_live.State);

        _live.Watch("c2");
        _live.Dispose();
        Assert.Equal(["s1", "s2"], _server.Stopped);
    }

    [Fact]
    public void TheServerBack_SendsAWaitingRetryAtOnce_UnlessItAskedForTheWait()
    {
        _server.OnStart = (_, _) => throw new HttpRequestException("reset");
        _live.Watch("c1");
        _live.NetworkBack();
        Assert.Equal(2, _server.Starts.Count);

        _server.OnStart = (_, _) => throw Tv.Problem(503, "dependency_unavailable", retryAfter: TimeSpan.FromSeconds(40));
        _live.NetworkBack();
        Assert.Equal(3, _server.Starts.Count);
        _live.NetworkBack();
        Assert.Equal(3, _server.Starts.Count);
    }

    [Theory]
    [InlineData("tv_unsupported_source", null, LiveRefusalKind.Unsupported)]
    [InlineData("tv_source_refused", null, LiveRefusalKind.SourceRefused)]
    [InlineData("tv_stream_stopped", null, LiveRefusalKind.Stopped)]
    [InlineData("permission_denied", null, LiveRefusalKind.Denied)]
    [InlineData("not_found", null, LiveRefusalKind.NotFound)]
    [InlineData("capability_disabled", null, LiveRefusalKind.Disabled)]
    [InlineData("dependency_unavailable", "repeating_clip", LiveRefusalKind.RepeatingClip)]
    [InlineData("something_new", null, LiveRefusalKind.Error)]
    public void ARefusal_IsToldByItsCode(string type, string? code, LiveRefusalKind kind)
    {
        _server.OnStart = (_, _) => throw Tv.Problem(409, type, code);
        _live.Watch("c1");
        Assert.Equal(kind, Refusal.Kind);
        Assert.NotEmpty(LiveText.Of(Refusal).Title);
    }
}
