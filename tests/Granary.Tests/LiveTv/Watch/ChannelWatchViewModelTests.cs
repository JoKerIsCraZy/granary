using System.Net;
using Granary.Core.Api.LiveTv;
using Granary.Core.Api.Playback;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>The player as a TV set: what plays on a channel, where the keys go, and what is said while there is no picture.</summary>
public sealed class ChannelWatchViewModelTests : IDisposable
{
    private readonly WatchHarness _tv = new();
    private ChannelWatchViewModel? _watch;

    private ChannelWatchViewModel Watch => _watch!;

    public void Dispose()
    {
        _watch?.Dispose();
        _tv.Dispose();
    }

    [Fact]
    public void ALiveChannel_StartsASession_AndItsCoverGoesWithTheFirstPicture()
    {
        Open("c3");
        Assert.Equal("c3", Assert.Single(_tv.Server.Starts).Channel);
        Assert.Equal(PlayRequest.Channel("c3"), Assert.Single(_tv.Player.Played).Request);
        Assert.True(Watch.IsLive);
        Assert.Equal("Loading the picture", Watch.Cover?.Status);

        _tv.ShowLivePicture();
        Assert.True(Watch.HasPicture);
        Assert.Equal(("Program 3", "Next 3"), (Watch.Hud.Heading, Watch.Hud.NextHeading));
        Assert.Equal("3 Channel 3 · Program 3", Watch.PlayerTitle);
        Assert.Equal("Channel 3", Watch.Look?.Name);
    }

    [Fact]
    public void AScheduledChannel_PlaysItsProgramFromWhereTheChannelIs()
    {
        _tv.Scheduled.Add("c3");
        Open("c3");
        var (playback, request) = Assert.Single(_tv.Player.Played);
        Assert.Same(_tv.Parts.Program, playback);
        Assert.Equal(("movie:3", "file-3", 600.0), (request.ContentId, request.Program!.FileId, request.Program.LivePosition()));
        Assert.Empty(_tv.Server.Starts);
        Assert.Equal((false, false), (Watch.IsLive, Watch.HasPicture));
        _tv.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(605, request.Program.LivePosition());

        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        Assert.True(Watch.HasPicture);
    }

    [Fact]
    public void ChannelUpAndDown_GoThroughTheLineup_AndAHeldKeyDoesNotQueue()
    {
        Open("c3");
        _tv.ShowLivePicture();
        Watch.ChannelUpCommand.Execute(null);
        Assert.Equal(("c4", "s1"), (Watch.ChannelId, _tv.Server.Starts[^1].Start.ReplaceSessionId));
        Watch.ChannelDownCommand.Execute(null);
        Watch.ChannelDownCommand.Execute(null);
        Assert.Equal("c2", Watch.ChannelId);
        Watch.Step(isUp: true, isHeld: true);
        Assert.Equal("c3", Watch.ChannelId);
    }

    [Fact]
    public void AStepToAChannelWithNoFreeStream_GoesBack_SaysWhy_AndTheNextStepPassesIt()
    {
        Open("c3");
        _tv.ShowLivePicture();
        _tv.Server.OnStart = (channel, _) => channel == "c4"
            ? throw Tv.Problem(409, "tv_stream_limit_reached", "source")
            : Task.FromResult(Tv.Session("s9", channel));
        Watch.Step(isUp: true);
        Assert.Equal("c3", Watch.ChannelId);
        var notice = Assert.Single(_tv.Player.Notices);
        Assert.Contains("Channel 4", notice.Title);
        Assert.True(notice.IsWarning);

        Watch.Step(isUp: true);
        Assert.Equal("c5", Watch.ChannelId);
    }

    [Fact]
    public void ARefusedFirstChannel_SaysWhyInItsPlace_AndCanBeTriedAgain()
    {
        _tv.Server.OnStart = (_, _) => throw Tv.Problem(409, "tv_stream_limit_reached", "server");
        Open("c3");
        Assert.Equal(("c3", true), (Watch.ChannelId, Watch.Cover?.CanRetry));
        Assert.NotEmpty(Watch.Cover!.Title);
        _tv.Server.OnStart = null;
        Watch.RetryCommand.Execute(null);
        _tv.ShowLivePicture();
        Assert.True(Watch.HasPicture);
    }

