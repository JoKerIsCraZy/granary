using System.Net;
using System.Text.Json;
using Granary.Core.Api.Companion;
using Granary.Core.Api.Playback;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Player.Companion;
using Granary.Tests.Fakes;
using Granary.Tests.Playback;
using Granary.Tests.Profiles;

namespace Granary.Tests.ViewModels.Companion;

/// <summary>A player with the companion beside it, and a server that offers all of it for episode 5 of a season.</summary>
internal sealed class CompanionHarness : IDisposable
{
    private const string Watch = "api/v2/watch/ep-5/";
    public const string Capability = "api/v2/capabilities/watch-companion";
    public const string Lines = Watch + "dialogue/lines";
    public const string Recaps = Watch + "companion";
    public const string Earlier = Watch + "companion/earlier";
    public const string Write = Watch + "companion/recaps";
    public const string Question = Watch + "companion/ask";

    public const string All = """{"state":"available","allowed":true,"recaps":true,"ask":true}""";
    public const string NotAPremiere = """{"state":"empty","reason":"not_a_premiere"}""";
    public const string NotStarted = """{"state":"not_started","language":"en"}""";
    public const string Off = """{"state":"off"}""";
    public const string ReadyPreviously = """
        { "state": "ready", "language": "en", "bullets": [
          { "text": "Ada finds the key.", "episode": { "id": "ep-3", "season": 2, "number": 3 }, "line": { "start_seconds": 330.4, "text": "This opens it." } },
          { "text": "Ben leaves town.", "episode": { "id": "ep-4", "season": 2, "number": 4 } } ] }
        """;

    public CompanionHarness()
    {
        Silo.On(HttpMethod.Get, Capability, Ok(All))
            .On(HttpMethod.Get, Lines, Ok("""
                { "state": "ready", "language": "en", "fallback": false, "lines": [
                  { "start_seconds": 88.5, "text": "Who is there?" }, { "start_seconds": 0.4, "text": "It is me." } ] }
                """))
            .OnUrl(HttpMethod.Get, Recaps, (uri, _) => Ok(RecapsOf(uri.Query))());
        Companion = new WatchCompanionViewModel(new WatchCompanionApi(Silo.Http), Session, new ImmediateDispatcher(), Clock);
        Player = new PlayerViewModel(Engine, new ImmediateDispatcher(), new RecordingNavigation(), () => Playback, new PlaybackStops(), Clock,
            buttons: Buttons);
        Player.AttachCompanion(Companion);
    }

    public ScriptedSilo Silo { get; } = new();

    public FakeSessionManager Session { get; } = new()
    {
        State = SessionState.Ready, ActiveServer = ScriptedSilo.Server, ProfileId = "7", Account = new("1", "alex", "", "user", [], true, false, null),
    };

    public ManualTimeProvider Clock { get; } = new();

    public FakePlaybackEngine Engine { get; } = new();

    public FakeServerPlayback Playback { get; } = new() { DurationSeconds = 3000 };

    public InMemoryPlayerButtons Buttons { get; } = new();

    public PlayerViewModel Player { get; }

    public WatchCompanionViewModel Companion { get; }

    /// <summary>The read of the recaps for a query, as the test has the server answer it.</summary>
    public Func<string, string> RecapsOf { get; set; } = _ => Read(ReadyPreviously);

    public static string Read(string previously, string lastSeason = NotAPremiere, string? soFar = null, bool earlier = false) =>
        $$"""{ "earlier_available": {{(earlier ? "true" : "false")}}, "previously": {{previously}}, "last_season": {{lastSeason}}"""
        + (soFar is null ? " }" : $$""", "so_far": {{soFar}} }""");

    public static Func<Task<HttpResponseMessage>> Ok(string json) => ScriptedSilo.Json(HttpStatusCode.OK, json);

    public static Task Until(Func<bool> condition, string what) => ServerPlaybackFixture.Until(condition, what);

    /// <summary>The server's plan for <paramref name="file"/> plays at <paramref name="at"/>, and the companion is offered.</summary>
    public async Task PlayAsync(double at = 90, string file = "42", bool isOffered = true)
    {
        await Player.StartAsync(PlayRequest.Resume("ep-5"));
        Playback.PlayingFileId = file;
        Playback.AttemptId = "att-1";
        Playback.RaiseSubtitles([], null);
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        At(at);
        if (isOffered)
        {
            await Until(() => Companion.IsOffered, "the companion is offered");
        }
    }

    /// <summary>As <see cref="PlayAsync"/>, with the server's answer about the recaps read.</summary>
    public async Task PlayWithTabsAsync(double at = 90)
    {
        await PlayAsync(at);
        await Until(() => Companion.HasTabs, "the sections are there");
    }

    public void At(double seconds, bool paused = false) => Engine.RaiseState(
        new PlaybackSnapshot(true, paused, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(3000), null, HasStarted: true));

    /// <summary>The viewer pauses at <paramref name="seconds"/> for the 2 s that make it a point, and the server takes the pause's report.</summary>
    public async Task PauseAsync(double seconds, int number = 1)
    {
        At(seconds, paused: true);
        Playback.RaisePause(number);
        Playback.RaiseReport(seconds, number);
        Clock.Advance(TimeSpan.FromSeconds(2));
        await Until(() => Companion.SoFar!.Notice is not null || Companion.SoFar.Events.Count > 0, "the pause is taken");
    }

    public IReadOnlyList<string> Queries(string path) => [.. Silo.SentTo(HttpMethod.Get, path).Select(r => r.Uri.Query)];

    public IReadOnlyList<JsonElement> Bodies(string path) =>
        [.. Silo.SentTo(HttpMethod.Post, path).Select(r => JsonDocument.Parse(r.Body!).RootElement)];

    public void Dispose() => Player.Dispose();
}
