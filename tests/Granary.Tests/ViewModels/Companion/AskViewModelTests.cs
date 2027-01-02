using Granary.Core.Playback;
using Granary.Core.ViewModels.Player.Companion;
using Granary.Tests.Profiles;
using static Granary.Tests.ViewModels.Companion.CompanionHarness;

namespace Granary.Tests.ViewModels.Companion;

/// <summary>A question is about the moment on screen, goes out once, and its answer never tells of things to come.</summary>
public sealed class AskViewModelTests : IDisposable
{
    private const string Answered = """
        { "state": "ready", "answer": "Ada did it.[1][2] She had the key.", "coverage": { "episodes_total": 4, "episodes_read": 4, "partial": false, "playing_subtitles": "ready" },
          "sources": [
            { "n": 1, "file_id": "42", "season": 2, "episode": 5, "start_seconds": 312.5, "text": "It was me." },
            { "n": 2, "file_id": "31", "season": 2, "episode": 3, "start_seconds": 61, "text": "I have the key." } ] }
        """;

    private readonly CompanionHarness _h = new();

    private AskViewModel Ask => _h.Companion.Ask!;

    public void Dispose() => _h.Dispose();

    private async Task ShowAsync(double at = 600.4)
    {
        await _h.PlayWithTabsAsync(at);
        ReportAt(at);
        _h.Companion.ToggleCommand.Execute(null);
        _h.Companion.SelectCommand.Execute(CompanionTab.Ask);
    }

    private void ReportAt(double at) => _h.Playback.ReportNow = () => Task.FromResult<AcceptedReport?>(new("sess-1", at, false, 0));

