using System.Net;
using System.Text.Json;
using Granary.Core.Api.Playback;
using Granary.Core.Api.Subtitles;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Player;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.ViewModels;

/// <summary>AI subtitles follow a single playback, also while the viewer closes and reopens the dialog.</summary>
public sealed class SubtitleAiViewModelTests : IDisposable
{
    private const string Root = "api/v2/subtitles/ai/";
    private const string Translate = Root + "translate";
    private const string Read = Root + "jobs/24";
    private const string Status = Root + "status";
    private const string Quota = Root + "quota";
    private const string Limited = """{"limited":true,"limit":5,"remaining":2,"period":"week"}""";
    private const string Exhausted = """{"limited":true,"limit":1,"remaining":0,"period":"day"}""";
    private static readonly SubtitleInventoryItem English = new()
    {
        TrackId = "file:42:subtitle:2", CombinedIndex = 2, Source = "embedded", Language = "eng", Codec = "ass",
    };
    private static readonly WatchAudioTrack Spanish = new() { Language = "spa", Layout = "5.1", Default = true };
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly ScriptedSilo _silo = new();
    private readonly FakeSessionManager _session = new()
    {
        State = SessionState.Ready, ActiveServer = ScriptedSilo.Server, ProfileId = "7", Account = new("1", "alex", "", "user", [], true, false, null),
    };
    private readonly ManualTimeProvider _clock = new();
    private readonly FakePlaybackEngine _engine = new();
    private readonly FakeServerPlayback _playback = new() { PreferredSubtitleLanguage = "ger", TimelineOffsetSeconds = 12 };
    private readonly PlayerViewModel _player;
    private readonly SubtitleAiViewModel _dialog;

    public SubtitleAiViewModelTests()
    {
        _silo.On(HttpMethod.Get, Status, Ok("""{"enabled":true,"transcribe_enabled":true}"""))
            .On(HttpMethod.Get, Quota, Ok(Limited));
        var dispatcher = new ImmediateDispatcher();
        _dialog = new SubtitleAiViewModel(new SubtitleAiApi(_silo.Http), _session, dispatcher, _clock);
        _player = new PlayerViewModel(_engine, dispatcher, new RecordingNavigation(), () => _playback, new PlaybackStops(), _clock);
        _player.AttachSubtitleAi(_dialog);
    }

    private async Task PlayAsync()
    {
        await _player.StartAsync(PlayRequest.Resume("movie-1"));
        _playback.PlayingFileId = "42";
        _playback.RaiseSubtitles([English], null);
        _playback.RaiseTracks([new WatchAudioTrack { Language = "deu" }, Spanish], 1);
        _playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
    }

    private static Func<Task<HttpResponseMessage>> Ok(string json) => ScriptedSilo.Json(HttpStatusCode.OK, json);

    private static Func<Task<HttpResponseMessage>> Job(string status, string kind = "translate", int index = 2, string file = "42",
        bool created = false) => ScriptedSilo.Json(created ? HttpStatusCode.Accepted : HttpStatusCode.OK, $$"""
        { "job": { "id": "24", "media_file_id": "{{file}}", "kind": "{{kind}}", "source_index": {{index}},
          "status": "{{status}}", "progress": 0.4, "progress_message": "40 lines",
          "result_subtitle_id": {{(status == "completed" ? "\"91\"" : "null")}}, "error_message": "The provider is unavailable." } }
        """);

