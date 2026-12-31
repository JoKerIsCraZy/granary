using System.Net;
using System.Text.Json;
using Granary.Core.Api.LiveTv;
using Granary.Core.Api.Playback;
using Granary.Core.LiveTv.Watch;
using Granary.Tests.Playback;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>The requests of a watched channel, against the server's own contract fixtures (silo-server <c>tv_tune_*</c>, <c>tv_live_session_*</c>).</summary>
public sealed class LiveSessionServerTests : IDisposable
{
    private const string Tune = "api/v2/tv/channels/ch-104/tune";
    private const string Start = "api/v2/tv/channels/ch-104/session";
    private const string Session = "api/v2/tv/sessions/session-7";

    /// <summary>tv_live_session_ready.json, without what Granary does not read.</summary>
    private const string Ready = """
        {"id": "session-7", "channel_id": "ch-104", "mode": "live", "state": "ready", "expires_at": "2026-01-02T09:00:45.000Z",
         "heartbeat_interval_seconds": 15, "master_url": "/api/v2/tv/live/s/grant-session-7/master.m3u8", "delivery": "hls",
         "timeshift_window_seconds": 1800, "window_start": "2026-01-02T08:50:00.000Z", "live_offset_seconds": 12, "quick_start": false,
         "inventory": {"captions": ["CC1"]},
         "playback": {"method": "transcode", "video": {"action": "transcode", "codec": "h264", "width": 1920, "height": 1080}, "reasons": []}}
        """;

    private readonly LiveTvHarness _harness = new();
    private readonly FakeDeviceProbe _device = new();
    private int? _limit;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ScriptedSilo Silo => _harness.Library.Silo;

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task ATune_SaysWhichFileAndWhere_OrThatNothingIsOn()
    {
        Silo.On(HttpMethod.Post, Tune, ScriptedSilo.Json(HttpStatusCode.OK, """
            {"status": "on_air", "mode": "scheduled", "server_time": "2026-01-02T18:04:05.000Z", "lineup_revision": "3f6c1d0a9b8e4c57a1d2e3f405162738",
             "file_id": "4217", "media_item_id": "episode:the-long-voyage-s02e05", "start_position_seconds": 2045, "slot_end_at": "2026-01-02T19:00:00.000Z",
             "program": {"id": "prog-1", "channel_id": "ch-104", "start_at": "2026-01-02T17:30:00.000Z", "end_at": "2026-01-02T19:00:00.000Z",
              "title": "The Long Voyage", "kind": "series", "categories": ["Drama"], "is_live": false, "is_new": false}}
            """));
        var tune = await _harness.Api.TuneAsync(ScriptedSilo.Base, "ch-104", Token);
        Assert.Equal((true, false, "4217", 2045.0, "prog-1"), (tune.IsOnAir, tune.NeedsSession, tune.FileId, tune.StartPositionSeconds, tune.Program?.Id));
        Assert.Null(Assert.Single(Silo.SentTo(HttpMethod.Post, Tune)).Body);
    }

