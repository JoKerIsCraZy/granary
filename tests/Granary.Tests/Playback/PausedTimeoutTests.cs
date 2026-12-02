using System.Net;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using static Granary.Tests.Playback.ServerPlaybackFixture;

namespace Granary.Tests.Playback;

/// <summary>
/// A session the server ended because it stayed paused too long (protocol v3 §6.3, <c>paused_timeout_v1</c>): the player
/// leaves with its own notice, as Silo's apps do, and never starts the session again.
/// </summary>
public sealed class PausedTimeoutTests
{
    private const string PausedTimeout = "playback_session_paused_timeout";
    private const string TicketPath = "api/v2/playback/sessions/" + Session + "/control/ws-ticket";

    private readonly ServerPlaybackFixture _fixture = new();

    private static void AssertLeftPausedTooLong(ServerPlayback playback)
    {
        Assert.Equal(ServerPlaybackPhase.Failed, playback.Status.Phase);
        Assert.False(playback.Status.CanRetry);
        Assert.Equal("Playback stopped because it was paused for too long.", playback.Status.Message);
        Assert.Equal(ServerPlayback.PausedTimeoutText, playback.Status.Message);
    }

    [Fact]
    public void TheStart_ListsPausedTimeout_SoTheServerSaysWhyItEnded() =>
        Assert.Contains(PlaybackFeatures.PausedTimeoutV1, PlaybackRequests.Report.ClientFeatures);

