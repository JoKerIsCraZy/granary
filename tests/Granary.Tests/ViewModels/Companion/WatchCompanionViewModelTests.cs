using System.Net;
using Granary.Core.Api.Playback;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.ViewModels.Player.Companion;
using Granary.Tests.Profiles;
using static Granary.Tests.ViewModels.Companion.CompanionHarness;

namespace Granary.Tests.ViewModels.Companion;

/// <summary>When the companion is there, which sections it has, and what ends it.</summary>
public sealed class WatchCompanionViewModelTests : IDisposable
{
    private readonly CompanionHarness _h = new();

    private WatchCompanionViewModel Companion => _h.Companion;

    public void Dispose() => _h.Dispose();

    [Theory]
    [InlineData("""{"state":"unavailable","allowed":true,"recaps":true,"ask":true}""")]
    [InlineData("""{"state":"available","allowed":false,"recaps":true,"ask":true}""")]
    [InlineData(null)]
    public async Task AServerThatDoesNotOfferIt_HasNoButton_AndIsAskedNothingElse(string? capability)
    {
        _h.Silo.On(HttpMethod.Get, Capability, capability is null ? ScriptedSilo.Problem(404, "not_found") : Ok(capability));

        await _h.PlayAsync(isOffered: false);
        await Until(() => _h.Queries(Capability).Count == 1, "the server is asked");
        Companion.ToggleCommand.Execute(null);

        Assert.False(Companion.IsOffered);
        Assert.False(Companion.IsOpen);
        Assert.Single(_h.Silo.Sent);
    }

    [Fact]
    public async Task ATitleWithoutAnAttempt_SuchAsADownload_AsksNothing()
    {
        await _h.Player.StartAsync(PlayRequest.Resume("ep-5"));
        _h.Playback.PlayingFileId = "42";
        _h.Playback.RaiseSubtitles([], null);
        _h.Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        _h.At(90);

        Assert.False(Companion.IsOffered);
        Assert.Empty(_h.Silo.Sent);
    }

    [Fact]
    public async Task WithItsButtonHidden_TheServerIsAskedNothing_UntilItShowsAgain()
    {
        _h.Buttons.SetShown(PlayerButton.Companion, false);

        await _h.PlayAsync(isOffered: false);
        Assert.False(Companion.IsOffered);
        Assert.Empty(_h.Silo.Sent);

        _h.Buttons.SetShown(PlayerButton.Companion, true);
        await Until(() => Companion.IsOffered, "the companion is offered");
    }

    [Fact]
    public async Task ItsButtonHiddenWhileItIsOpen_ClosesIt()
    {
        await _h.PlayWithTabsAsync();
        Companion.ToggleCommand.Execute(null);

        _h.Buttons.SetShown(PlayerButton.Companion, false);

        Assert.True(Companion is { IsOffered: false, IsOpen: false });
    }

    [Fact]
    public async Task AnEpisode_HasAllFourSections_AndOpensOnJustSaid()
    {
        await _h.PlayWithTabsAsync(at: 90.8);

        Companion.ToggleCommand.Execute(null);
        await Until(() => Companion.JustSaid!.Lines.Count == 2, "the lines show");

        Assert.True(Companion is { HasPreviously: true, HasRecaps: true, HasAsk: true, IsVisible: true });
        Assert.Equal((CompanionTab.JustSaid, "Just said"), (Companion.Tab, Companion.Title));
        Assert.Equal("?file_id=42&at=90", _h.Queries(Lines).Single());
        Assert.Empty(_h.Engine.PauseRequests);
    }

    [Fact]
    public async Task AServerWithoutRecapsAndQuestions_HasJustSaidAlone_AndReadsNoRecaps()
    {
        _h.Silo.On(HttpMethod.Get, Capability, Ok("""{"state":"available","allowed":true,"recaps":false,"ask":false}"""));

        await _h.PlayAsync();

        Assert.False(Companion.HasTabs);
        Assert.Empty(_h.Queries(Recaps));
    }

    [Fact]
    public async Task ALibraryThatIsOff_HasJustSaidAlone()
    {
        _h.RecapsOf = _ => Read(Off, Off);

        await _h.PlayAsync();
        await Until(() => _h.Queries(Recaps).Count == 1, "the recaps are read");

        Assert.True(Companion.IsOffered);
        Assert.False(Companion.HasTabs);
    }