    [Fact]
    public async Task ASession_IsStarted_KeptAndStopped_ForTheProfileThatWatches()
    {
        Silo.On(HttpMethod.Get, "api/v2/playback/capabilities", ScriptedSilo.Json(HttpStatusCode.OK, PlaybackPayloads.CapabilityAvailable));
        Silo.On(HttpMethod.Post, Start, ScriptedSilo.Json(HttpStatusCode.Created, Ready));
        Silo.On(HttpMethod.Get, Session, ScriptedSilo.Json(HttpStatusCode.OK, Ready));
        Silo.On(HttpMethod.Post, Session + "/heartbeat", ScriptedSilo.Json(HttpStatusCode.OK, Ready));
        Silo.On(HttpMethod.Delete, Session, ScriptedSilo.NoContent());
        var server = await CreateAsync();

        string installation = await server.GetInstallationIdAsync(Token);
        Assert.NotEmpty(installation);
        var session = await server.StartAsync("ch-104", new TvLiveSessionStart(installation, "player", "attempt", TvClientCapabilities.None, "session-6"), Token);
        Assert.Equal(("ready", 1800, 12, false), (session.State, session.TimeshiftWindowSeconds, session.LiveOffsetSeconds, session.IsHevc));
        var body = JsonDocument.Parse(Silo.SentTo(HttpMethod.Post, Start)[0].Body!).RootElement;
        Assert.Equal(("attempt", "player", "session-6"),
            (body.GetProperty("attempt_id").GetString(), body.GetProperty("player_instance_id").GetString(), body.GetProperty("replace_session_id").GetString()));
        // The base values are not declared at all.
        Assert.Equal("{}", body.GetProperty("client_capabilities").GetRawText());

        await server.ReadAsync("session-7", Token);
        await server.SendHeartbeatAsync("session-7", isPaused: true, new LiveStalls(2, TimeSpan.FromSeconds(3)), Token);
        // This server takes no reports of stalls.
        Assert.Equal("""{"is_paused":true}""", Silo.SentTo(HttpMethod.Post, Session + "/heartbeat")[0].Body);
        server.Stop("session-7");
        await server.Stopping;
        Assert.Single(Silo.SentTo(HttpMethod.Delete, Session));

        // Nothing goes out as another profile.
        Silo.ActingProfile = () => "8";
        await Assert.ThrowsAsync<Granary.Core.Api.ProfileChangedException>(() => server.ReadAsync("session-7", Token));
    }

    [Fact]
    public async Task AStopTheServerDoesNotAnswer_FailsNothing()
    {
        Silo.On(HttpMethod.Delete, Session, ScriptedSilo.Problem(404, "not_found"));
        var server = await CreateAsync();
        server.Stop("session-7");
        await server.Stopping;
    }

    [Fact]
    public async Task Hevc_IsOfferedOnlyWhereServerAndGpuHaveIt_WithinTheViewersLimit()
    {
        var plain = await CreateAsync();
        Assert.False((await plain.GetCapabilitiesAsync("c1", Token)).TakesHevc);

        var server = await CreateAsync(TvPayloads.Available.Replace("\"live_hevc\": false", "\"live_hevc\": true"));
        _limit = 8000;
        var takes = await server.GetCapabilitiesAsync("c1", Token);
        Assert.Equal((true, 8_000_000), (takes.TakesHevc, takes.MaxBitrate));
        server.HevcFailed("c1");
        Assert.False((await server.GetCapabilitiesAsync("c1", Token)).TakesHevc);
        Assert.True((await server.GetCapabilitiesAsync("c2", Token)).TakesHevc);

        _device.Facts = _device.Facts with { HardwareTenBitVideoCodecs = [] };
        Assert.False((await server.GetCapabilitiesAsync("c2", Token)).TakesHevc);
    }

    [Fact]
    public void AStreamsAddress_IsInNoTextOfItsSession()
    {
        var session = JsonSerializer.Deserialize(Ready, LiveTvJsonContext.Default.TvLiveSession)!;
        Assert.DoesNotContain("grant-session-7", $"{session} {new LiveWatch.Playing("c1", session, "k")}", StringComparison.Ordinal);
    }

    private async Task<LiveSessionServer> CreateAsync(string? capabilities = null)
    {
        _harness.Library.Answer(LiveTvHarness.Capabilities, capabilities ?? TvPayloads.Available);
        await _harness.Feature.RefreshAsync(force: true, Token);
        return new LiveSessionServer(_harness.Api, new PlaybackApi(Silo.Http), _device, new LiveHevcMarks(_harness.Clock), _harness.Feature,
            _harness.Library.Logs.For<LiveSessionServer>(), ScriptedSilo.Base, "7", () => Task.FromResult(_limit));
    }
}
