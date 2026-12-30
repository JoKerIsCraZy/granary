using Granary.Core.Abstractions;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Tests.Fakes;

namespace Granary.Tests.ViewModels;

public sealed class PlayerSeekBurstTests
{
    private readonly FakePlaybackEngine _engine = new();
    private readonly FakeServerPlayback _server = new() { DurationSeconds = 1200 };
    private readonly ManualTimeProvider _clock = new();

    private async Task<PlayerViewModel> PlayingAsync(IUiDispatcher? dispatcher = null)
    {
        var player = new PlayerViewModel(_engine, dispatcher ?? new ImmediateDispatcher(), new RecordingNavigation(), () => _server,
            new PlaybackStops(), _clock);
        await player.StartAsync(PlayRequest.Resume("film"));
        _server.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        _engine.RaiseState(Frame(100));
        return player;
    }

    private static PlaybackSnapshot Frame(double seconds) =>
        new(true, false, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(1200), null, HasStarted: true);

    [Fact]
    public async Task RepeatedStepsPreviewImmediatelyAndCommitOnlyTheFinalTarget()
    {
        using var player = await PlayingAsync();
        var committed = new List<double>();
        player.StepCommitted += (_, target) => committed.Add(target);
        player.StepBy(30);
        Assert.Equal(130, player.StepPreviewSeconds);
        _clock.Advance(TimeSpan.FromMilliseconds(190));
        _engine.RaiseState(Frame(101));
        player.StepBy(30);
        player.StepBy(-10);
        Assert.Equal(150, player.StepPreviewSeconds);
        Assert.Equal(101, player.PositionSeconds);
        _clock.Advance(TimeSpan.FromMilliseconds(199));
        Assert.Empty(_server.Seeks);
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal([150d], _server.Seeks);
        Assert.Equal([150d], committed);
        Assert.Null(player.StepPreviewSeconds);

        // A new step while the engine is still catching up starts from the committed target.
        player.StepBy(30);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal([150d, 180d], _server.Seeks);
    }

    [Fact]
    public async Task ReturningToTheOriginDoesNotReloadTheStream()
    {
        using var player = await PlayingAsync();
        player.StepBy(5);
        _engine.RaiseState(Frame(101));
        player.StepBy(-5);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(player.StepPreviewSeconds);
        Assert.Empty(_server.Seeks);
    }

    [Fact]
    public async Task DragReleaseOrAChapterReplacesAnyQueuedStepAndSeeksImmediately()
    {
        using var player = await PlayingAsync();
        player.StepBy(30);
        player.SeekTo(650);
        Assert.Null(player.StepPreviewSeconds);
        Assert.Equal([650d], _server.Seeks);
        player.StepBy(-10);
        player.SeekToChapter(75);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal([650d, 75d], _server.Seeks);
    }

    [Theory]
    [InlineData("leave")]
    [InlineData("failure")]
    [InlineData("ended")]
    [InlineData("reconnect")]
    [InlineData("cancel")]
    [InlineData("replace")]
    public async Task AnOldStepCannotEscapeItsPlayback(string interruption)
    {
        using var player = await PlayingAsync();
        player.StepBy(30);
        switch (interruption)
        {
            case "leave": player.Leave(); break;
            case "failure": _server.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Failed)); break;
            case "ended": _server.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended)); break;
            case "reconnect": _server.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Reconnecting)); break;
            case "cancel": player.CancelStep(); break;
            case "replace": await player.StartAsync(PlayRequest.Resume("other")); break;
        }
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(_server.Seeks);
        Assert.Null(player.StepPreviewSeconds);
    }

    [Fact]
    public async Task ACommitAlreadyOnTheDispatcherCannotOvertakeANewerStep()
    {
        var dispatcher = new HoldingDispatcher();
        using var player = await PlayingAsync(dispatcher);
        dispatcher.Hold = true;
        player.StepBy(30);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        player.StepBy(30);
        dispatcher.Drain();
        Assert.Empty(_server.Seeks);
        Assert.Equal(160, player.StepPreviewSeconds);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        dispatcher.Drain();
        Assert.Equal([160d], _server.Seeks);
    }

    [Fact]
    public async Task AReplacementLoadCancelsAnAlreadyPostedStep()
    {
        var dispatcher = new HoldingDispatcher();
        using var player = await PlayingAsync(dispatcher);
        dispatcher.Hold = true;
        player.StepBy(30);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        _engine.RaiseState(Frame(250) with { LoadId = 42 });
        dispatcher.Drain();
        Assert.Empty(_server.Seeks);
        Assert.Null(player.StepPreviewSeconds);
    }

    [Fact]
    public async Task ADownloadKeepsItsImmediateSteps()
    {
        _server.LocalFile = new PlaybackLocalFile("mkv", 1024, "h264", false, "aac", 2);
        using var player = await PlayingAsync();
        player.StepBy(30);
        Assert.Equal([130d], _server.Seeks);
        Assert.Null(player.StepPreviewSeconds);
    }

    [Fact]
    public async Task AnUnconfirmedTargetExpiresBeforeAnotherBurst()
    {
        using var player = await PlayingAsync();
        player.StepBy(30);
        _clock.Advance(TimeSpan.FromSeconds(4));
        _engine.RaiseState(Frame(104));
        player.StepBy(30);
        Assert.Equal(134, player.StepPreviewSeconds);
    }

    [Fact]
    public async Task ALocalFileKeepsItsImmediateSteps()
    {
        using var player = new PlayerViewModel(_engine, new ImmediateDispatcher(), new RecordingNavigation(), () => _server,
            new PlaybackStops(), _clock);
        await player.StartAsync(PlayRequest.Direct(Path.GetFullPath("movie.mkv")));
        _engine.RaiseState(Frame(100));
        player.StepBy(30);
        Assert.Equal([TimeSpan.FromSeconds(130)], _engine.Seeks);
        Assert.Null(player.StepPreviewSeconds);
    }

    [Fact]
    public async Task AStepBackAfterALocalFilesEnd_StillSeeks()
    {
        using var player = new PlayerViewModel(_engine, new ImmediateDispatcher(), new RecordingNavigation(), () => _server,
            new PlaybackStops(), _clock);
        await player.StartAsync(PlayRequest.Direct(Path.GetFullPath("movie.mkv")));
        _engine.RaiseState(Frame(1200));
        _engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.EndOfFile, null));
        Assert.True(player.IsEnded);

        player.StepBy(-30);

        Assert.Equal([TimeSpan.FromSeconds(1170)], _engine.Seeks);
    }

    [Fact]
    public async Task LargeControllerJumpsUseTheSameWindowAndRespectTheEnds()
    {
        using var player = await PlayingAsync();
        player.StepBy(-300);
        Assert.Equal(0, player.StepPreviewSeconds);
        player.StepBy(300);
        Assert.Equal(300, player.StepPreviewSeconds);
        player.StepTo(1800);
        Assert.Equal(1200, player.StepPreviewSeconds);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal([1200d], _server.Seeks);
    }

    private sealed class HoldingDispatcher : IUiDispatcher
    {
        private readonly Queue<Action> _actions = [];
        public bool Hold { get; set; }
        public bool HasThreadAccess => true;

        public void Post(Action action)
        {
            if (Hold)
            {
                _actions.Enqueue(action);
            }
            else
            {
                action();
            }
        }

        public void Drain()
        {
            while (_actions.TryDequeue(out var action))
            {
                action();
            }
        }
    }
}