    [Fact]
    public async Task AMovie_HasNoPreviously()
    {
        _h.RecapsOf = _ => Read("""{"state":"empty","reason":"not_an_episode"}""");

        await _h.PlayWithTabsAsync();

        Assert.True(Companion is { HasPreviously: false, HasRecaps: true, HasAsk: true });
    }

    [Fact]
    public async Task ARecapReadThatFailed_IsTriedAgainAsThePanelOpens()
    {
        _h.Silo.OnUrl(HttpMethod.Get, Recaps, (_, _) => ScriptedSilo.Problem(403, "forbidden")());
        await _h.PlayAsync();
        await Until(() => _h.Queries(Recaps).Count == 1, "the recaps are read");
        Assert.False(Companion.HasTabs);
        _h.Silo.OnUrl(HttpMethod.Get, Recaps, (_, _) => Ok(Read(ReadyPreviously))());

        Companion.ToggleCommand.Execute(null);

        await Until(() => Companion.HasTabs, "the sections come");
    }

    [Fact]
    public async Task ASectionThatIsGone_GivesWayToJustSaid()
    {
        string answer = Read("""{"state":"preparing"}""");
        _h.RecapsOf = _ => answer;
        await _h.PlayWithTabsAsync();
        Companion.ToggleCommand.Execute(null);
        Companion.SelectCommand.Execute(CompanionTab.Previously);
        Assert.Equal(CompanionTab.Previously, Companion.Tab);
        answer = Read(Off, Off);

        await _h.Clock.FireNextTimerAsync(TestContext.Current.CancellationToken);

        await Until(() => Companion.Tab == CompanionTab.JustSaid, "the section gives way");
        Assert.False(Companion.HasTabs);
    }

    [Fact]
    public async Task Minimized_ThePanelWaits_AndComesBackAsItWas()
    {
        await _h.PlayWithTabsAsync();
        Companion.ToggleCommand.Execute(null);
        Companion.SelectCommand.Execute(CompanionTab.Previously);

        Companion.IsCompact = true;
        Assert.False(Companion.IsVisible);
        Companion.IsCompact = false;

        Assert.True(Companion.IsVisible);
        Assert.Equal(CompanionTab.Previously, Companion.Tab);
    }