    [Fact]
    public void ASlowStart_SaysThatItTakesLonger()
    {
        _tv.Server.OnStart = (channel, _) => Task.FromResult(Tv.Session("s1", channel, "starting"));
        _tv.Server.OnRead = id => Task.FromResult(Tv.Session(id, "c3", "starting"));
        Open("c3");
        string connecting = Assert.IsType<ChannelCover>(Watch.Cover).Status;
        Assert.NotEmpty(connecting);
        _tv.Clock.Advance(ChannelWatchViewModel.LongStart);
        string longer = Assert.IsType<ChannelCover>(Watch.Cover).Status;
        Assert.NotEmpty(longer);
        Assert.NotEqual(connecting, longer);
    }

    [Fact]
    public void PressesMadeWhileTheLineupIsRead_TuneOnlyTheChannelTheyEndOn()
    {
        _tv.Lineup.Gate = new TaskCompletionSource();
        Open("c3");
        Watch.Step(isUp: true);
        Watch.Step(isUp: true);
        Assert.Equal("c3", Watch.ChannelId);

        _tv.Lineup.Gate.SetResult();

        Assert.Equal(("c5", "c5"), (Watch.ChannelId, _tv.Tuned[^1]));
        Assert.DoesNotContain("c4", _tv.Tuned);
        Assert.Equal("c5", _tv.Server.Starts[^1].Channel);
    }

    [Fact]
    public void AStreamThatHasNoWayToThePlayer_IsTriedAgain()
    {
        _tv.Parts.Proxy.Fails = true;
        Open("c3");
        Assert.NotNull(Watch.Cover);
        int tried = _tv.Parts.Lives.Count;

        _tv.Parts.Proxy.Fails = false;
        _tv.Clock.Advance(TimeSpan.FromSeconds(30));

        Assert.True(_tv.Parts.Lives.Count > tried);
        _tv.ShowLivePicture();
        Assert.True(Watch.HasPicture);
    }

