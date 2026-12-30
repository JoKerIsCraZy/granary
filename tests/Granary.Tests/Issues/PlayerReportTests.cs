using Granary.Core.Api;
using Granary.Core.Api.Issues;
using Granary.Core.Issues;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Issues;
using Granary.Tests.Fakes;
using Granary.Tests.Playback;
using Granary.Tests.Profiles;
using static Granary.Tests.Playback.ServerPlaybackFixture;

namespace Granary.Tests.Issues;

/// <summary>The playing movie or episode, through a real server playback and report dialog against a scripted server.</summary>
public sealed class PlayerReportTests : IDisposable
{
    private const string Available = """{ "state": "available", "allowed": true, "categories": ["video", "subtitles"] }""";
    private const string WithTracker = """{ "state": "available", "allowed": true, "categories": ["video"], "shared_with_tracker": true }""";
    private const string Sent = """{ "id": "r1", "issue_id": "i1", "status": "open", "category": "video" }""";

    private readonly ServerPlaybackFixture _fixture = new();
    private readonly PlayerViewModel _player;
    private readonly ReportProblemViewModel _dialog;
    private readonly IssueReporting _reporting;
    private ServerPlayback? _stream;

    public PlayerReportTests()
    {
        _fixture.SessionManager.Account = new("viewer", "alex", "", "user", [], true, false, null);
        _fixture.Silo.On(HttpMethod.Get, IssuesApi.StatusPath, Ok(Available));
        _fixture.Silo.On(HttpMethod.Post, IssuesApi.IssuesPath, Created(Sent));
        var api = new IssuesApi(_fixture.Silo.Http);
        _reporting = new IssueReporting(_fixture.SessionManager, api, _fixture.Time, _fixture.Logs.For<IssueReporting>());
        _player = new PlayerViewModel(_fixture.Engine, new ImmediateDispatcher(), new RecordingNavigation(),
            () => _stream = _fixture.Create(), new PlaybackStops(), _fixture.Time);
        _dialog = new ReportProblemViewModel(_reporting, api, _fixture.SessionManager, _fixture.Logs.For<ReportProblemViewModel>());
        _dialog.Attach(_player);
    }

    private IReadOnlyList<SentRequest> Reads => _fixture.Silo.SentTo(HttpMethod.Get, IssuesApi.StatusPath);

    private IReadOnlyList<SentRequest> Posts => _fixture.Silo.SentTo(HttpMethod.Post, IssuesApi.IssuesPath);

    private async Task PlayAsync(string contentId = MovieId, double seconds = 12.5)
    {
        await _player.StartAsync(PlayRequest.Resume(contentId));
        _fixture.Engine.RaiseState(Frame(seconds));
        await _dialog.Refreshing;
    }

    private async Task OpenAsync()
    {
        Assert.True(_dialog.Open());
        await _dialog.Opening;
        _dialog.ChooseCategoryCommand.Execute(_dialog.Categories.Single(c => c.Value == IssueCategories.Video));
    }