    [Fact]
    public async Task BeforeAPlan_OrForADownload_NoCapabilityIsRequested()
    {
        await _player.StartAsync(PlayRequest.Resume("movie-1"));
        _playback.SessionId = null;
        _playback.RaiseSubtitles([English], null);
        await _dialog.OpenAsync();

        Assert.False(_dialog.IsAvailable);
        Assert.False(_dialog.IsOpen);
        Assert.Empty(_silo.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADisabledOrAbsentService_HidesTheMenuAction(bool disabled)
    {
        _silo.On(HttpMethod.Get, Status, disabled ? Ok("""{"enabled":false,"transcribe_enabled":false}""") : ScriptedSilo.Problem(404, "not_found"));
        await PlayAsync();
        await _dialog.OpenAsync();

        Assert.False(_dialog.IsAvailable);
        Assert.False(_dialog.IsOpen);
        Assert.Empty(_silo.SentTo(HttpMethod.Get, Quota));
    }

    [Fact]
    public async Task AServerBusyAtTheStart_IsAskedAgain_SoTheActionStillComes()
    {
        _silo.On(HttpMethod.Get, Status, ScriptedSilo.Problem(503, "unavailable"), ScriptedSilo.NetworkError(),
            Ok("""{"enabled":true,"transcribe_enabled":true}"""));
        await PlayAsync();
        Assert.False(_dialog.IsAvailable);

        await _clock.FireNextTimerAsync(Cancellation);
        Assert.False(_dialog.IsAvailable);
        await _clock.FireNextTimerAsync(Cancellation);
        await _clock.WaitUntilAsync(() => _dialog.IsAvailable, Cancellation);

        Assert.Equal(3, _silo.SentTo(HttpMethod.Get, Status).Count);
        Assert.Null(_clock.NextDue);
    }

    [Fact]
    public async Task AServerThatStaysAway_IsNotAskedForever_NorOnceTheTitleIsLeft()
    {
        _silo.On(HttpMethod.Get, Status, ScriptedSilo.NetworkError());
        await PlayAsync();
        foreach (double seconds in new[] { 3, 6, 12 })
        {
            Assert.Equal(TimeSpan.FromSeconds(seconds), await _clock.FireNextTimerAsync(Cancellation));
        }
        await _clock.WaitUntilAsync(() => _silo.SentTo(HttpMethod.Get, Status).Count == 4, Cancellation);
        Assert.Null(_clock.NextDue);
        Assert.False(_dialog.IsAvailable);

        _playback.PlayingFileId = "43";
        _playback.RaiseSubtitles([English], null);
        await _clock.WaitForTimerAsync(Cancellation);
        _playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));

        Assert.Null(_clock.NextDue);
        Assert.Equal(5, _silo.SentTo(HttpMethod.Get, Status).Count);
    }

    [Theory]
    [InlineData("failed", false)]
    [InlineData("cancelled", false)]
    [InlineData("failed", true)]
    public async Task ATrackListChangedDuringAJob_NeverLeavesTheOldSourcesOnOffer(string outcome, bool reopened)
    {
        _silo.On(HttpMethod.Post, Translate, Job("running", created: true))
            .On(HttpMethod.Get, Read, Job(outcome));
        await PlayAsync();
        await _dialog.OpenAsync();
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        _playback.RaiseSubtitles([English with { TrackId = "file:42:subtitle:3", CombinedIndex = 3 }], null);
        Assert.True(_dialog.IsBusy);
        Assert.True(_dialog.IsOpen);
        if (reopened)
        {
            _dialog.CloseCommand.Execute(null);
            await _dialog.OpenAsync();
        }

        await _clock.FireNextTimerAsync(Cancellation);
        await job.WaitAsync(Cancellation);

        Assert.False(_dialog.IsOpen);
        Assert.Equal(outcome == "failed" ? "The provider is unavailable." : "", _player.NoticeMessage);
        await _dialog.OpenAsync();
        Assert.Equal(3, Assert.Single(_dialog.Sources).Index);
        Assert.True(_dialog.CanSubmit);
    }

    [Fact]
    public async Task ATranslationOnlyServer_HidesTheActionForAnImageOnlyFile()
    {
        _silo.On(HttpMethod.Get, Status, Ok("""{"enabled":true,"transcribe_enabled":false}"""));
        await PlayAsync();
        _playback.RaiseSubtitles([English with { Codec = "pgs" }], null);
        await _dialog.OpenAsync();

        Assert.False(_dialog.IsAvailable);
        Assert.False(_dialog.IsOpen);
        Assert.Empty(_silo.SentTo(HttpMethod.Get, Quota));
    }

