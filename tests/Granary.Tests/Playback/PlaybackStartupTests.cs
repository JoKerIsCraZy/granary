using Granary.Core.Playback;
using Granary.Tests.Profiles;
using static Granary.Tests.Playback.ServerPlaybackFixture;

namespace Granary.Tests.Playback;

public sealed class PlaybackStartupTests
{
    private const string WatchPath = "api/v2/watch/" + MovieId;
    private const string CapabilitiesPath = "api/v2/playback/capabilities";
    private readonly ServerPlaybackFixture _fixture = new();

    [Fact]
    public async Task WatchAndCapabilitiesOverlapButStartingWaitsForBoth()
    {
        // Without RunContinuationsAsynchronously: SetResult returns once the start has taken the answer and waits again.
        var watch = new TaskCompletionSource<HttpResponseMessage>();
        var capabilities = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Get, WatchPath, () => watch.Task);
        _fixture.Silo.On(HttpMethod.Get, CapabilitiesPath, () => capabilities.Task);

        var starting = _fixture.StartAsync();
        try
        {
            Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, WatchPath));
            Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, CapabilitiesPath));
            Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
            watch.SetResult(await Ok(PlaybackPayloads.WatchStateOk)());
            Assert.False(starting.IsCompleted);
            Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
        }
        finally
        {
            if (!watch.Task.IsCompleted)
            {
                watch.SetResult(await Ok(PlaybackPayloads.WatchStateOk)());
            }
            capabilities.SetResult(await Ok(PlaybackPayloads.CapabilityAvailable)());
        }
        await starting;
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
    }

    [Fact]
    public async Task AWatchFailureStillTakesPrecedenceAndNeverOpensAStream()
    {
        _fixture.Silo.On(HttpMethod.Get, WatchPath, ScriptedSilo.Problem(404, "not_found"));
        _fixture.Silo.On(HttpMethod.Get, CapabilitiesPath, ScriptedSilo.Problem(503, "unavailable"));

        var playback = await _fixture.StartAsync();

        Assert.Equal(ServerPlaybackPhase.Failed, playback.Status.Phase);
        Assert.Equal("This title is no longer available.", playback.Status.Message);
        Assert.False(playback.Status.CanRetry);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
        Assert.Empty(_fixture.Engine.Loaded);
    }

    [Fact]
    public async Task ACompletedWatchCannotStartPlaybackWhenCapabilitiesFail()
    {
        var capabilities = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Get, WatchPath, Ok(PlaybackPayloads.WatchStateOk));
        _fixture.Silo.On(HttpMethod.Get, CapabilitiesPath, () => capabilities.Task);

        var starting = _fixture.StartAsync();
        capabilities.SetResult(await ScriptedSilo.Problem(503, "unavailable")());
        var playback = await starting;

        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, WatchPath));
        Assert.Equal(ServerPlaybackPhase.Failed, playback.Status.Phase);
        Assert.True(playback.Status.CanRetry);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Post, StartPath));
        Assert.Empty(_fixture.Engine.Loaded);
    }

    [Theory]
    [InlineData(false, 8000)]
    [InlineData(true, 4000)]
    public async Task ReadAheadUsesTheDeliveredBitrate(bool transcode, int expected)
    {
        if (transcode)
        {
            _fixture.Silo.On(HttpMethod.Post, StartPath, Created(PlaybackPayloads.TranscodeDecision));
        }
        await _fixture.StartAsync();
        Assert.Equal(expected, Assert.Single(_fixture.Engine.Loaded).BitrateKbps);
    }

    [Fact]
    public async Task LocalStartupTimingsAreReportedOnceAndExcludeStaleLoads()
    {
        _fixture.Silo.On(HttpMethod.Get, WatchPath, () =>
        {
            _fixture.Time.Advance(TimeSpan.FromMilliseconds(20));
            return Ok(PlaybackPayloads.WatchStateOk)();
        });
        _fixture.Silo.On(HttpMethod.Post, StartPath, () =>
        {
            _fixture.Time.Advance(TimeSpan.FromMilliseconds(35));
            return Created(PlaybackPayloads.StartOpaqueIds)();
        });
        await _fixture.StartAsync();
        _fixture.Time.Advance(TimeSpan.FromMilliseconds(10));
        _fixture.Engine.RaiseState(Frame(12) with { LoadId = 9999 });
        Assert.DoesNotContain("Playback startup", _fixture.Logs.All, StringComparison.Ordinal);

        _fixture.Time.Advance(TimeSpan.FromMilliseconds(30));
        _fixture.Engine.RaiseState(Frame(12) with { HasStarted = false });
        _fixture.Time.Advance(TimeSpan.FromMilliseconds(15));
        _fixture.Engine.RaiseState(Frame(12));
        _fixture.Engine.RaiseState(Frame(13));

        string line = Assert.Single(_fixture.Logs.Lines, s => s.Contains("Playback startup", StringComparison.Ordinal));
        Assert.Contains("prepare 20 ms, decision 35 ms, stream 0 ms, open 40 ms, first frame 15 ms, total 110 ms", line, StringComparison.Ordinal);
        Assert.DoesNotContain(Session, line, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", line, StringComparison.Ordinal);
        Assert.Equal(["plan_selected", "first_frame"], _fixture.RouteEvents());
    }
}
