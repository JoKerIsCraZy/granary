using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Fakes;
using Granary.Tests.Playback;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>What the watching tests build their answers from.</summary>
internal static class Tv
{
    public static readonly DateTimeOffset Start = ManualTimeProvider.DefaultStart;

    public static TvProgram Program(string id, DateTimeOffset start, DateTimeOffset end, string? title = null) =>
        TvPayloads.Page(TvPayloads.OnNowPage([TvPayloads.Item(TvPayloads.Channel("c"), TvPayloads.Program(id, title ?? id, start, end))], start)).Items[0].Now!.Program;

    /// <summary>A scheduled channel in <paramref name="program"/>, <paramref name="at"/> seconds into its file.</summary>
    public static TvTune OnAir(DateTimeOffset now, TvProgram program, double at = 600, string? file = null, string? item = "movie:1") =>
        new("on_air", now, "scheduled", TvPayloads.Revision, file ?? "file-" + program.Id, item, at, program.EndAt, program);

    public static TvTune Live(DateTimeOffset now, TvProgram? program = null) => new("session_required", now, "live", TvPayloads.Revision, Program: program);

    public static TvLiveSession Session(string id, string channelId, string state = "ready", int window = 1800, string? endReason = null, bool hevc = false,
        TvLiveRefusal? refusal = null) =>
        new(id, channelId, state, $"/api/v2/tv/live/s/token-{id}/master.m3u8", 15, window, EndReason: endReason, Refusal: refusal,
            Playback: hevc ? new TvLivePlayback("direct", new TvLiveVideo("hevc")) : null);

    /// <summary>A problem of the server's, as a failed request raises it.</summary>
    public static SiloApiException Problem(int status, string type, string? code = null, TimeSpan? retryAfter = null) =>
        new(status, new ApiProblem(ApiProblem.TypeOrigin + type, type, status, null, null, code is null ? null : [new ProblemError(null, code, null)]), retryAfter);
}

/// <summary>Answers for a server's live sessions; every start is ready at once unless the test says otherwise.</summary>
internal sealed class FakeLiveServer : ILiveSessionServer
{
    public List<(string Channel, TvLiveSessionStart Start)> Starts { get; } = [];

    public List<string> Reads { get; } = [];

    public List<(string Id, bool IsPaused, LiveStalls Stalls)> Beats { get; } = [];

    public List<string> Stopped { get; } = [];

    public List<string> WithoutHevc { get; } = [];

    public Func<string, TvLiveSessionStart, Task<TvLiveSession>>? OnStart { get; set; }

    public Func<string, Task<TvLiveSession>>? OnRead { get; set; }

    public Func<string, Task<TvLiveSession>>? OnBeat { get; set; }

    /// <summary>What follows a refusal; the refusal itself by default.</summary>
    public Func<LiveRefusal, bool, LiveRefusal?> Follows { get; set; } = (refusal, _) => refusal;

    public TvClientCapabilities Capabilities { get; set; } = TvClientCapabilities.None;

    public Task Stopping => Task.CompletedTask;

    public Task<string> GetInstallationIdAsync(CancellationToken cancellationToken) => Task.FromResult("inst");

    public Task<TvClientCapabilities> GetCapabilitiesAsync(string channelId, CancellationToken cancellationToken) =>
        Task.FromResult(WithoutHevc.Contains(channelId) ? TvClientCapabilities.None : Capabilities);

    public Task<TvLiveSession> StartAsync(string channelId, TvLiveSessionStart start, CancellationToken cancellationToken)
    {
        Starts.Add((channelId, start));
        return OnStart?.Invoke(channelId, start) ?? Task.FromResult(Tv.Session("s" + Starts.Count, channelId));
    }

    public Task<TvLiveSession> ReadAsync(string sessionId, CancellationToken cancellationToken)
    {
        Reads.Add(sessionId);
        return OnRead?.Invoke(sessionId) ?? Task.FromResult(Tv.Session(sessionId, Channel(sessionId)));
    }

    public Task<TvLiveSession> SendHeartbeatAsync(string sessionId, bool isPaused, LiveStalls stalls, CancellationToken cancellationToken)
    {
        Beats.Add((sessionId, isPaused, stalls));
        return OnBeat?.Invoke(sessionId) ?? Task.FromResult(Tv.Session(sessionId, Channel(sessionId)));
    }

    public void Stop(string sessionId) => Stopped.Add(sessionId);

    public void HevcFailed(string channelId) => WithoutHevc.Add(channelId);

    public LiveRefusal? AfterRefusal(string channelId, LiveRefusal refusal, bool tookHevc) => Follows(refusal, tookHevc);

    // The sessions are numbered in the order of the starts.
    private string Channel(string sessionId) => Starts[int.Parse(sessionId.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture) - 1].Channel;
}

/// <summary>What a watched channel is made of, for a test to look at and steer.</summary>
internal sealed class FakeChannelParts(ManualTimeProvider clock, LiveTvClock serverClock, Func<string, string?>? playlist = null) : IChannelParts
{
    public LogSink Logs { get; } = new();

    public FakeLiveServer Server { get; } = new();

    public FakePlaybackEngine Engine { get; } = new();

    public FakeMediaProxy Proxy { get; } = new();

    public List<LiveChannelPlayback> Lives { get; } = [];

    public List<LiveChannelSource> Sources { get; } = [];

    public List<FakeServerPlayback> Programs { get; } = [];

    public FakeServerPlayback Program => Programs[^1];

    public ILiveSessionServer Sessions(Uri server, string profileId, Func<Task<int?>> maxBitrateKbps) => Server;

    public LiveChannelPlayback Live(LiveChannelSource source)
    {
        Sources.Add(source);
        var live = new LiveChannelPlayback(source, Engine, Proxy, new LivePlaylistReader(new PlaylistClients(playlist ?? (_ => null)), Logs.For<LivePlaylistReader>()),
            serverClock, new ImmediateDispatcher(), clock, Logs.For<LiveChannelPlayback>());
        Lives.Add(live);
        return live;
    }

    IServerPlayback IChannelParts.Program()
    {
        var playback = new FakeServerPlayback();
        Programs.Add(playback);
        return playback;
    }
}

/// <summary>The player as a channel sees it: it starts what it is given, and records what it was asked.</summary>
internal sealed class FakeChannelPlayer : IChannelPlayer
{
    public List<(IServerPlayback Playback, PlayRequest Request)> Played { get; } = [];

    public int Stops { get; private set; }

    public List<double> SeekedTo { get; } = [];

    public List<PlaybackNotice> Notices { get; } = [];

    public int Closed { get; private set; }

    public void Play(IServerPlayback playback, PlayRequest request)
    {
        Played.Add((playback, request));
        _ = playback.StartAsync(request, CancellationToken.None);
    }

    public void StopPicture()
    {
        Stops++;
        _ = Played[^1].Playback.StopAsync();
    }

    public void PlayFrom(double seconds) => SeekedTo.Add(seconds);

    public void Say(PlaybackNotice notice) => Notices.Add(notice);

    public List<LiveTvGuideRouteParameter> Guides { get; } = [];

    public void ShowGuide(LiveTvGuideRouteParameter guide) => Guides.Add(guide);

    public void Close() => Closed++;
}

/// <summary>Answers the reads of a live playlist by address; null is a playlist that cannot be read.</summary>
internal sealed class PlaylistClients(Func<string, string?> playlist) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(new Handler(playlist));

    private sealed class Handler(Func<string, string?> playlist) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(playlist(request.RequestUri!.AbsolutePath) is { } text
                ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(text) }
                : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }
}
