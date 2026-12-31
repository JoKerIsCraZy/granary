using System.Net;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Playback;
using Granary.Core.Servers;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>
/// Live TV with a lineup of channels c1 … c30 to watch: those in <see cref="Scheduled"/> are in a program of the library, the others
/// are live. Each has a program from <see cref="LiveTvHarness"/>'s lineup, when the test fills it.
/// </summary>
internal sealed class WatchHarness : IDisposable
{
    public WatchHarness()
    {
        Tv = new LiveTvHarness();
        Lineup = new TvLineup(Tv.Library.Silo, 30);
        Parts = new FakeChannelParts(Tv.Clock, Tv.ServerClock);
        ScreenLogos = new LiveTvScreenLogos(Tv.Settings, Tv.Library.Logs.For<LiveTvScreenLogos>());
        Last = new LastTvChannel(Tv.Settings, Tv.Library.Logs.For<LastTvChannel>());
        Recovery = new ServerRecovery(Tv.Library.Logs.For<ServerRecovery>());
        for (int number = 1; number <= 30; number++)
        {
            string id = $"c{number}";
            Tv.Library.Silo.OnUrl(HttpMethod.Post, $"api/v2/tv/channels/{id}/tune", (_, _) => TuneAsync(id));
            Tv.Library.Silo.OnUrl(HttpMethod.Put, $"api/v2/tv/favorites/{id}", (_, _) => FavoriteAsync());
        }
        Tv.Fill(30);
    }

    public LiveTvHarness Tv { get; }

    public TvLineup Lineup { get; }

    public FakeChannelParts Parts { get; }

    public FakeLiveServer Server => Parts.Server;

    public FakeChannelPlayer Player { get; } = new();

    public LiveTvScreenLogos ScreenLogos { get; }

    public LastTvChannel Last { get; }

    public ServerRecovery Recovery { get; }

    public PlaybackStops Stops { get; } = new();

    public ManualTimeProvider Clock => Tv.Clock;

    /// <summary>The channels in a program of the library.</summary>
    public HashSet<string> Scheduled { get; } = [];

    public HashSet<string> Gone { get; } = [];

    /// <summary>What a channel's tune answers instead.</summary>
    public Dictionary<string, Func<Task<HttpResponseMessage>>> Tunes { get; } = [];

    public List<string> Tuned { get; } = [];

    public bool RefusesFavorites { get; set; }

    public ChannelWatchViewModel Create() => new(Tv.Library.Session, Tv.Api, Tv.Feature, Tv.Changes, Tv.ServerClock, Tv.TimeZone, ScreenLogos, Last, Tv.Choices,
        new PlaybackPreferencesReader(new Granary.Core.Api.Settings.SettingsApi(Tv.Library.Silo.Http), Tv.Library.Logs.For<PlaybackPreferencesReader>()),
        Parts, Stops, Recovery, new ImmediateDispatcher(), Clock, Tv.Library.Logs.For<ChannelWatchViewModel>());

    public ChannelWatchViewModel Open(string? channelId)
    {
        var watch = Create();
        watch.Open(channelId, Player);
        return watch;
    }

    /// <summary>A live channel's first picture.</summary>
    public void ShowLivePicture() => Parts.Engine.RaiseState(PlaybackSnapshot.Idle with
    {
        IsLoaded = true, HasStarted = true, Position = TimeSpan.FromSeconds(0.1), Buffered = BufferedRanges.Of([new BufferedRange(0, 6)]),
    });

    /// <summary>The stream has captions from now on.</summary>
    public void ShowCaptions()
    {
        Parts.Engine.SubtitleTracks.Add(new EngineSubtitleTrack(1, "en", null, "eia_608", false, false));
        Clock.Advance(TimeSpan.FromSeconds(3));
        Parts.Engine.RaiseState(Parts.Engine.Current with { Position = TimeSpan.FromSeconds(3), Buffered = BufferedRanges.Of([new BufferedRange(0, 9)]) });
    }

    public void Dispose() => Tv.Dispose();

    private Task<HttpResponseMessage> TuneAsync(string id)
    {
        Tuned.Add(id);
        if (Tunes.TryGetValue(id, out var answer))
        {
            return answer();
        }
        if (Gone.Contains(id))
        {
            return ScriptedSilo.Problem(404, "not_found")();
        }
        string at = Clock.GetUtcNow().UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        string number = id[1..];
        // As the guide has it: a program that began ten minutes before the test and lasts an hour.
        string program = TvPayloads.Program("p" + number, "Program " + number, ManualTimeProvider.DefaultStart.AddMinutes(-10), ManualTimeProvider.DefaultStart.AddMinutes(50));
        program = program["{\"program\": ".Length..^2];
        double position = (Clock.GetUtcNow() - ManualTimeProvider.DefaultStart).TotalSeconds + 600;
        return ScriptedSilo.Json(HttpStatusCode.OK, Scheduled.Contains(id)
            ? $$"""
              {"status": "on_air", "server_time": "{{at}}", "mode": "scheduled", "lineup_revision": "{{TvPayloads.Revision}}", "file_id": "file-{{number}}",
               "media_item_id": "movie:{{number}}", "start_position_seconds": {{position.ToString(System.Globalization.CultureInfo.InvariantCulture)}},
               "slot_end_at": "{{ManualTimeProvider.DefaultStart.AddMinutes(50).UtcDateTime:O}}", "program": {{program}} }
              """
            : $$"""{"status": "session_required", "server_time": "{{at}}", "mode": "live", "lineup_revision": "{{TvPayloads.Revision}}", "program": {{program}} }""")();
    }

    private Task<HttpResponseMessage> FavoriteAsync() => RefusesFavorites
        ? ScriptedSilo.Problem(500, "internal_error")()
        : ScriptedSilo.NoContent()();
}