    [Fact]
    public async Task Reporting_UsesThePlayingVersionAndSourceTime_AtTheMomentTheDialogOpened()
    {
        // The plan requested 9 but plays 10, starting 598 seconds into the title.
        _fixture.Silo.On(HttpMethod.Post, StartPath, Created(PlaybackPayloads.TranscodeDecision));
        _fixture.Silo.On(HttpMethod.Delete, OtherStopPath, Ok(PlaybackPayloads.StopCompleted));
        _fixture.Silo.On(HttpMethod.Get, "api/v2/settings/values/effective", Ok("""
            { "items": [ { "key": "player.subtitle_sync_ms", "value": -250, "source": "profile" } ], "revision": 4 }
            """));
        _fixture.Engine.Stats = new PlaybackStats(1280, 720, 4, 17, "d3d11va");
        await PlayAsync(seconds: 156.1236);
        Assert.True(_dialog.IsOffered);
        Assert.False(_fixture.Engine.Current.IsPaused);

        await OpenAsync();

        Assert.True(_fixture.Engine.Current.IsPaused);
        Assert.Equal("Heat · at 12:34", _dialog.Subject);
        Assert.Equal("Playback details (version and timestamp) are included.", _dialog.Included);
        Assert.False(_dialog.ShowsVersions);
        Assert.Empty(Posts);

        _fixture.Engine.RaiseState(Frame(165));
        _fixture.Engine.Stats = PlaybackStats.None;
        _dialog.Note = "  Stutters  ";
        await _dialog.SendCommand.ExecuteAsync(null);

        var post = Assert.Single(Posts);
        Assert.Equal(("viewer", "7"), (post.AsAccount, post.AsProfile));
        var body = _fixture.Body(HttpMethod.Post, IssuesApi.IssuesPath);
        Assert.Equal(["category", "client_observations", "description", "media_file_id", "playback_session_id", "position_ms", "submission_id", "target"],
            body.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("video", body.GetProperty("category").GetString());
        Assert.Equal("Stutters", body.GetProperty("description").GetString());
        Assert.Equal("movie", body.GetProperty("target").GetProperty("kind").GetString());
        Assert.Equal(MovieId, body.GetProperty("target").GetProperty("content_id").GetString());
        Assert.Equal("10", body.GetProperty("media_file_id").GetString());
        Assert.Equal(OtherSession, body.GetProperty("playback_session_id").GetString());
        Assert.Equal(754124, body.GetProperty("position_ms").GetInt64());
        var observations = body.GetProperty("client_observations");
        Assert.Equal(["decode_engine", "dropped_frames", "subtitle_delay_ms"], observations.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(4, observations.GetProperty("dropped_frames").GetInt64());
        Assert.Equal(-250, observations.GetProperty("subtitle_delay_ms").GetInt32());
        Assert.Equal("libmpv", observations.GetProperty("decode_engine").GetString());
        Assert.True(_dialog.IsSent);
        Assert.False(_dialog.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task AnEpisode_NamesTheSeriesAndEpisode_AndNeverSendsFilenamesOrUnknownMeasurements()
    {
        _fixture.Silo.On(HttpMethod.Get, "api/v2/watch/" + EpisodeId, Ok(PlaybackPayloads.WatchEpisodeTwoParts));
        _fixture.Silo.On(HttpMethod.Get, "api/v2/watch/" + EpisodeId + "/trickplay", ScriptedSilo.Problem(404, ProblemCodes.NotFound));
        _fixture.Silo.On(HttpMethod.Post, StartPath, Created(PlaybackPayloads.StartOpaqueIds.Replace("\"42\"", "\"7\"", StringComparison.Ordinal)));
        _fixture.Engine.Stats = new PlaybackStats(0, 0, -1, -1, "private driver description");
        await PlayAsync(EpisodeId, 3845.2);
        await OpenAsync();

        Assert.Equal("Severance · S01E05 · The You You Are · at 1:04:05", _dialog.Subject);
        await _dialog.SendCommand.ExecuteAsync(null);

        var body = _fixture.Body(HttpMethod.Post, IssuesApi.IssuesPath);
        Assert.Equal("episode", body.GetProperty("target").GetProperty("kind").GetString());
        Assert.Equal(EpisodeId, body.GetProperty("target").GetProperty("content_id").GetString());
        Assert.Equal("7", body.GetProperty("media_file_id").GetString());
        Assert.Equal(Session, body.GetProperty("playback_session_id").GetString());
        Assert.Equal("""{"decode_engine":"libmpv"}""", body.GetProperty("client_observations").GetRawText());
        Assert.DoesNotContain("Severance", Assert.Single(Posts).Body!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangingStreams_DoesNotPairThePreviousTimeWithTheNewFile()
    {
        _fixture.Silo.On(HttpMethod.Post, StartPath, Created(PlaybackPayloads.TranscodeDecision));
        _fixture.Silo.On(HttpMethod.Post, OtherReplanPath, Ok(StartedAgain));
        _fixture.Silo.On(HttpMethod.Delete, OtherStopPath, Ok(PlaybackPayloads.StopCompleted));
        await PlayAsync(seconds: 2);
        await OpenAsync();

        _player.SeekTo(100);
        await _stream!.Recovery;
        Assert.Equal(2, _fixture.Engine.Loaded.Count);
        Assert.False(_dialog.IsOffered);
        _fixture.Engine.RaiseState(Frame(100, paused: true));
        await _dialog.Refreshing;

        await _dialog.SendCommand.ExecuteAsync(null);
        var first = _fixture.Body(HttpMethod.Post, IssuesApi.IssuesPath);
        Assert.Equal("10", first.GetProperty("media_file_id").GetString());
        Assert.Equal(600000, first.GetProperty("position_ms").GetInt64());

        _dialog.FinishCommand.Execute(null);
        await OpenAsync();
        await _dialog.SendCommand.ExecuteAsync(null);
        var second = _fixture.Body(HttpMethod.Post, IssuesApi.IssuesPath, 1);
        Assert.Equal("42", second.GetProperty("media_file_id").GetString());
        Assert.Equal(100000, second.GetProperty("position_ms").GetInt64());
    }

    [Fact]
    public async Task Cancel_DiscardsTheReport_AndOpeningAgainTakesTheNewMoment()
    {
        await PlayAsync();
        await OpenAsync();
        _dialog.Note = "A draft";
        _dialog.FinishCommand.Execute(null);
        await _dialog.SendCommand.ExecuteAsync(null);
        Assert.Empty(Posts);

        _fixture.Engine.RaiseState(Frame(-0.02, paused: true));
        _fixture.Engine.Stats = new PlaybackStats(1280, 720, 0, 1, "no");
        int pauses = _fixture.Engine.PauseRequests.Count;
        await OpenAsync();

        Assert.Equal("Heat · at 0:00", _dialog.Subject);
        Assert.Empty(_dialog.Note);
        Assert.Equal(pauses, _fixture.Engine.PauseRequests.Count);
        await _dialog.SendCommand.ExecuteAsync(null);

        var body = _fixture.Body(HttpMethod.Post, IssuesApi.IssuesPath);
        Assert.Equal(0, body.GetProperty("position_ms").GetInt64());
        Assert.Equal(0, body.GetProperty("client_observations").GetProperty("dropped_frames").GetInt64());
    }

    [Fact]
    public async Task ThePlayer_WaitsForFreshDisclosure_AndRetriesWithTheOriginalSnapshot()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Get, IssuesApi.StatusPath, Ok(Available), After(gate.Task, Ok(WithTracker)));
        _fixture.Silo.On(HttpMethod.Post, IssuesApi.IssuesPath, ScriptedSilo.NetworkError(), Created(Sent));
        await PlayAsync();
        Assert.True(_dialog.Open());
        _dialog.ChooseCategoryCommand.Execute(_dialog.Categories[0]);
        Assert.Empty(_dialog.Intro);
        Assert.Equal("Playback details (version and timestamp) are included.", _dialog.Disclosure);
        Assert.False(_dialog.SendCommand.CanExecute(null));
        _fixture.Engine.RaiseState(Frame(20));
        gate.SetResult();
        await _dialog.Opening;

        Assert.Equal(2, Reads.Count);
        Assert.All(Reads, read => Assert.Equal(("viewer", "7"), (read.AsAccount, read.AsProfile)));
        Assert.Contains("issue tracker", _dialog.Intro, StringComparison.Ordinal);
        await _dialog.SendCommand.ExecuteAsync(null);
        Assert.Single(Posts);
        Assert.True(_dialog.HasError);

        _fixture.Engine.RaiseState(Frame(25));
        await _dialog.SendCommand.ExecuteAsync(null);
        Assert.Equal(2, Posts.Count);
        Assert.Equal(Posts[0].Body, Posts[1].Body);
        Assert.Equal(12500, _fixture.Body(HttpMethod.Post, IssuesApi.IssuesPath).GetProperty("position_ms").GetInt64());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(503)]
    public async Task AViewerWhoCannotReport_HasNoEntry_AndPlaybackIsLeftAlone(int status)
    {
        _fixture.Silo.On(HttpMethod.Get, IssuesApi.StatusPath, status == 0 ? Ok("""{ "state": "available", "allowed": false }""")
            : ScriptedSilo.Problem(status, status == 409 ? ProblemCodes.CapabilityDisabled : ProblemCodes.NotFound));

        await PlayAsync();

        Assert.False(_dialog.IsOffered);
        Assert.False(_dialog.Open());
        Assert.False(_fixture.Engine.Current.IsPaused);
        Assert.Empty(Posts);
    }

    [Fact]
    public async Task ACanceledOpening_CannotPutTheEntryBackAfterReportingWasTurnedOff()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Get, IssuesApi.StatusPath, Ok(Available), After(gate.Task, Ok(Available)),
            ScriptedSilo.Problem(409, ProblemCodes.CapabilityDisabled));
        await PlayAsync();
        Assert.True(_dialog.Open());
        var firstRead = _dialog.Opening;
        _dialog.FinishCommand.Execute(null);

        Assert.True(_dialog.Open());
        await _dialog.Opening;
        Assert.True(_dialog.IsDone);
        Assert.False(_dialog.IsOffered);

        gate.SetResult();
        await firstRead;

        Assert.False(_dialog.IsOffered);
        Assert.False(_dialog.Open());
        Assert.Empty(Posts);
    }

    [Fact]
    public async Task AnOpenDialog_FollowsARefusalThatIsNewerThanItsOwnRead()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Get, IssuesApi.StatusPath, Ok(Available), After(gate.Task, Ok(WithTracker)));
        await PlayAsync();
        Assert.True(_dialog.Open());

        _reporting.TurnedOff(IssueReporter.Of(_fixture.SessionManager)!);
        gate.SetResult();
        await _dialog.Opening;

        Assert.False(_reporting.Status!.CanReport);
        Assert.False(_dialog.IsOffered);
        Assert.True(_dialog.IsDone);
        Assert.DoesNotContain("issue tracker", _dialog.Intro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOpenDialog_ShowsItsOwnAnswer_NotAnOlderOne_WhileANewerReadIsOnItsWay()
    {
        var own = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var newer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Get, IssuesApi.StatusPath, Ok(Available), After(own.Task, Ok(WithTracker)), After(newer.Task, Ok(WithTracker)));
        await PlayAsync();
        Assert.True(_dialog.Open());
        var later = _reporting.ReadAsync(TestContext.Current.CancellationToken);

        own.SetResult();
        await _dialog.Opening;

        // Before the dialog opened, reports did not go to a tracker.
        Assert.Contains("issue tracker", _dialog.Intro, StringComparison.Ordinal);
        newer.SetResult();
        Assert.True((await later).SharedWithTracker);
    }

    [Fact]
    public async Task ADirectSource_AnUnsupportedTitle_AndAStreamStillLoading_DoNotAskForReports()
    {
        await _player.StartAsync(PlayRequest.Direct("https://example.test/movie"));
        _fixture.Engine.RaiseState(Frame(45));
        Assert.False(_dialog.IsOffered);
        _fixture.Silo.On(HttpMethod.Get, "api/v2/watch/" + MovieId, Ok(PlaybackPayloads.WatchStateOk.Replace("\"movie\"", "\"audiobook\"", StringComparison.Ordinal)));
        await PlayAsync();
        Assert.False(_dialog.IsOffered);
        _fixture.Silo.On(HttpMethod.Get, "api/v2/watch/" + MovieId, Ok(PlaybackPayloads.WatchStateOk));
        await _player.StartAsync(PlayRequest.Resume(MovieId));
        Assert.False(_dialog.IsOffered);
        Assert.Empty(Reads);
        Assert.False(_dialog.Open());
    }

    [Fact]
    public async Task StartingThePlayerAgain_DiscardsTheOldDraftAndUsesTheNewSession()
    {
        await PlayAsync();
        await OpenAsync();
        _dialog.Note = "The previous stream";
        _fixture.Silo.On(HttpMethod.Post, StartPath, Created(StartedAgain));
        _fixture.Silo.On(HttpMethod.Delete, OtherStopPath, Ok(PlaybackPayloads.StopCompleted));

        await PlayAsync(seconds: 70);
        await _dialog.SendCommand.ExecuteAsync(null);

        Assert.True(_dialog.IsDone);
        Assert.Empty(Posts);
        await OpenAsync();
        Assert.Empty(_dialog.Note);
        Assert.Equal("Heat · at 1:10", _dialog.Subject);
        await _dialog.SendCommand.ExecuteAsync(null);
        Assert.Equal(OtherSession, _fixture.Body(HttpMethod.Post, IssuesApi.IssuesPath).GetProperty("playback_session_id").GetString());
    }

    [Fact]
    public async Task LeavingThePlayer_ClosesTheDraft_AndAStaleCommandCannotSendIt()
    {
        await PlayAsync();
        await OpenAsync();

        _player.Leave();
        await _dialog.SendCommand.ExecuteAsync(null);

        Assert.True(_dialog.IsDone);
        Assert.False(_dialog.IsOffered);
        Assert.Empty(Posts);
    }

    [Theory]
    [InlineData("server")]
    [InlineData("account")]
    [InlineData("profile")]
    [InlineData("request")]
    public async Task APlaybackReport_NeverGoesOutUnderAnotherSignIn(string change)
    {
        await PlayAsync();
        await OpenAsync();
        switch (change)
        {
            case "server":
                _fixture.SessionManager.ActiveServer = ScriptedSilo.Entry("other", ScriptedSilo.Base);
                break;
            case "account":
                _fixture.SessionManager.Account = _fixture.SessionManager.Account! with { Id = "other" };
                break;
            case "profile":
                _fixture.SessionManager.ProfileId = "8";
                break;
            case "request":
                _fixture.Silo.ActingAccount = () => "other";
                break;
        }

        await _dialog.SendCommand.ExecuteAsync(null);

        Assert.Empty(Posts);
        Assert.True(_dialog.IsDone);
        Assert.False(_dialog.Open());
    }

    [Fact]
    public async Task ANewAccountWithTheSameProfileId_CannotReportTheOldPlayback()
    {
        await PlayAsync();
        _fixture.SessionManager.Account = _fixture.SessionManager.Account! with { Id = "other" };
        Assert.Null(_reporting.Status);
        await _reporting.ReadAsync(TestContext.Current.CancellationToken);

        Assert.False(_dialog.IsOffered);
        Assert.False(_dialog.Open());
        Assert.Empty(Posts);
    }

    public void Dispose()
    {
        _dialog.Detach();
        _player.Dispose();
    }
}