    [Fact]
    public async Task OnlySupportedSources_AreOffered_WithDistinctNamesAndTheirCombinedIndices()
    {
        await PlayAsync();
        _playback.RaiseSubtitles([
            English with { Codec = "hdmv_pgs_subtitle", CombinedIndex = 0 },
            English with { Source = "external", CombinedIndex = 1 },
            English,
            English with { Codec = "dvdsub", CombinedIndex = 3 },
            English with { Codec = "dvb_subtitle", CombinedIndex = 4 },
            English with { Codec = "mov_text", CombinedIndex = 5, Forced = true },
            English with { Source = "downloaded", Codec = "WebVTT", CombinedIndex = 6, HearingImpaired = true },
            English with { Source = "external", Codec = "srt", CombinedIndex = 7 },
            English with { Source = "live", Codec = "srt", CombinedIndex = 8 },
            English with { CombinedIndex = 9 },
            English with { Codec = "dvb_teletext", CombinedIndex = 10 },
        ], null);
        await _dialog.OpenAsync();

        Assert.True(_dialog.IsAvailable);
        Assert.Equal("Translate with AI…", _dialog.MenuLabel);
        Assert.True(_dialog.HasModes);
        Assert.False(_dialog.FromAudio);
        Assert.Equal("de", _dialog.Target?.Value);
        Assert.Equal([2, 5, 6, 7, 9], _dialog.Sources.Select(s => s.Index));
        Assert.Equal(["English · embedded · track 3", "English · Forced · embedded", "English · SDH · downloaded",
            "English · external", "English · embedded · track 10"], _dialog.Sources.Select(s => s.Label));
        Assert.Single(_silo.SentTo(HttpMethod.Get, Status));
    }