    [Fact]
    public void AProgramThatDoesNotStart_IsTriedAgainAfterAWait_AndOneRefusedLeavesTheNextProgram()
    {
        _tv.Scheduled.Add("c3");
        Open("c3");
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, "Busy", CanRetry: true, TimeSpan.FromSeconds(12)));
        Assert.Equal((true, 1), (Watch.Cover?.IsBusy, _tv.Parts.Programs.Count));
        _tv.Clock.Advance(TimeSpan.FromSeconds(11));
        Assert.Single(_tv.Parts.Programs);
        _tv.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(2, _tv.Parts.Programs.Count);

        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, "The file is missing", CanRetry: false));
        Assert.Equal(("Next 3", false), (Watch.Cover?.Next?.Heading, Watch.Cover?.IsBusy));
        Assert.Contains("The file is missing", Watch.Cover!.Detail);
        _tv.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(2, _tv.Parts.Programs.Count);
    }

    [Fact]
    public void ARefusedProgram_WaitsItsTime_AlsoWhenTheChannelWasOffAirMeanwhile()
    {
        _tv.Scheduled.Add("c3");
        Open("c3");
        _tv.Tunes["c3"] = ScriptedSilo.Json(System.Net.HttpStatusCode.OK,
            """{"status": "unavailable", "server_time": "2026-10-01T12:00:00Z", "reason": "no_program", "retry_after_seconds": 1}""");
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, "The file is missing", CanRetry: false));
        _tv.Tunes.Remove("c3");

        _tv.Clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal((3, 1), (_tv.Tuned.Count, _tv.Parts.Programs.Count));
        _tv.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(2, _tv.Parts.Programs.Count);
    }

    [Fact]
    public void ABrokenStream_StartsTheProgramAgain_WhileAFinishedFileWaitsForTheNext()
    {
        _tv.Scheduled.Add("c3");
        Open("c3");
        PlayProgram(at: 600, length: 3600);
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));
        Assert.True(Watch.Cover?.IsBusy);
        _tv.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(2, _tv.Parts.Programs.Count);

        PlayProgram(at: 3595, length: 3600);
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));
        Assert.Equal((false, "Next 3"), (Watch.Cover?.IsBusy, Watch.Cover?.Next?.Heading));
        Assert.Equal(2, _tv.Parts.Programs.Count);
    }

    [Fact]
    public void AScheduledPicture_IsBehindLiveAfterAPause_AndGoLiveSeeksToWhereTheChannelIs()
    {
        _tv.Scheduled.Add("c3");
        Open("c3");
        PlayProgram(at: 598, length: 3600);
        // What the start took does not count.
        Assert.True(Watch.IsAtLive);
        Watch.PictureMoved(599, 3600, isPlaying: false);
        _tv.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal((false, 630.0), (Watch.IsAtLive, Watch.LivePosition));

        Watch.GoLiveCommand.Execute(null);
        Assert.Equal([630.0], _tv.Player.SeekedTo);
        Assert.True(Watch.IsAtLive);
        Assert.False(Watch.TogglePause());
    }

    // The server plays another version of the title when this PC cannot take the scheduled one. Every version ends with the slot.
    [Theory]
    [InlineData(3660, 658, 690)]
    [InlineData(2900, 0, 30)]
    public void AnotherVersionThanTheScheduledOne_IsAtTheChannelsPlaceInThatFile(long length, double joined, double live)
    {
        _tv.Scheduled.Add("c3");
        Open("c3");
        _tv.Parts.Program.Versions =
        [
            new WatchFileVersion { FileId = "file-3", DurationSeconds = 3600 },
            new WatchFileVersion { FileId = "other", DurationSeconds = length },
        ];
        _tv.Parts.Program.PlayingFileId = "other";
        PlayProgram(at: joined, length: length);
        Assert.True(Watch.IsAtLive);

        Watch.PictureMoved(joined + 1, length, isPlaying: false);
        _tv.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal((false, live), (Watch.IsAtLive, Watch.LivePosition));
        Watch.GoLiveCommand.Execute(null);
        Assert.Equal([live], _tv.Player.SeekedTo);
    }

    [Fact]
    public void PlayOnALiveChannel_IsTheChannelsOwn_AndTheHeartbeatSaysThatItIsPaused()
    {
        Open("c3");
        _tv.ShowLivePicture();
        Assert.True(Watch.TogglePause());
        Assert.False(Watch.IsAtLive);
        _tv.Clock.Advance(TimeSpan.FromSeconds(15));
        Assert.True(_tv.Server.Beats[^1].IsPaused);
        Watch.GoLiveCommand.Execute(null);
        Assert.True(Watch.IsAtLive);
        _tv.Clock.Advance(TimeSpan.FromSeconds(15));
        Assert.False(_tv.Server.Beats[^1].IsPaused);
    }

    [Fact]
    public void PlayAfterARestedPause_StartsTheChannelAnew_AndSaysSo()
    {
        Open("c3");
        _tv.ShowLivePicture();
        Watch.TogglePause();
        _tv.Tv.Changes.ReportEnd(new LiveSessionEnd("s1", TvEndReasons.Expired));
        // The still picture stays, with nothing in front of it.
        Assert.True(Watch.HasPicture);
        Watch.TogglePause();
        Assert.Equal(2, _tv.Server.Starts.Count);
        Assert.Single(_tv.Player.Notices);
    }

    [Fact]
    public void AStreamAnAdministratorStopped_SaysSo_UntilTheViewerTriesAgain()
    {
        Open("c3");
        _tv.ShowLivePicture();
        _tv.Tv.Changes.ReportEnd(new LiveSessionEnd("s1", TvEndReasons.StoppedByAdmin));
        Assert.Equal((true, true), (Watch.Cover?.CanRetry, _tv.Player.Stops > 0));
        Watch.RetryCommand.Execute(null);
        Assert.Equal(2, _tv.Server.Starts.Count);
    }

    [Fact]
    public async Task TheChannelTheViewerStaysOn_IsWhereLiveTvGoesOn()
    {
        Open("c3");
        Watch.Step(isUp: true);
        _tv.Clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Empty(_tv.Tv.Settings.Writes);
        _tv.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["save tv.last_channel \"c4\" on the device"], _tv.Tv.Settings.Writes);
        Assert.Equal("c4", await _tv.Last.ReadAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TheKeptChannel_IsOpened_AndTheFirstOneWhenItIsGone()
    {
        _tv.Tv.Settings.Set(LastTvChannel.Key, "\"c7\"", "profile_device");
        Open(null);
        Assert.Equal("c7", Watch.ChannelId);
        Watch.Dispose();

        _tv.Tv.Settings.Set(LastTvChannel.Key, "\"c99\"", "profile_device");
        _tv.Tv.Library.Silo.On(HttpMethod.Post, "api/v2/tv/channels/c99/tune", ScriptedSilo.Problem(404, "not_found"));
        Open(null);
        Assert.Equal("c1", Watch.ChannelId);
    }

    [Fact]
    public void AChannelThatWasPicked_AndIsGone_SaysSo()
    {
        _tv.Gone.Add("c3");
        Open("c3");
        Assert.Equal(("c3", true, false), (Watch.ChannelId, Watch.Cover?.IsCard, Watch.Cover?.IsBusy));
        Assert.Equal(LiveText.ChannelGone.Title, Watch.Cover?.Title);
        Assert.Equal(0, _tv.Player.Closed);
    }

    [Fact]
    public void WhatFollows_IsAskedForAgain_WhenItCouldNotBeRead()
    {
        // As the channel opens, and once it is known what is on.
        _tv.Tv.Instead.Enqueue(ScriptedSilo.NetworkError());
        _tv.Tv.Instead.Enqueue(ScriptedSilo.NetworkError());
        _tv.Scheduled.Add("c3");
        Open("c3");
        Assert.Empty(_tv.Tv.Instead);
        Assert.Equal(2, Reads());

        _tv.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(2, Reads());
        _tv.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(3, Reads());

        int Reads() => _tv.Tv.Asked().Count(query => query.StartsWith("channel_id=c3", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutLiveTv_ThePlayerCloses()
    {
        _tv.Tv.Library.Answer(LiveTvHarness.Capabilities, ScriptedSilo.Json(System.Net.HttpStatusCode.OK, TvPayloads.Off));
        Open("c3");
        Assert.Equal((1, 0), (_tv.Player.Closed, _tv.Tuned.Count));
    }

    [Fact]
    public void AChannelWithNothingOn_SaysWhatComesNext()
    {
        _tv.Tunes["c3"] = ScriptedSilo.Json(System.Net.HttpStatusCode.OK,
            """{"status": "unavailable", "server_time": "2026-10-01T12:00:00Z", "reason": "no_program", "retry_after_seconds": 60}""");
        Open("c3");
        Assert.Equal((true, "Next 3"), (Watch.Cover?.IsCard, Watch.Cover?.Next?.Heading));
        Assert.NotEmpty(Watch.Cover!.Detail);
    }

    [Fact]
    public async Task TheStar_IsSaved_AndTurnedBackWhenTheServerRefuses()
    {
        Open("c3");
        await Watch.ToggleFavoriteCommand.ExecuteAsync(null);
        Assert.True(Watch.IsFavorite);
        // Another read of the channel does not turn it back.
        Watch.Step(isUp: true);
        Watch.Step(isUp: false);
        Assert.True(Watch.IsFavorite);

        _tv.RefusesFavorites = true;
        Watch.Step(isUp: true);
        await Watch.ToggleFavoriteCommand.ExecuteAsync(null);
        Assert.False(Watch.IsFavorite);
        Assert.True(Assert.Single(_tv.Player.Notices).IsWarning);
    }

    [Fact]
    public void AfterThePcSlept_TheChannelIsAskedAgain()
    {
        _tv.Scheduled.Add("c3");
        Open("c3");
        _tv.Recovery.Report("test");
        Assert.Equal(["c3", "c3"], _tv.Tuned);
    }

    [Fact]
    public void LeavingThePlayer_StopsTheSession_AndNothingIsAskedAnyMore()
    {
        Open("c3");
        _tv.ShowLivePicture();
        Watch.Dispose();
        Assert.Equal(["s1"], _tv.Server.Stopped);
        int asked = _tv.Tv.Library.Silo.Sent.Count;
        _tv.Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal((asked, 0), (_tv.Tv.Library.Silo.Sent.Count, _tv.Server.Beats.Count));
    }

    [Fact]
    public void LeavingWhileTheLastChannelIsRead_AsksForNoOther()
    {
        var gate = _tv.Tv.Settings.ReadGate = new TaskCompletionSource();
        Open(null);
        Watch.Dispose();
        int asked = _tv.Tv.Library.Silo.Sent.Count;

        gate.SetResult();

        Assert.Equal((asked, 0), (_tv.Tv.Library.Silo.Sent.Count, _tv.Tuned.Count));
    }

    [Fact]
    public async Task LeavingWhileAChannelIsTuned_ReadsNoOtherLineup()
    {
        Open("c3");
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _tv.Tunes["c4"] = () => gate.Task;
        Watch.Step(isUp: true);
        Watch.Dispose();
        int asked = _tv.Tv.Library.Silo.Sent.Count;

        gate.SetResult(await ScriptedSilo.Json(HttpStatusCode.OK, $$"""
            {"status": "session_required", "server_time": "{{_tv.Clock.GetUtcNow().UtcDateTime:O}}", "mode": "live", "lineup_revision": "another"}
            """)());

        Assert.Equal(asked, _tv.Tv.Library.Silo.Sent.Count);
    }

    private void Open(string? channelId) => _watch = _tv.Open(channelId);

    private void PlayProgram(double at, double length)
    {
        _tv.Parts.Program.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        Watch.PictureMoved(at - 0.5, length, isPlaying: true);
        Watch.PictureMoved(at, length, isPlaying: true);
    }
}