    [Fact]
    public async Task AnotherFile_ClosesThePanel_AndStartsOver()
    {
        await _h.PlayWithTabsAsync();
        Companion.ToggleCommand.Execute(null);
        var before = Companion.JustSaid;

        _h.Playback.PlayingFileId = "43";
        _h.Playback.RaiseSubtitles([], null);
        await Until(() => Companion.HasTabs, "the companion is offered for the new file");

        Assert.False(Companion.IsOpen);
        Assert.NotSame(before, Companion.JustSaid);
        Assert.Contains("file_id=43", _h.Queries(Recaps)[^1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ServerPlaybackPhase.Ended)]
    [InlineData(ServerPlaybackPhase.Failed)]
    public async Task TheEndOfPlayback_TakesItAway(ServerPlaybackPhase phase)
    {
        await _h.PlayWithTabsAsync();
        Companion.ToggleCommand.Execute(null);

        _h.Playback.Raise(new ServerPlaybackStatus(phase));

        Assert.False(Companion.IsOffered);
        Assert.False(Companion.IsOpen);
        Assert.Null(Companion.Ask);
    }

    [Fact]
    public async Task AnotherProfile_TakesItAway()
    {
        await _h.PlayWithTabsAsync();

        _h.Session.ProfileId = "8";
        _h.Session.RaiseChanged();

        Assert.False(Companion.IsOffered);
        Assert.Null(Companion.Ask);
    }

    [Fact]
    public async Task JustSaid_TakesThePlaceAgain_WhenItIsChosenAgain()
    {
        await _h.PlayWithTabsAsync(at: 90);
        Companion.ToggleCommand.Execute(null);
        _h.At(140);
        Companion.SelectCommand.Execute(CompanionTab.JustSaid);
        Assert.Equal("Before 1:30", Companion.JustSaid!.Scope);

        Companion.SelectCommand.Execute(CompanionTab.Ask);
        Companion.SelectCommand.Execute(CompanionTab.JustSaid);

        Assert.Equal("Before 2:20", Companion.JustSaid.Scope);
    }

    [Fact]
    public async Task TheLines_AreReadInTheLanguageOfTheSubtitlesOnScreen()
    {
        await _h.PlayAsync();
        Companion.ToggleCommand.Execute(null);

        _h.Playback.RaiseSubtitles([new SubtitleInventoryItem { TrackId = "de", Language = "ger" }], "de");
        await Until(() => _h.Queries(Lines).Count == 2, "the lines are read again");

        Assert.EndsWith("&language=de", _h.Queries(Lines)[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALine_PlaysFromASecondBeforeIt_AndThePanelStays()
    {
        await _h.PlayAsync();
        Companion.ToggleCommand.Execute(null);
        await Until(() => Companion.JustSaid!.Lines.Count == 2, "the lines show");

        Companion.JustSaid!.Lines[0].SelectCommand.Execute(null);
        Companion.JustSaid.Lines[1].SelectCommand.Execute(null);

        Assert.Equal([87.5, 0], _h.Playback.Seeks);
        Assert.True(Companion.IsVisible);
        Assert.Equal("Before 1:30", Companion.JustSaid.Scope);
        Assert.Equal(("Who is there?", "1:28", "Select a line to replay."),
            (Companion.JustSaid.Lines[0].Text, Companion.JustSaid.Lines[0].Time, Companion.JustSaid.Footer));
    }

    [Fact]
    public async Task ASeekOfTheViewerBack_MovesJustSaidBack_AsItsLinesWouldBeOnesToCome()
    {
        await _h.PlayAsync(at: 90);
        Companion.ToggleCommand.Execute(null);

        _h.Player.SeekTo(40.6);
        await Until(() => _h.Queries(Lines).Count == 2, "the lines are read again");

        Assert.Equal("Before 0:40", Companion.JustSaid!.Scope);
    }

    [Theory]
    [InlineData("""{"state":"no_subtitles"}""", "No text subtitles for this video.")]
    [InlineData("""{"state":"failed"}""", "Couldn’t read subtitles for this video. Try again later.")]
    [InlineData("""{"state":"ready","lines":[]}""", "Nothing said in the last 30 seconds.")]
    public async Task JustSaidWithoutLines_SaysWhy(string answer, string notice)
    {
        _h.Silo.On(HttpMethod.Get, Lines, Ok(answer));
        await _h.PlayAsync();

        Companion.ToggleCommand.Execute(null);

        await Until(() => Companion.JustSaid!.Notice is { IsBusy: false }, "the answer shows");
        Assert.Equal(notice, Companion.JustSaid!.Notice!.Text);
        Assert.Equal("", Companion.JustSaid.Footer);
    }

    [Fact]
    public async Task WhileTheServerReadsTheSubtitles_TheLinesAreAskedForEvery3Seconds_UntilThePanelCloses()
    {
        _h.Silo.On(HttpMethod.Get, Lines, Ok("""{"state":"preparing"}"""));
        _h.Silo.On(HttpMethod.Get, Capability, Ok("""{"state":"available","allowed":true,"recaps":false,"ask":false}"""));
        await _h.PlayAsync();
        Companion.ToggleCommand.Execute(null);

        Assert.Equal(TimeSpan.FromSeconds(3), await _h.Clock.FireNextTimerAsync(TestContext.Current.CancellationToken));
        await Until(() => _h.Queries(Lines).Count == 2, "the lines are read again");
        Assert.True(Companion.JustSaid!.Notice!.IsBusy);
        Companion.CloseCommand.Execute(null);

        Assert.Null(_h.Clock.NextDue);
    }

    [Fact]
    public async Task LinesThatTakeLong_AreNotReadFromTheStart_WithEachReadOfTheRecaps()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        _h.Silo.On(HttpMethod.Get, Lines, () => answer.Task);
        _h.RecapsOf = _ => Read("""{"state":"preparing"}""");
        await _h.PlayWithTabsAsync();
        Companion.ToggleCommand.Execute(null);

        await _h.Clock.FireNextTimerAsync(TestContext.Current.CancellationToken);
        await Until(() => _h.Queries(Recaps).Count == 2, "the recaps are read again");

        Assert.Single(_h.Queries(Lines));
    }

    [Fact]
    public async Task AReplayedLine_InsideAnIntroThatSkipsItself_IsHeard()
    {
        _h.Playback.Preferences = PlaybackPreferences.Default with { Markers = MarkerSettings.Default with { IntroSkipMode = MarkerSettings.Always } };
        await _h.PlayAsync(at: 90);
        _h.Playback.RaiseMarkers([new PlaybackMarker(WatchMarkerKinds.Intro, 80, 89)]);
        Companion.ToggleCommand.Execute(null);
        await Until(() => Companion.JustSaid!.Lines.Count == 2, "the lines show");

        Companion.JustSaid!.Lines[0].SelectCommand.Execute(null);
        _h.At(87.5);
        _h.At(88);

        Assert.Equal([87.5], _h.Playback.Seeks);
    }

    [Fact]
    public async Task AChangeOfAccess_TakesEveryTextRead_AndOneTheServerNowRefusesStaysGone()
    {
        string events = """{"state":"ready","language":"en","up_to_seconds":600,"events":[{"text":"Ada hides."}]}""";
        _h.RecapsOf = query => Read(ReadyPreviously, soFar: query.Contains("&at=", StringComparison.Ordinal) ? events : null);
        await _h.PlayWithTabsAsync(at: 590);
        await _h.PauseAsync(600);
        _h.Companion.ToggleCommand.Execute(null);
        await Until(() => _h.Companion.JustSaid!.Lines.Count == 2 && _h.Companion.SoFar!.Events.Count == 1, "all is read");
        _h.Silo.On(HttpMethod.Get, Lines, ScriptedSilo.Json(HttpStatusCode.NotFound, "{}"))
            .OnUrl(HttpMethod.Get, Recaps, (_, _) => ScriptedSilo.Json(HttpStatusCode.NotFound, "{}")());

        _h.Companion.DropTexts();

        Assert.Empty(_h.Companion.JustSaid!.Lines);
        Assert.Empty(_h.Companion.Previously!.Bullets);
        Assert.Empty(_h.Companion.SoFar!.Events);
        await Until(() => _h.Companion.Previously.Notice is { IsBusy: false } && _h.Companion.SoFar.Notice is { IsBusy: false }
            && _h.Companion.JustSaid.Notice is { IsBusy: false }, "the refusals arrived");
        Assert.True(_h.Companion.IsOpen);
        Assert.Empty(_h.Companion.Previously.Bullets);
        Assert.Empty(_h.Companion.SoFar.Events);
        Assert.Empty(_h.Companion.JustSaid.Lines);
    }

    [Fact]
    public async Task AChangeOfAccess_ReadsWhatIsOnScreenAgain()
    {
        await _h.PlayWithTabsAsync();
        _h.Companion.ToggleCommand.Execute(null);
        await Until(() => _h.Companion.JustSaid!.Lines.Count == 2, "the lines show");
        _h.Companion.SelectCommand.Execute(CompanionTab.Previously);
        int lines = _h.Queries(Lines).Count;

        _h.Companion.DropTexts();

        await Until(() => _h.Companion.Previously!.Bullets.Count == 2, "the recap is back");
        Assert.Equal(lines, _h.Queries(Lines).Count);
        _h.Companion.SelectCommand.Execute(CompanionTab.JustSaid);
        await Until(() => _h.Companion.JustSaid!.Lines.Count == 2, "the lines are back");
    }

    [Fact]
    public async Task AChangeOfAccess_DuringTheFirstRead_LeavesNothingOfItsAnswer()
    {
        var first = new TaskCompletionSource<HttpResponseMessage>();
        int reads = 0;
        _h.Silo.OnUrl(HttpMethod.Get, Recaps, (_, _) => ++reads == 1 ? first.Task
            : Ok(Read("""{"state":"empty","reason":"no_earlier"}"""))());
        await _h.PlayAsync();
        await Until(() => reads == 1, "the recaps are being read");

        _h.Companion.DropTexts();
        await Until(() => reads == 2 && _h.Companion.HasTabs, "they are read again");
        first.SetResult(await Ok(Read(ReadyPreviously))());

        Assert.Empty(_h.Companion.Previously!.Bullets);
        Assert.Equal("Nothing earlier in this season.", _h.Companion.Previously.Notice!.Text);
    }

    [Fact]
    public async Task AChangeOfAccess_WithoutRecapsOnTheServer_ReadsNone()
    {
        _h.Silo.On(HttpMethod.Get, Capability, Ok("""{"state":"available","allowed":true,"recaps":false,"ask":false}"""));
        await _h.PlayAsync();

        _h.Companion.DropTexts();

        Assert.Empty(_h.Queries(Recaps));
    }
}