    [Fact]
    public async Task TheStartAndItsReplans_SendPausedTimeout()
    {
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, Ok(PlaybackPayloads.StartOpaqueIds));
        var playback = await _fixture.PlayingAsync();
        _fixture.Engine.RaiseState(Frame(700));
        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "connection reset"));
        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(1));
        await playback.Recovery;

        Assert.Contains("paused_timeout_v1",
            _fixture.Body(HttpMethod.Post, StartPath).GetProperty("client_features").EnumerateArray().Select(f => f.GetString()));
        Assert.Contains("paused_timeout_v1",
            _fixture.Body(HttpMethod.Post, ReplanPath).GetProperty("client_features").EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public async Task AProgressReport_LeavesWithThePausedNotice_AndStartsNothing()
    {
        _fixture.Silo.On(HttpMethod.Post, ProgressPath, ScriptedSilo.Problem(410, PausedTimeout));
        var playback = await _fixture.PlayingAsync();

        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(10));
        await Until(() => playback.Status.Phase == ServerPlaybackPhase.Failed, "the end");

        AssertLeftPausedTooLong(playback);
        Assert.Equal(1, _fixture.Engine.Stops);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
    }

    [Fact]
    public async Task AnAdministratorsEnd_StillSaysSo()
    {
        _fixture.Silo.On(HttpMethod.Post, ProgressPath, ScriptedSilo.Problem(410, "playback_session_ended"));
        var playback = await _fixture.PlayingAsync();

        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(10));
        await Until(() => playback.Status.Phase == ServerPlaybackPhase.Failed, "the end");

        Assert.Equal(ServerPlayback.AdminEndedText, playback.Status.Message);
    }

    [Fact]
    public async Task AReconnect_LeavesWithThePausedNotice_AndStartsNothing()
    {
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, ScriptedSilo.Problem(410, PausedTimeout));
        var playback = await _fixture.PlayingAsync();
        _fixture.Engine.RaiseState(Frame(700));

        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "connection reset"));
        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(1));
        await playback.Recovery;

        AssertLeftPausedTooLong(playback);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
    }

    [Fact]
    public async Task AFailureRecovery_LeavesWithThePausedNotice()
    {
        // The stream never shows a frame: the player asks for another plan.
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, ScriptedSilo.Problem(410, PausedTimeout));
        var playback = await _fixture.StartAsync();

        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(90));
        await playback.Recovery;

        Assert.Equal("failure_recovery", _fixture.Body(HttpMethod.Post, ReplanPath).GetProperty("operation").GetString());
        AssertLeftPausedTooLong(playback);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
    }

    [Fact]
    public async Task ASeekReanchor_LeavesWithThePausedNotice()
    {
        _fixture.Silo.On(HttpMethod.Post, StartPath, Created(PlaybackPayloads.TranscodeDecision));
        _fixture.Silo.On(HttpMethod.Post, OtherReplanPath, ScriptedSilo.Problem(410, PausedTimeout));
        var playback = await _fixture.StartAsync();
        _fixture.Engine.RaiseState(Frame(2));

        playback.Seek(100);
        await playback.Recovery;

        Assert.Equal("seek_reanchor", _fixture.Body(HttpMethod.Post, OtherReplanPath).GetProperty("operation").GetString());
        AssertLeftPausedTooLong(playback);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
    }

    [Fact]
    public async Task AQualityChange_LeavesWithThePausedNotice()
    {
        _fixture.Silo.On(HttpMethod.Post, StartPath, Created(ServerPlaybackSettingsTests.Transcode("720p-medium")));
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, ScriptedSilo.Problem(410, PausedTimeout));
        var playback = await _fixture.StartAsync();
        _fixture.Engine.RaiseState(Frame(30));

        playback.SelectQuality("1080p-high");
        await playback.Recovery;

        AssertLeftPausedTooLong(playback);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
    }

    // The control lane's ticket: only the paused timeout's 410 leaves, as in Silo's apps and web player. The server refuses a
    // ticket with playback_session_ended for every stopped attempt, an expiry the next progress report renews included.

    private readonly List<FakeRealtimeSocket> _sockets = [];

    private void WithLane(params Func<Task<HttpResponseMessage>>[] tickets)
    {
        _fixture.Silo.On(HttpMethod.Post, TicketPath, tickets);
        _fixture.ControlLane = new PlaybackControlLane(new PlaybackControlApi(_fixture.Silo.Http), () =>
        {
            var socket = new FakeRealtimeSocket();
            _sockets.Add(socket);
            return socket;
        }, _fixture.Time, _fixture.Logs.For<PlaybackControlLane>());
    }

    [Fact]
    public async Task ATicketRefusedForThePausedTimeout_LeavesWithItsNotice_AndIsNotAskedForAgain()
    {
        // The lane lost its connection during the pause; the ticket for the next one learns how the session ended.
        WithLane(ScriptedSilo.Json(HttpStatusCode.OK,
            """{ "ticket": "t0k3n", "expires_in": 30, "max_connection_seconds": 14400, "protocol": "silo.playback-control.v2" }"""),
            ScriptedSilo.Problem(410, PausedTimeout));
        var playback = await _fixture.PlayingAsync();
        await Until(() => _sockets.Count == 1 && _sockets[0].Sent.Count == 1, "the lane's hello");

        _sockets[0].Close();
        await Until(() => _fixture.Time.NextDue is { } due && due <= TimeSpan.FromMilliseconds(500), "the wait before coming back");
        await _fixture.AdvanceAsync(TimeSpan.FromMilliseconds(500));
        await Until(() => playback.Status.Phase == ServerPlaybackPhase.Failed, "the end");
        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(60));

        AssertLeftPausedTooLong(playback);
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Post, TicketPath).Count);
        Assert.Single(_sockets);
    }

    [Fact]
    public async Task AReplacementStartAnsweredAfterThePausedTimeout_IsEnded_NotPlayed()
    {
        // The session did not survive an outage, so a new one is started; while the server answers that start, the old
        // session's next ticket says it ended for the pause. The new session is ended at once instead of played.
        WithLane(ScriptedSilo.Json(HttpStatusCode.OK,
            """{ "ticket": "t0k3n", "expires_in": 30, "max_connection_seconds": 14400, "protocol": "silo.playback-control.v2" }"""),
            ScriptedSilo.Problem(410, PausedTimeout));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string replacement = PlaybackPayloads.StartOpaqueIds.Replace(Session, OtherSession, StringComparison.Ordinal);
        _fixture.Silo.On(HttpMethod.Post, StartPath, Created(PlaybackPayloads.StartOpaqueIds), async () =>
        {
            await gate.Task;
            return await Created(replacement)();
        });
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, ScriptedSilo.Problem(404, "not_found"));
        _fixture.Silo.On(HttpMethod.Delete, OtherStopPath, Ok(PlaybackPayloads.StopCompleted));
        var playback = await _fixture.PlayingAsync();
        await Until(() => _sockets.Count == 1 && _sockets[0].Sent.Count == 1, "the lane's hello");
        int loads = _fixture.Engine.Loaded.Count;
        _fixture.Engine.RaiseState(Frame(700));
        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "connection reset"));
        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(1));
        await Until(() => _fixture.Silo.SentTo(HttpMethod.Post, StartPath).Count == 2, "the replacement start");

        _sockets[0].Close();
        await Until(() => _fixture.Time.NextDue is { } due && due <= TimeSpan.FromMilliseconds(500), "the wait before coming back");
        await _fixture.AdvanceAsync(TimeSpan.FromMilliseconds(500));
        await Until(() => playback.Status.Phase == ServerPlaybackPhase.Failed, "the end");
        gate.SetResult();
        await Until(() => _fixture.Silo.SentTo(HttpMethod.Delete, OtherStopPath).Count == 1, "the replacement's stop");

        AssertLeftPausedTooLong(playback);
        Assert.Equal(loads, _fixture.Engine.Loaded.Count);
    }

    [Fact]
    public async Task AReplacementStartRefusedForANewInstallationAfterThePausedTimeout_IsNotTriedAgain()
    {
        // As above, but the server answers the replacement start with a new installation: playback has ended for the
        // pause meanwhile, so nothing is started again and the pause's notice stays.
        WithLane(ScriptedSilo.Json(HttpStatusCode.OK,
            """{ "ticket": "t0k3n", "expires_in": 30, "max_connection_seconds": 14400, "protocol": "silo.playback-control.v2" }"""),
            ScriptedSilo.Problem(410, PausedTimeout));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string replacement = PlaybackPayloads.StartOpaqueIds.Replace(Session, OtherSession, StringComparison.Ordinal);
        _fixture.Silo.On(HttpMethod.Post, StartPath, Created(PlaybackPayloads.StartOpaqueIds), async () =>
        {
            await gate.Task;
            return await ScriptedSilo.Problem(409, "installation_changed")();
        }, Created(replacement));
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, ScriptedSilo.Problem(404, "not_found"));
        _fixture.Silo.On(HttpMethod.Delete, OtherStopPath, Ok(PlaybackPayloads.StopCompleted));
        var playback = await _fixture.PlayingAsync();
        await Until(() => _sockets.Count == 1 && _sockets[0].Sent.Count == 1, "the lane's hello");
        int loads = _fixture.Engine.Loaded.Count;
        _fixture.Engine.RaiseState(Frame(700));
        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "connection reset"));
        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(1));
        await Until(() => _fixture.Silo.SentTo(HttpMethod.Post, StartPath).Count == 2, "the replacement start");

        _sockets[0].Close();
        await Until(() => _fixture.Time.NextDue is { } due && due <= TimeSpan.FromMilliseconds(500), "the wait before coming back");
        await _fixture.AdvanceAsync(TimeSpan.FromMilliseconds(500));
        await Until(() => playback.Status.Phase == ServerPlaybackPhase.Failed, "the end");
        gate.SetResult();
        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(1));

        AssertLeftPausedTooLong(playback);
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Post, StartPath).Count);
        Assert.Equal(loads, _fixture.Engine.Loaded.Count);
    }

    [Fact]
    public async Task ATicketRefusedAsEnded_DoesNotLeave_AndIsAskedForAgain()
    {
        WithLane(ScriptedSilo.Problem(410, "playback_session_ended"), ScriptedSilo.Json(HttpStatusCode.OK,
            """{ "ticket": "t0k3n", "expires_in": 30, "max_connection_seconds": 14400, "protocol": "silo.playback-control.v2" }"""));
        var playback = await _fixture.PlayingAsync();
        // The lane's retry (1 s) is the only timer due this soon; the progress report waits 10 s.
        await Until(() => _fixture.Silo.SentTo(HttpMethod.Post, TicketPath).Count == 1
            && _fixture.Time.NextDue is { } due && due <= TimeSpan.FromSeconds(1), "the refusal's retry");

        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(1));
        await Until(() => _sockets.Count == 1, "the lane");

        Assert.Equal(ServerPlaybackPhase.Playing, playback.Status.Phase);
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Post, TicketPath).Count);
        await playback.StopAsync();
        await playback.DisposeAsync();
    }
}
