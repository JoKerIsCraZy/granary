using Granary.Core.Abstractions;
using Granary.Core.Api.Playback;
using Granary.Core.LiveTv;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Player;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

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
        Assert.InRange(_player.SeekLimitSeconds, 600, 602);

        _player.SeekTo(3000);
        Assert.InRange(_tv.Parts.Program.Seeks[^1], 600, 602);
        _player.SeekTo(100);
        Assert.Equal(100, _tv.Parts.Program.Seeks[^1]);
    }

    // The page puts the channel's logo into the picture, and takes it away while its controls show.
    [Fact]
    public async Task AChannelsLogo_KnowsThePicturesShape_AndWhetherTheControlsShow()
    {
        _tv.Scheduled.Add("c3");
        _tv.Tv.Settings.Set(LiveTvScreenLogos.Key, "true");
        _tv.Tv.Channels[2] = new LiveTvHarness.Entry("c3", TvPayloads.Item(TvPayloads.Channel("c3", more: """
            , "on_screen_logo_url": "/logo.png", "on_screen_logo": {"enabled": true, "corner": "top_left", "anchor": "picture", "style": "white",
            "width_percent": 9, "margin_x_percent": 4, "margin_y_percent": 4, "opacity_percent": 60, "every_seconds": 0, "show_seconds": 20,
            "avoid_credits": true, "show_on_tune": false}
            """)));
        _player.AreControlsShown = true;
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        Engine.RaiseState(PlaybackSnapshot.Idle with { IsLoaded = true, HasStarted = true, Position = TimeSpan.FromSeconds(600), PictureAspect = 1.5 });
        Assert.Equal(1.5, _player.PictureAspect);
        Assert.NotNull(_player.Channel!.ScreenLogo);
        Assert.False(_player.Channel.IsScreenLogoUp);
        _player.AreControlsShown = false;
        Assert.True(_player.Channel.IsScreenLogoUp);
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
    public async Task AChannelWithNothingOn_GivesThePlayerItsName()
    {
        _tv.Scheduled.Add("c3");
        _tv.Tunes["c4"] = ScriptedSilo.Json(System.Net.HttpStatusCode.OK,
            """{"status": "unavailable", "server_time": "2026-10-01T12:00:00Z", "reason": "no_program", "retry_after_seconds": 60}""");
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));

        _player.Channel!.ChannelUpCommand.Execute(null);

        Assert.StartsWith("4 Channel 4", _player.Title);
    }

    [Fact]
    public async Task TheGuide_OpensUnderThePlayer_WhichPlaysOn()
    {
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.ShowLivePicture();
        var steps = new List<string>();
        _player.MinimizeAsked += (_, _) => steps.Add($"minimize before {_tv.Tv.Library.Navigation.Navigations.Count}");

        _player.Channel!.OpenGuideCommand.Execute(null);

        // First the bar: a page opened under the full player would close it.
        Assert.Equal(["minimize before 0"], steps);
        var (route, parameter) = Assert.Single(_tv.Tv.Library.Navigation.Navigations);
        Assert.Equal(AppRoute.LiveTv, route);
        Assert.IsType<LiveTvGuideRouteParameter>(parameter);
        Assert.Equal((PlayerPhase.Playing, false), (_player.Phase, _player.HasLeft));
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
    public async Task TheBar_IsTheChannels_AndTheProfilesAgainAfterIt()
    {
        _tv.Scheduled.Add("c4");
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.ShowLivePicture();
        Assert.Equal((false, false, false, true), (_player.Bar.Audio, _player.Bar.MiniView, _player.Bar.Settings, _player.Bar.Volume));

        _player.Channel!.ChannelUpCommand.Execute(null);
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        Assert.Equal((true, false), (_player.Bar.Audio, _player.Bar.MiniView));

        await _player.StartAsync(PlayRequest.Resume("movie-1"));
        Assert.True(_player.Bar.IsDefault);
    }

    [Fact]
    public async Task ACoverStandsInForThePicture_UntilTheChannelHasOne()
    {
        _tv.Scheduled.Add("c4");
        await _player.StartAsync(PlayRequest.Channel("c3"));
        Assert.True(_player.IsCovered);
        _tv.ShowLivePicture();
        Assert.Equal((false, true), (_player.IsCovered, _player.IsLiveChannel));

        _player.Channel!.ChannelUpCommand.Execute(null);
        Assert.True(_player.IsCovered);
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        Assert.Equal((false, false), (_player.IsCovered, _player.IsLiveChannel));

        await _player.StartAsync(PlayRequest.Resume("movie-1"));
        Assert.Equal((false, false), (_player.IsCovered, _player.IsLiveChannel));
    }

    [Fact]
    public async Task AChannel_PlaysAtItsOwnSpeed()
    {
        _tv.Scheduled.Add("c3");
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        Assert.False(_player.CanSetSpeed);
        _player.SetSpeed(2);
        Assert.Equal(1, _player.Speed);
    }

    [Fact]
    public async Task TheSleepTimer_HasNoEndOfTheTitle_OnAChannel()
    {
        await _player.StartAsync(PlayRequest.Resume("movie-1"));
        Assert.Contains(_player.SleepTimerOptions, option => option.Action == SleepTimerAction.EndOfTitle);

        await _player.StartAsync(PlayRequest.Channel("c3"));
        Assert.NotEmpty(_player.SleepTimerOptions);
        Assert.DoesNotContain(_player.SleepTimerOptions, option => option.Action == SleepTimerAction.EndOfTitle);
        _player.ChooseSleepTimer(new SleepTimerOption(SleepTimerAction.EndOfTitle, 0, ""));
        Assert.False(_player.IsSleepTimerOn);
    }

    [Fact]
    public async Task ALiveChannelsCaptions_HaveAButton_OnceTheStreamHasSome()
    {
        await _player.StartAsync(PlayRequest.Channel("c3"));
        _tv.ShowLivePicture();
        Assert.False(_player.HasSubtitleMenu);

        _tv.ShowCaptions();
        Assert.True(_player.HasSubtitleMenu);
        Assert.True(_player.IsCaptionSwitch);
        Assert.False(_player.IsSubtitleOn);
        // None has shown yet: the one there is.
        _player.ToggleSubtitles();
        Assert.True(_player.IsSubtitleOn);
        _player.ToggleSubtitles();
        Assert.False(_player.IsSubtitleOn);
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