    private async Task AnswerAsync(string answer = Answered, double at = 600.4)
    {
        _h.Silo.On(HttpMethod.Post, Question, Ok(answer));
        await ShowAsync(at);
        Ask.Draft = " Who did it? ";
        await Ask.SendCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task BeforeAQuestion_ItSaysWhatAnAnswerUses_AndWhatIsSent()
    {
        await ShowAsync(at: 600);
        _h.At(601.2);

        Assert.Equal("Uses earlier episodes and this episode through 10:01.", Ask.Scope);
        Assert.Equal("Answers can use any earlier episode, including ones you haven’t watched.", Ask.Skipped);
        Assert.StartsWith("Sends your question and subtitles up to 10:01 to", Ask.Disclosure, StringComparison.Ordinal);
        Assert.Empty(_h.Bodies(Question));
    }

    [Fact]
    public async Task AQuestion_GoesOutAboutThePositionTheServerTook_AndItsAnswerNamesItsSources()
    {
        await AnswerAsync();

        var body = Assert.Single(_h.Bodies(Question));
        Assert.Equal(("42", "att-1", 600.4, "Who did it?"), (body.GetProperty("file_id").GetString(), body.GetProperty("playback_attempt_id").GetString(),
            body.GetProperty("at_seconds").GetDouble(), body.GetProperty("question").GetString()));
        Assert.Equal(("Who did it?", "", ""), (Ask.Question, Ask.Draft, Ask.Scope));
        Assert.Equal(["Ada did it.", "", " She had the key."], Ask.Answer.Select(p => p.Text));
        Assert.Equal([1, 2], Ask.Answer[1].Pins);
        Assert.Equal(["This episode · 5:12", "S2 · E3 · 1:01"], Ask.Sources.Select(s => s.Place));
        Assert.Equal([true, false], Ask.Sources.Select(s => s.CanReplay));
        Assert.Equal("", Ask.Coverage);
        Assert.Null(Ask.Notice);
    }

    [Theory]
    [InlineData("ab", false)]
    [InlineData("  ab  ", false)]
    [InlineData("abc", true)]
    public async Task OnlyAQuestionTheServerTakes_CanBeSent(string draft, bool canSend)
    {
        await ShowAsync();

        Ask.Draft = draft;

        Assert.Equal(canSend, Ask.CanSend);
    }

    [Fact]
    public async Task ALongQuestion_IsCutAt300Characters_NeverInsideOne()
    {
        await ShowAsync();

        Ask.Draft = string.Concat(Enumerable.Repeat("😀", 301));

        Assert.Equal(600, Ask.Draft.Length);
        Assert.True(Ask.CanSend);
    }

    [Theory]
    [InlineData(604.0)]
    [InlineData(null)]
    public async Task WithoutAReportOfThePlaceOnScreen_NothingIsSent(double? reported)
    {
        await ShowAsync();
        _h.Playback.ReportNow = () => Task.FromResult(reported is { } at ? new AcceptedReport("sess-1", at, false, 0) : null);
        Ask.Draft = "Who did it?";

        await Ask.SendCommand.ExecuteAsync(null);

        Assert.Empty(_h.Bodies(Question));
        Assert.Equal(reported is null ? "Couldn’t get an answer. Try again in a moment." : "Silo couldn’t match where you are in the video. Try asking again.",
            Ask.Notice!.Text);
        Assert.Equal("Who did it?", Ask.Draft);
    }

    [Theory]
    [InlineData(600.9, 600.9)]
    [InlineData(601.2, 600.4)]
    public async Task TheMomentAskedAbout_IsNeverALaterSecondThanTheOneOnScreen(double reported, double asked)
    {
        _h.Silo.On(HttpMethod.Post, Question, Ok(Answered));
        await ShowAsync();
        ReportAt(reported);
        Ask.Draft = "Who did it?";

        await Ask.SendCommand.ExecuteAsync(null);

        Assert.Equal(asked, _h.Bodies(Question)[0].GetProperty("at_seconds").GetDouble());
    }

    [Theory]
    [InlineData(429, 12, "Too many questions", "Try again in 12 seconds.")]
    [InlineData(429, null, "Couldn’t get an answer. Try again in a moment.", "")]
    [InlineData(422, null, "Silo couldn’t match where you are in the video. Try asking again.", "")]
    [InlineData(409, null, "Ask isn’t available right now. An administrator can check AI and library settings.", "")]
    [InlineData(503, null, "Couldn’t get an answer. Try again in a moment.", "")]
    public async Task ARefusedQuestion_SaysWhy_StaysInTheBox_AndIsNotSentAgainByItself(int status, int? retryAfter, string text, string detail)
    {
        _h.Silo.On(HttpMethod.Post, Question, ScriptedSilo.Problem(status, "refused", retryAfter is { } s ? TimeSpan.FromSeconds(s) : null));
        await ShowAsync();
        Ask.Draft = "Who did it?";

        await Ask.SendCommand.ExecuteAsync(null);

        Assert.Equal((text, detail, false), (Ask.Notice!.Text, Ask.Notice.Detail, Ask.Notice.IsBusy));
        Assert.Equal("Who did it?", Ask.Draft);
        Assert.True(Ask.CanSend);
        Assert.Null(_h.Clock.NextDue);
        Assert.Single(_h.Bodies(Question));
    }

    [Fact]
    public async Task AQuestion_IsNotSentAgainOverTheSavedAddress_WhenTheHomeNetworkBreaksOff()
    {
        await AnswerAsync();

        Assert.True(Assert.Single(_h.Silo.SentTo(HttpMethod.Post, Question)).SingleAttempt);
    }

    [Fact]
    public async Task WhileTheSubtitlesAreRead_TheSameQuestionGoesOutAgain_AboutTheSameMoment()
    {
        _h.Silo.On(HttpMethod.Post, Question, Ok("""{"state":"preparing","retry_after_seconds":5}"""), Ok(Answered));
        await ShowAsync();
        Ask.Draft = "Who did it?";
        await Ask.SendCommand.ExecuteAsync(null);
        Assert.Equal(("Reading subtitles…", "Nothing has been sent to the AI provider yet."), (Ask.Notice!.Text, Ask.Notice.Detail));
        Assert.False(Ask.CanSend);
        _h.At(604);

        Assert.Equal(TimeSpan.FromSeconds(5), await _h.Clock.FireNextTimerAsync(TestContext.Current.CancellationToken));
        await Until(() => Ask.Answer.Count > 0, "the answer shows");

        Assert.Equal([600.4, 600.4], _h.Bodies(Question).Select(b => b.GetProperty("at_seconds").GetDouble()));
        Assert.Equal(1, _h.Playback.ReportsAsked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheWaitForTheSubtitles_EndsOnceTheSectionIsLeft_OrTheTitleWentOn(bool isLeft)
    {
        _h.Silo.On(HttpMethod.Post, Question, Ok("""{"state":"preparing","retry_after_seconds":5}"""));
        await ShowAsync();
        Ask.Draft = "Who did it?";
        await Ask.SendCommand.ExecuteAsync(null);

        if (isLeft)
        {
            _h.Companion.SelectCommand.Execute(CompanionTab.JustSaid);
        }
        else
        {
            _h.At(621);
        }
        _h.Clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(("Subtitles are still being prepared", "Send again to ask from where you are now."), (Ask.Notice!.Text, Ask.Notice.Detail));
        Assert.Single(_h.Bodies(Question));
        Assert.Equal("Who did it?", Ask.Draft);
    }

    [Fact]
    public async Task ASourceOfThisFile_PlaysFromTwoSecondsBefore_AndTheBannerLeadsBack()
    {
        await AnswerAsync();

        Ask.Sources[0].ReplayCommand.Execute(null);
        _h.At(310.5);
        _h.At(330);

        Assert.Equal([310.5], _h.Playback.Seeks);
        Assert.Equal(("Answered at 10:00 · replaying 5:12", "Back to 10:00"), (Ask.Banner, Ask.BackLabel));
        Assert.Equal(("This episode · 5:12 · Replaying", true), (Ask.Sources[0].Place, Ask.Sources[0].IsCurrent));
        Assert.Equal("Who did it?", Ask.Question);

        Ask.BackToAskedCommand.Execute(null);
        _h.At(600.4);

        Assert.Equal(600.4, _h.Playback.Seeks[^1]);
        Assert.Equal(("", false), (Ask.Banner, Ask.Sources[0].IsCurrent));
        Assert.Equal("Who did it?", Ask.Question);
    }

    [Fact]
    public async Task ANumberInTheAnswer_LightsItsSource()
    {
        await AnswerAsync();

        Ask.Light(2);

        Assert.Equal([false, true], Ask.Sources.Select(s => s.IsCurrent));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnceTheViewerIsBackBeforeTheMoment_TheAnswerGoes(bool bySeek)
    {
        await AnswerAsync();

        if (bySeek)
        {
            _h.Player.SeekTo(600);
        }
        else
        {
            _h.At(599);
        }

        Assert.Equal("", Ask.Question);
        Assert.Empty(Ask.Answer);
        Assert.NotEqual("", Ask.Scope);
    }

    [Fact]
    public async Task ASeekForward_OrAStreamThatSettles_LeavesTheAnswer()
    {
        await AnswerAsync();

        _h.At(600);
        _h.At(599.5);
        _h.Player.SeekTo(900);
        _h.At(900);

        Assert.NotEmpty(Ask.Answer);
    }

    [Fact]
    public async Task AnswersThatDoNotSay_SayUpToWhere()
    {
        await AnswerAsync("""
            { "state": "ready", "answer": null, "coverage": { "episodes_total": 4, "episodes_read": 3, "partial": true, "playing_subtitles": "ready" } }
            """);

        Assert.Equal("The episodes so far don’t say. Ask about something that has already happened through 10:00.", Ask.Notice!.Text);
        Assert.Equal("Based on 3 of 4 earlier episodes.", Ask.Coverage);
        Assert.Empty(Ask.Answer);
    }

    [Fact]
    public async Task WithNothingToRead_OnlyThatIsSaid()
    {
        await AnswerAsync("""
            { "state": "ready", "answer": null, "coverage": { "episodes_total": 0, "episodes_read": 0, "partial": false, "playing_subtitles": "none" } }
            """);

        Assert.Equal(("No text subtitles for this video.", ""), (Ask.Notice!.Text, Ask.Coverage));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("And why?", "And why?")]
    public async Task AChangeOfAccess_TakesTheAnswer_AndLeavesWhatIsTyped(string draft, string left)
    {
        await AnswerAsync();
        Ask.Draft = draft;

        Ask.Withdraw();

        Assert.Equal(("", left), (Ask.Question, Ask.Draft));
        Assert.Empty(Ask.Sources);
    }

    [Fact]
    public async Task AnotherAttemptOfTheSameFile_KeepsThePanel_ButNotTheAnswer()
    {
        await AnswerAsync();
        Ask.Draft = "And why?";

        _h.Playback.AttemptId = "att-2";
        _h.Playback.RaiseSubtitles([], null);

        Assert.True(_h.Companion.IsOpen);
        Assert.Equal(("", ""), (Ask.Question, Ask.Draft));
    }

    [Fact]
    public void AnAnswersNumbers_KeepThePunctuationAfterThem()
    {
        var pieces = AskAnswerPiece.Split("He left[3][1]. Then [a] note, <b>x</b>[12345].");

        Assert.Equal(["He left", ".", " Then [a] note, <b>x</b>[12345]."], pieces.Select(p => p.Text));
        Assert.Equal([3, 1], pieces[1].Pins);
    }

    [Fact]
    public void NumbersWithACommaBetweenThem_AreAllSources()
    {
        var pieces = AskAnswerPiece.Split("He left[1],[2].");

        Assert.Equal(["He left", ",", "."], pieces.Select(p => p.Text));
        Assert.Equal([1, 2], pieces.SelectMany(p => p.Pins));
    }

    [Fact]
    public async Task NewsOfTheRoom_KeepsTheAnswersRows_WhileTheViewerMayDoTheSame()
    {
        await AnswerAsync();
        var (answer, sources) = (Ask.Answer, Ask.Sources);

        _h.Companion.FollowRoom();

        Assert.Same(answer, Ask.Answer);
        Assert.Same(sources, Ask.Sources);
    }
}