    [Fact]
    public async Task MiniView_ReleasesThePlayersKeys_AndRestoresThePanelWithItsChoices()
    {
        await PlayAsync();
        var visibility = new List<bool>();
        _dialog.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SubtitleAiViewModel.IsVisible))
            {
                visibility.Add(_dialog.IsVisible);
            }
        };
        await _dialog.OpenAsync();
        _dialog.FromAudio = true;
        var source = _dialog.Source;
        var target = _dialog.Target;
        var controls = new PlayerControlsIdle { IsPlaying = true, IsPanelOpen = _dialog.IsVisible };
        Assert.Equal(ControlsHold.Panel, controls.Hold);

        _dialog.IsCompact = true;

        Assert.True(_dialog.IsOpen);
        Assert.False(_dialog.IsVisible);
        Assert.False(_dialog.CanSubmit);
        Assert.Equal(ControlsHold.None, (controls with { IsMiniView = true, IsPanelOpen = _dialog.IsVisible }).Hold);
        await _dialog.SubmitCommand.ExecuteAsync(null);
        Assert.Empty(_silo.SentTo(HttpMethod.Post, Translate));

        _dialog.IsCompact = false;

        Assert.True(_dialog.IsVisible);
        Assert.True(_dialog.CanSubmit);
        Assert.Equal(source, _dialog.Source);
        Assert.Equal(target, _dialog.Target);
        Assert.Equal([true, false, true], visibility);
        Assert.Single(_silo.SentTo(HttpMethod.Get, Quota));
    }

    [Fact]
    public async Task AJobThatFinishesInMiniView_StillShowsTheTrack_AndDoesNotReopenThePanel()
    {
        _silo.On(HttpMethod.Post, Translate, Job("running", created: true))
            .On(HttpMethod.Get, Read, Job("completed"));
        await PlayAsync();
        await _dialog.OpenAsync();
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        await _clock.WaitForTimerAsync(Cancellation);

        _dialog.IsCompact = true;
        Assert.False(_dialog.IsVisible);
        await _clock.FireNextTimerAsync(Cancellation);
        await job.WaitAsync(Cancellation);
        _dialog.IsCompact = false;

        Assert.False(_dialog.IsVisible);
        Assert.False(_dialog.IsOpen);
        Assert.Equal(["91"], _playback.AddedSubtitles);
        Assert.Single(_silo.SentTo(HttpMethod.Post, Translate));
    }

    [Fact]
    public async Task ATranslation_FollowsItsJobEvenWithTheDialogClosed_AndShowsTheFinishedTrack()
    {
        _silo.On(HttpMethod.Post, Translate, Job("running", created: true))
            .On(HttpMethod.Get, Read, ScriptedSilo.NetworkError(), Job("completed"));
        await PlayAsync();
        await _dialog.OpenAsync();
        _engine.RaiseState(_engine.Current with { Position = TimeSpan.FromSeconds(5.5) });

        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        await _clock.WaitForTimerAsync(Cancellation);
        Assert.True(_dialog.IsBusy);
        Assert.Equal(40, _dialog.Progress);
        Assert.Contains("40 lines", _dialog.StatusText, StringComparison.Ordinal);
        _dialog.CloseCommand.Execute(null);
        Assert.False(_dialog.IsOpen);
        await _dialog.OpenAsync();
        Assert.False(_dialog.CanSubmit);
        await _dialog.SubmitCommand.ExecuteAsync(null);
        _dialog.CloseCommand.Execute(null);
        await _clock.FireNextTimerAsync(Cancellation);
        await _clock.FireNextTimerAsync(Cancellation);
        await job.WaitAsync(Cancellation);

        Assert.Equal("""{"media_file_id":"42","kind":"translate","source_index":2,"source_language":"en","target_language":"de","start_position":17.5}""",
            Assert.Single(_silo.SentTo(HttpMethod.Post, Translate)).Body);
        Assert.False(_dialog.IsBusy);
        Assert.Equal(["91"], _playback.AddedSubtitles);
        Assert.Empty(_silo.SentTo(HttpMethod.Post, Read + "/cancel"));
    }

    [Theory]
    [InlineData(true, "es", "transcribe", "")]
    [InlineData(true, "de", "transcribe_translate", "de")]
    [InlineData(false, "de", "transcribe", "")]
    public async Task Audio_UsesItsOrdinal_AndTranslatesOnlyWhenEnabledAndNeeded(bool translate, string language, string kind, string target)
    {
        if (!translate)
        {
            _silo.On(HttpMethod.Get, Status, Ok("""{"enabled":false,"transcribe_enabled":true}"""));
        }
        _silo.On(HttpMethod.Post, Translate, Job("completed", kind, 1, created: true));
        await PlayAsync();
        _playback.RaiseSubtitles([English with { Codec = "pgs" }], null);
        await _dialog.OpenAsync();

        Assert.Equal("Generate subtitles with AI…", _dialog.MenuLabel);
        Assert.True(_dialog.FromAudio);
        Assert.False(_dialog.HasModes);
        Assert.Equal(translate, _dialog.ShowsTarget);
        Assert.Equal("Spanish · 5.1 · default", _dialog.Source?.Label);
        _dialog.Target = _dialog.Languages.Single(l => l.Value == language);
        Assert.Equal("2 of 5 transcriptions left for the last 7 days.", _dialog.QuotaText);
        await _dialog.SubmitCommand.ExecuteAsync(null);

        using var json = JsonDocument.Parse(Assert.Single(_silo.SentTo(HttpMethod.Post, Translate)).Body!);
        var body = json.RootElement;
        Assert.Equal(kind, body.GetProperty("kind").GetString());
        Assert.Equal(1, body.GetProperty("source_index").GetInt32());
        Assert.Equal("es", body.GetProperty("source_language").GetString());
        Assert.Equal(target, body.GetProperty("target_language").GetString());
        Assert.Empty(_silo.SentTo(HttpMethod.Get, Read));
        Assert.Equal(["91"], _playback.AddedSubtitles);
        Assert.False(_dialog.IsOpen);
    }

    [Fact]
    public async Task AnEarlierQuotaRead_CannotReplaceANewerOne()
    {
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.On(HttpMethod.Get, Quota, () => reply.Task, Ok(Exhausted));
        await PlayAsync();
        var first = _dialog.OpenAsync();
        _dialog.FromAudio = true;
        Assert.False(_dialog.CanSubmit);
        _dialog.CloseCommand.Execute(null);

        await _dialog.OpenAsync();
        _dialog.FromAudio = true;
        reply.SetResult(await Ok(Limited)());
        await first.WaitAsync(Cancellation);

        Assert.True(_dialog.QuotaExhausted);
        Assert.False(_dialog.CanSubmit);
        Assert.Equal(2, _silo.SentTo(HttpMethod.Get, Quota).Count);
    }

    [Fact]
    public async Task AQuotaRejection_ReadsItAgain_AndStopsAudioOnly()
    {
        _silo.On(HttpMethod.Get, Quota, Ok(Limited), Ok(Exhausted), Ok("""{"limited":false,"remaining":0}"""))
            .On(HttpMethod.Post, Translate, ScriptedSilo.Problem(429, "rate_limited"));
        await PlayAsync();
        await _dialog.OpenAsync();
        _dialog.FromAudio = true;
        Assert.True(_dialog.CanSubmit);

        await _dialog.SubmitCommand.ExecuteAsync(null);

        Assert.Contains("1 transcription for the last 24 hours", _dialog.QuotaText, StringComparison.Ordinal);
        Assert.False(_dialog.CanSubmit);
        Assert.NotEmpty(_dialog.Error);
        await _dialog.SubmitCommand.ExecuteAsync(null);
        Assert.Single(_silo.SentTo(HttpMethod.Post, Translate));
        _dialog.FromAudio = false;
        Assert.True(_dialog.CanSubmit);
        Assert.Empty(_dialog.Error);
        Assert.Empty(_dialog.QuotaText);
        _dialog.CloseCommand.Execute(null);
        await _dialog.OpenAsync();
        _dialog.FromAudio = true;
        Assert.True(_dialog.CanSubmit);
        Assert.Empty(_dialog.QuotaText);
    }

    [Theory]
    [InlineData("profile")]
    [InlineData("account")]
    [InlineData("server")]
    [InlineData("session")]
    [InlineData("file")]
    [InlineData("leave")]
    [InlineData("end")]
    public async Task AnotherViewerFileOrSession_DropsPendingWork(string change)
    {
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.On(HttpMethod.Post, Translate, () => reply.Task);
        await PlayAsync();
        await _dialog.OpenAsync();
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        Assert.True(_dialog.IsBusy);
        Assert.NotEmpty(_dialog.StatusText);

        switch (change)
        {
            case "profile":
                _session.ProfileId = "8";
                _session.RaiseChanged();
                break;
            case "account":
                _session.Account = _session.Account! with { Id = "2" };
                _session.RaiseChanged();
                break;
            case "server":
                _session.ActiveServer = ScriptedSilo.Entry("other", new Uri("https://other.example"));
                _session.RaiseChanged();
                break;
            case "session":
                _playback.SessionId = "sess-2";
                _playback.RaiseSubtitles([English], null);
                break;
            case "file":
                _playback.PlayingFileId = "43";
                _playback.RaiseSubtitles([English], null);
                break;
            case "leave":
                _player.Leave();
                break;
            case "end":
                _playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));
                break;
        }
        reply.SetResult(await Job("completed", created: true)());
        await job.WaitAsync(Cancellation);

        Assert.False(_dialog.IsOpen);
        Assert.False(_dialog.IsBusy);
        Assert.Empty(_dialog.Error);
        Assert.Empty(_playback.AddedSubtitles);
        Assert.Null(_player.Notice);
    }

    // A version change names the other file before the server has started it, and the old one again when it does not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AVersionTheServerDidNotStart_LeavesTheJobFollowed(bool whileSubmitting)
    {
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.On(HttpMethod.Post, Translate, () => reply.Task).On(HttpMethod.Get, Read, Job("completed"));
        await PlayAsync();
        await _dialog.OpenAsync();
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        if (whileSubmitting)
        {
            _playback.PlayingFileId = "43";
        }
        reply.SetResult(await Job(whileSubmitting ? "completed" : "running", created: true)());
        await _clock.WaitForTimerAsync(Cancellation);
        _playback.PlayingFileId = "43";

        await _clock.FireNextTimerAsync(Cancellation);
        await _clock.WaitForTimerAsync(Cancellation);
        Assert.Empty(_playback.AddedSubtitles);
        Assert.True(_dialog.IsBusy);

        _playback.PlayingFileId = "42";
        _playback.RaiseSubtitles([English], null);
        await _clock.FireNextTimerAsync(Cancellation);
        await job.WaitAsync(Cancellation);

        Assert.Equal(["91"], _playback.AddedSubtitles);
        Assert.False(_dialog.IsBusy);
    }

    [Fact]
    public async Task ACompletedRead_AfterChangingFiles_CannotSelectTheTrack()
    {
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.On(HttpMethod.Post, Translate, Job("running", created: true))
            .On(HttpMethod.Get, Read, () =>
            {
                reading.TrySetResult();
                return reply.Task;
            });
        await PlayAsync();
        await _dialog.OpenAsync();
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        await _clock.FireNextTimerAsync(Cancellation);
        await reading.Task.WaitAsync(Cancellation);

        _playback.PlayingFileId = "43";
        _playback.RaiseSubtitles([English], null);
        reply.SetResult(await Job("completed")());
        await job.WaitAsync(Cancellation);

        Assert.False(_dialog.IsOpen);
        Assert.False(_dialog.IsBusy);
        Assert.Empty(_dialog.StatusText);
        Assert.Empty(_playback.AddedSubtitles);
        Assert.Null(_player.Notice);
    }

    [Fact]
    public async Task AfterSeveralFailedReads_RetryOnlyReadsTheSameJob()
    {
        _silo.On(HttpMethod.Post, Translate, Job("running", created: true))
            .On(HttpMethod.Get, Read, ScriptedSilo.NetworkError(), ScriptedSilo.NetworkError(),
                ScriptedSilo.NetworkError(), ScriptedSilo.NetworkError(), Job("completed"));
        await PlayAsync();
        await _dialog.OpenAsync();
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        foreach (double seconds in new[] { 1.5, 3, 6, 12 })
        {
            Assert.Equal(TimeSpan.FromSeconds(seconds), await _clock.FireNextTimerAsync(Cancellation));
        }
        await job.WaitAsync(Cancellation);
        Assert.True(_dialog.CanResumePolling);
        Assert.False(_dialog.CanSubmit);
        Assert.NotEmpty(_dialog.Error);

        var retry = _dialog.ResumePollingCommand.ExecuteAsync(null);
        await _clock.FireNextTimerAsync(Cancellation);
        await retry.WaitAsync(Cancellation);

        Assert.Single(_silo.SentTo(HttpMethod.Post, Translate));
        Assert.Equal(5, _silo.SentTo(HttpMethod.Get, Read).Count);
        Assert.Equal(["91"], _playback.AddedSubtitles);
    }

    [Fact]
    public async Task ACancelledAudioJob_ReportsTheResultAndRefreshesTheQuota()
    {
        _silo.On(HttpMethod.Get, Quota, Ok(Limited), Ok(Exhausted))
            .On(HttpMethod.Post, Translate, Job("pending", "transcribe_translate", 1, created: true))
            .On(HttpMethod.Post, Read + "/cancel", ScriptedSilo.NoContent())
            .On(HttpMethod.Get, Read, Job("cancelled", "transcribe_translate", 1));
        await PlayAsync();
        await _dialog.OpenAsync();
        _dialog.FromAudio = true;
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        await _clock.WaitForTimerAsync(Cancellation);
        await _dialog.CancelJobCommand.ExecuteAsync(null);
        await _clock.FireNextTimerAsync(Cancellation);
        await job.WaitAsync(Cancellation);

        Assert.Equal("Cancelled", _dialog.StatusText);
        Assert.True(_dialog.QuotaExhausted);
        Assert.False(_dialog.CanSubmit);
        Assert.Empty(_playback.AddedSubtitles);
    }

    [Fact]
    public async Task Cancel_DoesNotAssumeItWonTheRaceWithCompletion()
    {
        _silo.On(HttpMethod.Post, Translate, Job("pending", created: true))
            .On(HttpMethod.Post, Read + "/cancel", ScriptedSilo.NoContent())
            .On(HttpMethod.Get, Read, Job("completed"));
        await PlayAsync();
        await _dialog.OpenAsync();
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        await _clock.WaitForTimerAsync(Cancellation);

        await _dialog.CancelJobCommand.ExecuteAsync(null);
        Assert.False(_dialog.CanCancelJob);
        await _clock.FireNextTimerAsync(Cancellation);
        await job.WaitAsync(Cancellation);

        Assert.Single(_silo.SentTo(HttpMethod.Post, Read + "/cancel"));
        Assert.Equal(["91"], _playback.AddedSubtitles);
    }

    [Fact]
    public async Task AJobFailure_ShowsTheServersViewerFacingReason()
    {
        _silo.On(HttpMethod.Post, Translate, Job("running", created: true))
            .On(HttpMethod.Get, Read, Job("failed"));
        await PlayAsync();
        await _dialog.OpenAsync();
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        _dialog.CloseCommand.Execute(null);
        await _clock.FireNextTimerAsync(Cancellation);
        await job.WaitAsync(Cancellation);

        Assert.Equal("The provider is unavailable.", _player.NoticeMessage);
        Assert.Empty(_playback.AddedSubtitles);
        Assert.False(_dialog.IsBusy);
    }

    [Fact]
    public async Task AResponseForAnotherFile_NeverAddsATrack()
    {
        _silo.On(HttpMethod.Post, Translate, Job("running", created: true))
            .On(HttpMethod.Get, Read, Job("completed", file: "43"));
        await PlayAsync();
        await _dialog.OpenAsync();
        var job = _dialog.SubmitCommand.ExecuteAsync(null);
        await _clock.FireNextTimerAsync(Cancellation);
        await job.WaitAsync(Cancellation);

        Assert.NotEmpty(_dialog.Error);
        Assert.Empty(_playback.AddedSubtitles);
    }

    [Fact]
    public async Task AnUncertainSubmission_IsNotRepeatedOnReopening()
    {
        _silo.On(HttpMethod.Post, Translate, ScriptedSilo.NetworkError());
        await PlayAsync();
        await _dialog.OpenAsync();
        await _dialog.SubmitCommand.ExecuteAsync(null);
        _dialog.CloseCommand.Execute(null);
        await _dialog.OpenAsync();

        Assert.NotEmpty(_dialog.Error);
        Assert.True(_dialog.HasHeldRequest);
        Assert.False(_dialog.CanSubmit);
        await _dialog.SubmitCommand.ExecuteAsync(null);
        Assert.Single(_silo.SentTo(HttpMethod.Post, Translate));
        _dialog.DiscardHeldCommand.Execute(null);
        Assert.True(_dialog.CanSubmit);
        Assert.Empty(_dialog.Error);
        Assert.Single(_silo.SentTo(HttpMethod.Post, Translate));
    }

    public void Dispose() => _player.Dispose();
}
