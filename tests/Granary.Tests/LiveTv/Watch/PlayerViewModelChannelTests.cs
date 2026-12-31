using Granary.Core.Abstractions;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>The player while it is a TV set: what a title has and a channel does not, and what the buttons do instead.</summary>
public sealed class PlayerViewModelChannelTests : IDisposable
{
    private readonly WatchHarness _tv = new();
    private readonly List<FakeServerPlayback> _titles = [];
    private readonly PlayerViewModel _player;

    public PlayerViewModelChannelTests()
    {
        _player = new PlayerViewModel(_tv.Parts.Engine, new ImmediateDispatcher(), _tv.Tv.Library.Navigation, () =>
        {
            _titles.Add(new FakeServerPlayback { Title = "Heat", DurationSeconds = 6000 });
            return _titles[^1];
        }, _tv.Stops, _tv.Clock, channels: _tv.Create);
    }

    private FakePlaybackEngine Engine => _tv.Parts.Engine;

    public void Dispose()
    {
        _player.Dispose();
        _tv.Dispose();
    }

    [Fact]
    public async Task ALiveChannel_HasNoTimeToSeekTo_AndItsButtonsMoveItBehindLive()
    {
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.ShowLivePicture();
        Assert.True(_player.IsChannel);
        Assert.Equal((PlayerPhase.Playing, "3 Channel 3 · Program 3"), (_player.Phase, _player.Title));
        Assert.Equal((false, 0.0), (_player.CanSeek, _player.DurationSeconds));

        _player.SeekTo(30);
        Assert.Empty(Engine.Seeks);
        _player.TogglePauseCommand.Execute(null);
        Assert.True(Engine.PauseRequests[^1]);
        Assert.False(_player.Channel!.IsAtLive);
        _player.TogglePauseCommand.Execute(null);
        Assert.False(Engine.PauseRequests[^1]);
    }

    [Fact]
    public async Task AScheduledProgram_IsNotSeekedPastWhereTheChannelIs_AndItsMarkedPartsPlay()
    {
        _tv.Scheduled.Add("c3");
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.Parts.Program.DurationSeconds = 3600;
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        _tv.Parts.Program.RaiseMarkers([new PlaybackMarker(WatchMarkerKinds.Intro, 595, 700)]);
        At(600);
        Assert.True(_player.CanSeek);
        Assert.False(_player.HasSkipPrompt);

        _player.SeekTo(3000);
        Assert.InRange(_tv.Parts.Program.Seeks[^1], 600, 602);
        _player.SeekTo(100);
        Assert.Equal(100, _tv.Parts.Program.Seeks[^1]);
    }

    [Fact]
    public async Task AChangeOfChannel_LeavesThePlayerOpen_AndEndsWhatPlayed()
    {
        _tv.Scheduled.Add("c3");
        await _player.StartAsync(PlayRequest.Channel("c3"));
        var program = _tv.Parts.Program;
        program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        _player.Channel!.ChannelUpCommand.Execute(null);
        Assert.Equal((1, "c4"), (program.Stops, _player.Channel.ChannelId));
        _tv.ShowLivePicture();
        Assert.Equal((PlayerPhase.Playing, "4 Channel 4 · Program 4"), (_player.Phase, _player.Title));
        Assert.False(_player.HasLeft);
    }

    [Fact]
    public async Task AProgramThatFails_IsTheChannelsToSay_NotThePlayers()
    {
        _tv.Scheduled.Add("c3");
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, "Busy", CanRetry: true));
        Assert.NotEqual(PlayerPhase.Failed, _player.Phase);
        Assert.True(_player.Channel!.Cover!.IsBusy);
    }

    [Fact]
    public async Task ATitlePlayedAfterAChannel_IsATitleAgain()
    {
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.ShowLivePicture();
        await _player.StartAsync(PlayRequest.Resume("movie-1"));
        Assert.Equal(["s1"], _tv.Server.Stopped);
        Assert.False(_player.IsChannel);
        _titles[^1].Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        At(10);
        Assert.Equal((true, 6000.0), (_player.CanSeek, _player.DurationSeconds));
    }

    [Fact]
    public async Task Leaving_StopsTheSession()
    {
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.ShowLivePicture();
        _player.Leave();
        Assert.Equal((true, false), (_player.HasLeft, _player.IsChannel));
        Assert.Equal(["s1"], _tv.Server.Stopped);
    }

    [Fact]
    public async Task WithNoChannelToWatch_ThePlayerGoesToLiveTvsPage()
    {
        _tv.Tv.Library.Answer(LiveTvHarness.Capabilities, TvPayloads.Off);
        await _player.StartAsync(PlayRequest.Channel(null));
        Assert.True(_player.HasLeft);
        Assert.Equal(AppRoute.LiveTv, _tv.Tv.Library.Navigation.Current);
    }

    private void At(double seconds, bool paused = false) =>
        Engine.RaiseState(new PlaybackSnapshot(true, paused, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(3600), null, HasStarted: true));
}
