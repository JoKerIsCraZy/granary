using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Granary.Core.Downloads;
using Granary.Core.Playback;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using static Granary.Tests.Downloads.DownloadHarness;

namespace Granary.Tests.Downloads;

/// <summary>Where the viewer is in a download: recorded on this PC, sent to the server, and where the next play starts.</summary>
public sealed class LocalPlaybackProgressTests : IAsyncDisposable
{
    private readonly LocalPlaybackFixture _fixture = new();

    public ValueTask DisposeAsync() => _fixture.DisposeAsync();

    private void Frame(double seconds, bool paused = false) => _fixture.Engine.RaiseState(LocalPlaybackFixture.Frame(seconds, paused));

    private OfflineProgressEntry Entry => Assert.Single(_fixture.Queue.Entries(Scope7));

    private DownloadRecord Record => _fixture.Harness.Find("dl_1")!.Record;

    [Fact]
    public async Task ClosingAfterAReadErrorInTheCredits_KeepsThePointOfFailure()
    {
        _fixture.GoOffline();
        var playback = await PlayingEpisodeAsync(2_400, ("credits", 2_000, 2_400));
        Frame(2_050);
        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "read error"));
        Assert.Equal(2_050_000L, Entry.PositionMs);

        await playback.StopAsync();

        Assert.Equal((2_050_000L, 2_050_000L, false), (Entry.PositionMs, Record.ResumeMs, Record.IsWatched));
    }

    [Theory]
    [InlineData(600d, 600)]
    [InlineData(450d, 450)]
    [InlineData(null, 600)]
    public async Task APositionSentDuringTheWatchRead_IsNotLostToAnOlderAnswer(double? latest, double expected)
    {
        var recorded = _fixture.Queue.Record(Scope7, "ep_5", 600_000, 7_200_000);
        await _fixture.Harness.AddPlayableAsync(change: r => r with { ResumeMs = recorded.PositionMs, ResumeAt = recorded.UpdatedAt });
        var old = ScriptedSilo.Json(HttpStatusCode.OK, LocalPlaybackFixture.Watch(90));
        var current = latest is { } seconds
            ? ScriptedSilo.Json(HttpStatusCode.OK, LocalPlaybackFixture.Watch(seconds))
            : ScriptedSilo.NetworkError();
        _fixture.Silo.On(HttpMethod.Get, LocalPlaybackFixture.WatchPath, async () =>
        {
            // The server has prepared the old answer. It takes this PC's position before that answer arrives.
            await _fixture.Sync.FlushAsync(readBack: false, LocalPlaybackFixture.Token);
            return await old();
        }, current);

        await _fixture.StartAsync();

        Assert.Empty(_fixture.Queue.Entries(Scope7));
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, LocalPlaybackFixture.WatchPath).Count);
        Assert.Equal(TimeSpan.FromSeconds(expected), Assert.Single(_fixture.Engine.Loaded).Start);
    }

    [Fact]
    public async Task ALocalPlay_RecordsEvery10s_AndAtTheStop()
    {
        // Nothing leaves the queue here: what was recorded stays to be looked at.
        _fixture.Silo.On(HttpMethod.Post, LocalPlaybackFixture.SyncPath, ScriptedSilo.NetworkError());
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(9.5);

        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);

        Assert.Equal(("ep_5", 9_500L, 7_200_000L, ManualTimeProvider.DefaultStart.AddSeconds(10)),
            (Entry.MediaItemId, Entry.PositionMs, Entry.DurationMs, Entry.UpdatedAt));

        Frame(42);
        _fixture.Harness.Time.Advance(TimeSpan.FromSeconds(3));
        await playback.StopAsync();

        Assert.Equal((42_000L, ManualTimeProvider.DefaultStart.AddSeconds(13)), (Entry.PositionMs, Entry.UpdatedAt));
        // The download itself keeps it too: the next play from this PC starts there, also without the server.
        Assert.Equal((42_000L, ManualTimeProvider.DefaultStart.AddSeconds(13), false), (Record.ResumeMs, Record.ResumeAt, Record.IsWatched));
    }

    [Fact]
    public async Task TheDownload_KeepsTheTitlesLength_WithEachPosition()
    {
        _fixture.Silo.On(HttpMethod.Post, LocalPlaybackFixture.SyncPath, ScriptedSilo.NetworkError());
        // Kept before the store read manifests for the length.
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Assert.Null(Record.DurationMs);
        Frame(9.5);

        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);

        // The Downloads page says from it how much is left, also for a download whose manifest never said it to the store.
        await Until(() => Record.DurationMs == 7_200_000, "the download kept the title's length");
        await playback.StopAsync();
    }

    [Fact]
    public async Task NothingIsRecorded_BeforeTheFirstFrame()
    {
        await _fixture.Harness.AddPlayableAsync();
        var playback = await _fixture.StartAsync();

        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);
        await playback!.StopAsync();

        // Opening a title and leaving at once moves its resume point nowhere.
        Assert.Empty(_fixture.Queue.Entries(Scope7));
        Assert.Null(Record.ResumeMs);
    }

    [Fact]
    public async Task AReturnToTheStart_IsWhereTheViewerLeftTheTitle()
    {
        _fixture.Silo.On(HttpMethod.Post, LocalPlaybackFixture.SyncPath, ScriptedSilo.NetworkError());
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(600);
        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);
        Assert.Equal(600_000, Entry.PositionMs);

        // The viewer goes back to the very start and leaves there, as the Apple app records a position of 0.
        playback.Seek(0);
        await playback.StopAsync();

        Assert.Equal(0, Entry.PositionMs);
        Assert.Equal(0, Record.ResumeMs);
    }

    [Fact]
    public async Task ATitleLeftPaused_DoesNotGrowNewerByItself()
    {
        _fixture.Silo.On(HttpMethod.Post, LocalPlaybackFixture.SyncPath, ScriptedSilo.NetworkError());
        await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(60, paused: true);
        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);
        var recorded = Entry;

        // An hour paused: watched on from another device meanwhile, that position is the newer one.
        _fixture.Harness.Time.Advance(TimeSpan.FromHours(1));

        Assert.Equal((recorded.PositionMs, recorded.UpdatedAt), (Entry.PositionMs, Entry.UpdatedAt));
    }

    [Fact]
    public async Task EachPosition_GoesToTheServer_WithoutAPlaybackSession()
    {
        await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(9.5);
        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);

        await _fixture.FlushedAsync();

        var sent = Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, LocalPlaybackFixture.SyncPath));
        Assert.Contains("\"media_item_id\":\"ep_5\",\"position_ms\":9500,\"duration_ms\":7200000", sent.Body, StringComparison.Ordinal);
        Assert.Equal("7", sent.AsProfile);
        Assert.Empty(_fixture.Queue.Entries(Scope7));
        Assert.DoesNotContain(_fixture.Silo.Sent, r => r.Uri.AbsolutePath.Contains("/playback/", StringComparison.Ordinal));
        // A position on the way asks for nothing back; the stop does.
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, LocalPlaybackFixture.ProgressPath));
    }

    [Fact]
    public async Task TheStop_AsksTheServerWhetherTheTitleIsWatchedNow()
    {
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(3000);
        // The server's own threshold decides: it counts the title as watched and sets its position back.
        _fixture.Silo.On(HttpMethod.Get, LocalPlaybackFixture.ProgressPath, ScriptedSilo.Json(HttpStatusCode.OK, """
            { "items": [ { "media_item_id": "ep_5", "position_seconds": 0, "duration_seconds": 7200, "completed": true, "updated_at": "2026-10-01T12:00:00Z" } ],
              "page": { "has_more": false } }
            """));

        await playback.StopAsync();
        await _fixture.FlushedAsync();

        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, LocalPlaybackFixture.ProgressPath));
        Assert.Equal((0L, true), (Record.ResumeMs, Record.IsWatched));
    }

    [Fact]
    public async Task TheEndOfTheFile_CountsAsWatched_AndTheNextPlayStartsOver()
    {
        _fixture.GoOffline();
        await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(7195);

        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.EndOfFile, null));
        await _fixture.Queue.LatestSave;
        await Until(() => Record.IsWatched, "the download is marked watched");

        // The whole length goes to the server, which decides by its own threshold.
        Assert.Equal(7_200_000, Entry.PositionMs);
        Assert.Equal(0, Record.ResumeMs);
        await _fixture.StartAsync();
        Assert.Equal(TimeSpan.Zero, _fixture.Engine.Loaded[^1].Start);
    }

    [Fact]
    public async Task AStopPastNineTenths_StartsOverNextTime_ButIsNotWatchedUntilTheServerSaysSo()
    {
        _fixture.GoOffline();
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(6600);
        await playback.StopAsync();

        // The server's threshold is an admin's setting: nine tenths here is a guess, good for where to start, not for
        // suggesting the download's deletion.
        Assert.Equal((6_600_000L, 0L, false), (Entry.PositionMs, Record.ResumeMs, Record.IsWatched));
    }

    [Fact]
    public async Task AStopInTheEndCredits_BeforeNineTenths_IsWatched_AndGoesToTheServerAsTheWholeLength()
    {
        _fixture.GoOffline();
        // A 40 min episode whose credits start at 33:20, inside its last 450 s; nine tenths would be 36:00.
        var playback = await PlayingEpisodeAsync(2_400, ("intro", 60, 90), ("credits", 2_000, 2_400));
        Frame(2_050);
        await playback.StopAsync();

        // As the server marks a stream stopped there (silo-server 47a85e4): /sync/progress names no file, so the whole
        // length goes up, which the server stores as watched (silo-apple 82b9bfab).
        Assert.Equal((2_400_000L, 2_400_000L), (Entry.PositionMs, Entry.DurationMs));
        await Until(() => Record.IsWatched, "the download is marked watched");
        Assert.Equal(0, Record.ResumeMs);
    }

    [Fact]
    public async Task AStopInTheEndCredits_SyncsAsFinished()
    {
        var playback = await PlayingEpisodeAsync(2_400, ("credits", 2_000, 2_400));
        Frame(2_050);
        await playback.StopAsync();
        await _fixture.FlushedAsync();

        var sent = Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, LocalPlaybackFixture.SyncPath));
        Assert.Contains("\"media_item_id\":\"ep_5\",\"position_ms\":2400000,\"duration_ms\":2400000", sent.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStopJustPastTheCreditsStart_IsWatched_ThoughItCameWithinASecondOfTheLastRecord()
    {
        _fixture.GoOffline();
        var playback = await PlayingEpisodeAsync(2_400, ("credits", 2_000, 2_400));
        Frame(1_999.5);
        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);
        await Until(() => Record.ResumeMs == 1_999_500, "the download kept the position on the way");

        Frame(2_000.1);
        await playback.StopAsync();

        Assert.Equal(2_400_000L, Entry.PositionMs);
        await Until(() => Record.IsWatched, "the download is marked watched");
        Assert.Equal(0, Record.ResumeMs);
    }

    [Fact]
    public async Task AStopBeforeTheEndCredits_KeepsItsPosition()
    {
        _fixture.GoOffline();
        var playback = await PlayingEpisodeAsync(2_400, ("credits", 2_000, 2_400));
        Frame(1_990);
        await playback.StopAsync();

        Assert.Equal(1_990_000L, Entry.PositionMs);
        await Until(() => Record.ResumeMs == 1_990_000, "the download kept the position");
        Assert.False(Record.IsWatched);
    }

    [Fact]
    public async Task CreditsOutsideTheTailWindow_FinishNothing()
    {
        _fixture.GoOffline();
        // 1900 s lies before the episode's last 450 s: a misplaced marker, which the server passes over too.
        var playback = await PlayingEpisodeAsync(2_400, ("credits", 1_900, 2_100));
        Frame(2_050);
        await playback.StopAsync();

        Assert.Equal(2_050_000L, Entry.PositionMs);
        await Until(() => Record.ResumeMs == 2_050_000, "the download kept the position");
        Assert.False(Record.IsWatched);
    }

    [Fact]
    public async Task TheLastCreditsInTheTailWindow_AreTheEndCredits()
    {
        _fixture.GoOffline();
        // A file of two episodes ends with the second one's credits.
        var playback = await PlayingEpisodeAsync(2_400, ("credits", 1_960, 2_000), ("credits", 2_100, 2_400));
        Frame(2_050);
        await playback.StopAsync();

        Assert.Equal(2_050_000L, Entry.PositionMs);
        await Until(() => Record.ResumeMs == 2_050_000, "the download kept the position");
        Assert.False(Record.IsWatched);
    }

    [Fact]
    public async Task WithoutCredits_AStopPastNineTenths_KeepsItsPositionForTheServer()
    {
        _fixture.GoOffline();
        var playback = await PlayingEpisodeAsync(2_400, ("intro", 60, 90));
        Frame(2_200);
        await playback.StopAsync();

        // Past nine tenths the next play starts over, but the server's own threshold decides whether it is watched.
        Assert.Equal(2_200_000L, Entry.PositionMs);
        await Until(() => Record.ResumeMs == 0, "the download starts over next time");
        Assert.False(Record.IsWatched);
    }

    [Fact]
    public async Task AFileThatBreaksOffInTheEndCredits_KeepsWhereTheViewerWas()
    {
        _fixture.GoOffline();
        await PlayingEpisodeAsync(2_400, ("credits", 2_000, 2_400));
        Frame(2_050);

        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "read error"));

        // The rest of the credits are still to watch: Retry goes on from there.
        Assert.Equal(2_050_000L, Entry.PositionMs);
        await Until(() => Record.ResumeMs == 2_050_000, "the download kept the position");
        Assert.False(Record.IsWatched);
    }

    // The episode's download, its manifest giving the title's length and marker ranges, started, with its first frame out.
    private async Task<LocalPlayback> PlayingEpisodeAsync(double duration, params (string Kind, double Start, double End)[] markers)
    {
        var download = await _fixture.Harness.AddPlayableAsync();
        string path = Path.Combine(download.Folder, DownloadPaths.Manifest);
        string segments = string.Join(", ", markers.Select(m => string.Create(CultureInfo.InvariantCulture,
            $$"""{ "kind": "{{m.Kind}}", "start_seconds": {{m.Start}}, "end_seconds": {{m.End}} }""")));
        string manifest = File.ReadAllText(path)
            .Replace("\"duration_seconds\": 7200", string.Create(CultureInfo.InvariantCulture, $"\"duration_seconds\": {duration}"), StringComparison.Ordinal);
        manifest = Regex.Replace(manifest, @"""marker_segments"": \[[^\]]*\]", $"\"marker_segments\": [{segments}]");
        File.WriteAllText(path, manifest);
        var playback = await _fixture.StartAsync(PlayRequest.FromStart("ep_5"));
        Assert.NotNull(playback);
        Frame(0);
        return playback;
    }

    [Fact]
    public async Task AWatchedTitleThatIsWatchedAgain_IsNotWatched_WhileThatWatchIsUnderWay()
    {
        _fixture.GoOffline();
        await _fixture.Harness.AddPlayableAsync(change: r => r with { IsWatched = true });
        var again = await _fixture.StartAsync(PlayRequest.FromStart("ep_5"));
        Frame(0);
        Frame(300);
        await again!.StopAsync();

        // In the middle of a rewatch nobody wants it suggested for deletion; it resumes where the rewatch got to.
        Assert.Equal((300_000L, false), (Record.ResumeMs, Record.IsWatched));
    }

    [Fact]
    public async Task APositionWatchedNow_IsLaterThanWhatTheDownloadAlreadyKnew_AlsoOnAClockThatIsBehind()
    {
        _fixture.GoOffline();
        // The download holds another device's position from 14:00, read from the server; this PC's clock says 12:00.
        var known = ManualTimeProvider.DefaultStart.AddHours(2);
        await _fixture.Harness.AddPlayableAsync(change: r => r with { ResumeMs = 3_000_000, ResumeAt = known });
        var playback = await _fixture.StartAsync(PlayRequest.FromStart("ep_5"));
        Frame(0);
        Frame(120);

        await playback!.StopAsync();

        // The viewer is at two minutes now, whatever the clock reads: stamped after what was known, so the server takes it
        // and the next play from this PC starts there.
        Assert.Equal((120_000L, known.AddSeconds(1)), (Entry.PositionMs, Entry.UpdatedAt));
        Assert.Equal((120_000L, known.AddSeconds(1)), (Record.ResumeMs, Record.ResumeAt));
    }

    [Fact]
    public async Task APositionTheServerHasNotTaken_IsWhereTheNextPlayStarts_WhateverTheServerSays()
    {
        _fixture.Silo.On(HttpMethod.Post, LocalPlaybackFixture.SyncPath, ScriptedSilo.NetworkError());
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(600);
        await playback.StopAsync();
        await _fixture.FlushedAsync();
        Assert.Equal(OfflineProgressState.Pending, Entry.State);

        // The server still names the older point (30 min 30.5 s); this PC's is the newer one.
        await _fixture.StartAsync();

        Assert.Equal(TimeSpan.FromSeconds(600), _fixture.Engine.Loaded[^1].Start);
    }

    [Fact]
    public async Task OnceTheServerTookThePosition_ItsOwnPointIsWhereTheNextPlayStarts()
    {
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(600);
        await playback.StopAsync();
        await _fixture.FlushedAsync();
        Assert.Empty(_fixture.Queue.Entries(Scope7));
        // Watched on to 50 min on another device since.
        _fixture.Silo.On(HttpMethod.Get, LocalPlaybackFixture.WatchPath, ScriptedSilo.Json(HttpStatusCode.OK, LocalPlaybackFixture.Watch(3000)));

        await _fixture.StartAsync();

        Assert.Equal(TimeSpan.FromSeconds(3000), _fixture.Engine.Loaded[^1].Start);
    }

    [Fact]
    public async Task AFileThatBreaksOff_KeepsWhereTheViewerWas()
    {
        _fixture.GoOffline();
        await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(1500);

        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "read error"));

        Assert.Equal(1_500_000, Entry.PositionMs);
        // An end long before the title's is no end: not watched.
        await Until(() => Record.ResumeMs == 1_500_000, "the download kept the position");
        Assert.False(Record.IsWatched);
    }

    [Fact]
    public async Task AFileThatBreaksOffPastNineTenths_IsNeitherWatchedNorStartedOver_AndRetryGoesOnFromThere()
    {
        _fixture.GoOffline();
        await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(6600);

        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "read error"));

        // Left there by choice, the title would start over next time. It broke off: the last ten minutes are still to watch.
        await Until(() => Record.ResumeMs == 6_600_000, "the download kept the position");
        Assert.False(Record.IsWatched);
        Assert.Equal(6_600_000, Entry.PositionMs);

        // Retry is a new play of the title, from where it left off.
        await _fixture.StartAsync();
        Assert.Equal(TimeSpan.FromSeconds(6600), _fixture.Engine.Loaded[^1].Start);
    }

    [Fact]
    public async Task AFileThatBreaksOffWhereItWasLastRecordedPastNineTenths_StillGoesOnFromThere()
    {
        _fixture.GoOffline();
        await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(6600);
        // Recorded on the way, as any position past nine tenths: the title would start over.
        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);
        await Until(() => Record.ResumeMs == 0, "the download kept the position on the way");

        // The file breaks off before the position moved on.
        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "read error"));

        await Until(() => Record.ResumeMs == 6_600_000, "the download kept where it broke off");
        Assert.False(Record.IsWatched);
        Assert.Equal(6_600_000, Entry.PositionMs);
    }

    [Fact]
    public async Task AFileThatBreaksOffWhereItWasLastRecorded_IsNotRecordedAgain()
    {
        _fixture.GoOffline();
        await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(1500, paused: true);
        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);
        var recorded = Entry;

        // Paused for an hour, then the file would not play on: the position is the one known already, and grows no newer.
        _fixture.Harness.Time.Advance(TimeSpan.FromHours(1));
        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.Error, "read error"));

        Assert.Equal((recorded.PositionMs, recorded.UpdatedAt), (Entry.PositionMs, Entry.UpdatedAt));
    }

    [Fact]
    public async Task AFileThatEndsLongBeforeItsLength_IsNotTheTitlesEnd()
    {
        _fixture.GoOffline();
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(1500);

        // The player reached the end of the data, 95 minutes before the title's.
        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.EndOfFile, null));

        // Not ended: nothing plays next, and the title is not watched.
        Assert.Equal(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, LocalPlayback.CannotPlay, CanRetry: true), playback.Status);
        Assert.Equal(1_500_000, Entry.PositionMs);
        await Until(() => Record.ResumeMs == 1_500_000, "the download kept the position");
        Assert.False(Record.IsWatched);
    }

    [Fact]
    public async Task AFileShorterThanTheTitleItsManifestNames_IsNotTheTitlesEnd_ThoughItPlaysThrough()
    {
        _fixture.GoOffline();
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        // The file in the download's place is an hour long, by its own word; the manifest names a title of two.
        _fixture.Engine.RaiseState(new PlaybackSnapshot(true, false, TimeSpan.FromSeconds(3595), TimeSpan.FromSeconds(3600), null, HasStarted: true));

        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.EndOfFile, null));

        // Not the title's end: it is not watched, nothing plays next, and where the viewer got to is kept.
        Assert.Equal(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, LocalPlayback.CannotPlay, CanRetry: true), playback.Status);
        await Until(() => Record.ResumeMs == 3_595_000, "the download kept the position");
        Assert.False(Record.IsWatched);
    }

    [Fact]
    public async Task AFileALittleLongerOrShorterThanItsManifestSays_EndsAsTheTitle()
    {
        _fixture.GoOffline();
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        // A copy the server prepared is seconds off the source's length the manifest names.
        _fixture.Engine.RaiseState(new PlaybackSnapshot(true, false, TimeSpan.FromSeconds(7188), TimeSpan.FromSeconds(7189), null, HasStarted: true));

        _fixture.Engine.RaiseEnded(new PlaybackEnded(PlaybackEndReason.EndOfFile, null));

        Assert.Equal(ServerPlaybackPhase.Ended, playback.Status.Phase);
        await Until(() => Record.IsWatched, "the download is marked watched");
    }

    [Fact]
    public async Task ADownloadDeletedWhileItPlays_StillStopsCleanly()
    {
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(120);
        await _fixture.Harness.Store.RemoveAsync(Scope7, "dl_1", queueServerDelete: false, LocalPlaybackFixture.Token);

        await playback.StopAsync();

        // The server still hears where the viewer was, at the stop.
        var sent = Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, LocalPlaybackFixture.SyncPath));
        Assert.Contains("\"position_ms\":120000", sent.Body, StringComparison.Ordinal);
        Assert.Empty(_fixture.Queue.Entries(Scope7));
    }

    [Fact]
    public async Task TheStop_DoesNotWaitLongerThanItsBudget_ForAServerThatDoesNotAnswer()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Post, LocalPlaybackFixture.SyncPath, () => answer.Task);
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(120);

        var stop = playback.StopAsync();
        await Until(() => _fixture.Silo.SentTo(HttpMethod.Post, LocalPlaybackFixture.SyncPath).Count == 1, "the last position left");
        Assert.False(stop.IsCompleted);
        _fixture.Harness.Time.Advance(LocalPlayback.StopSendBudget);
        await stop.WaitAsync(TimeSpan.FromSeconds(5), LocalPlaybackFixture.Token);

        // The position is kept and the send goes on by itself.
        Assert.Equal(OfflineProgressState.Sending, Entry.State);
        answer.SetException(new HttpRequestException(HttpRequestError.ConnectionError, "connection refused"));
        await _fixture.Sync.LatestRun;
        Assert.Equal(OfflineProgressState.Pending, Entry.State);
    }

    [Fact]
    public async Task TheStop_DoesNotWaitLongerThanItsBudget_ForADriveThatDoesNotAnswer_AndStillSendsThePosition()
    {
        // The server answers that the title is watched now: taking that into the download is a write too.
        _fixture.Silo.On(HttpMethod.Get, LocalPlaybackFixture.ProgressPath, ScriptedSilo.Json(HttpStatusCode.OK, """
            { "items": [ { "media_item_id": "ep_5", "position_seconds": 0, "duration_seconds": 7200, "completed": true, "updated_at": "2027-01-01T12:00:00Z" } ],
              "page": { "has_more": false } }
            """));
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(120);
        // Another change to the downloads is being written as the drive stops answering: the position's write waits behind it.
        using var entered = new ManualResetEventSlim();
        using var drive = new ManualResetEventSlim();
        _fixture.Harness.Store.WritingIndex = () =>
        {
            entered.Set();
            drive.Wait();
        };
        var other = _fixture.Harness.AddAsync("dl_2");
        try
        {
            await Until(() => entered.IsSet, "the other change's write began");

            var stop = playback.StopAsync();
            Assert.False(stop.IsCompleted);
            _fixture.Harness.Time.Advance(LocalPlayback.StopWriteBudget);
            // The send goes, and so does the read back, whose write waits behind the drive as well.
            await Until(() => _fixture.Silo.SentTo(HttpMethod.Get, LocalPlaybackFixture.ProgressPath).Count == 1, "the server's progress was read back");
            _fixture.Harness.Time.Advance(LocalPlayback.StopSendBudget);
            await stop.WaitAsync(TimeSpan.FromSeconds(5), LocalPlaybackFixture.Token);
            // Let go right after its stop, as the player does: no second wait.
            await playback.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), LocalPlaybackFixture.Token);

            // The server heard where the viewer left off all the same.
            var sent = Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, LocalPlaybackFixture.SyncPath));
            Assert.Contains("\"position_ms\":120000", sent.Body, StringComparison.Ordinal);
        }
        finally
        {
            // The drive answers again; whatever was written meanwhile is through before the test's folder goes.
            _fixture.Harness.Store.WritingIndex = null;
            drive.Set();
            await other;
            await _fixture.Sync.LatestRun;
            await _fixture.Harness.Store.UpdateAsync(Scope7, "dl_1", record => record, LocalPlaybackFixture.Token);
        }
    }

    [Fact]
    public async Task APlaybackLetGoWithoutAStop_DoesNotWaitLongerThanItsBudget_ForADriveThatDoesNotAnswer()
    {
        // The server names the title's subtitle preference, which the download keeps: a write to its folder.
        _fixture.Silo.On(HttpMethod.Get, LocalPlaybackFixture.WatchPath, ScriptedSilo.Json(HttpStatusCode.OK,
            LocalPlaybackFixture.Watch(preferences: """, "effective_subtitle_language": "en", "effective_subtitle_mode": "always" """)));
        await _fixture.Harness.AddPlayableAsync();
        using var entered = new ManualResetEventSlim();
        using var drive = new ManualResetEventSlim();
        _fixture.Harness.Store.WritingIndex = () =>
        {
            entered.Set();
            drive.Wait();
        };
        var other = _fixture.Harness.AddAsync("dl_2");
        try
        {
            await Until(() => entered.IsSet, "the other change's write began");
            var playback = await _fixture.StartAsync();

            // Let go before it ever played, as when a newer start takes the player's place: no stop comes first.
            var letGo = playback!.DisposeAsync().AsTask();
            Assert.False(letGo.IsCompleted);
            _fixture.Harness.Time.Advance(LocalPlayback.StopWriteBudget);
            await letGo.WaitAsync(TimeSpan.FromSeconds(5), LocalPlaybackFixture.Token);
        }
        finally
        {
            _fixture.Harness.Store.WritingIndex = null;
            drive.Set();
            await other;
            await _fixture.Harness.Store.UpdateAsync(Scope7, "dl_1", record => record, LocalPlaybackFixture.Token);
        }
        // Once the drive answers, the download has it.
        Assert.Equal("en", Record.SubtitlePreference?.Language);
    }

    [Fact]
    public async Task TheStop_DoesNotWaitForSettingsSavesLongerThanItsBudget_SentOneAfterAnotherToAServerThatDoesNotAnswer()
    {
        // The server takes each save and never answers; each would wait its own ten seconds, one after another.
        var answer = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        string[] keys = ["playback.auto_play_next", "player.subtitle_sync_ms", "player.playback_speed"];
        foreach (string key in keys)
        {
            _fixture.Silo.On(HttpMethod.Put, "api/v2/settings/values/" + key, () => answer.Task);
        }
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(120);
        playback.SetAutoPlayNext(false);
        playback.SetSubtitleDelay(300);
        playback.SetSpeed(1.5);
        try
        {
            var stop = playback.StopAsync();
            _fixture.Harness.Time.Advance(LocalPlayback.StopSendBudget);
            await stop.WaitAsync(TimeSpan.FromSeconds(5), LocalPlaybackFixture.Token);
            // Let go right after its stop, as the player does: no second wait.
            await playback.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), LocalPlaybackFixture.Token);

            // The position went to the server all the same.
            var sent = Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, LocalPlaybackFixture.SyncPath));
            Assert.Contains("\"position_ms\":120000", sent.Body, StringComparison.Ordinal);
        }
        finally
        {
            // The saves go on by themselves: they fail once the connection does, and are through before the test ends.
            answer.SetException(new HttpRequestException(HttpRequestError.ConnectionError, "connection refused"));
            await Until(() => keys.All(key => _fixture.Silo.SentTo(HttpMethod.Put, "api/v2/settings/values/" + key).Count == 1), "every save was sent");
        }
    }

    [Fact]
    public async Task APlayStillOpenWhenItsAccountIsSignedOutWithItsDownloads_RecordsNothingMore()
    {
        _fixture.GoOffline();
        var playback = await _fixture.PlayingAsync(PlayRequest.FromStart("ep_5"));
        Frame(120);
        _fixture.Harness.Time.Advance(LocalPlayback.ProgressInterval);
        Assert.Equal(120_000, Entry.PositionMs);

        // The sign-out marks the account's downloads as going and takes what waited to be sent; then the player closes.
        long clear = _fixture.Harness.Store.MarkCleared("srv1", "1");
        _fixture.Queue.Remove("srv1", "1");
        Frame(300);
        await playback.StopAsync();
        _fixture.Harness.Store.EndClear(clear);

        Assert.Empty(_fixture.Queue.Entries(Scope7));
    }
}
