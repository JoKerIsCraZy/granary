using Granary.Core.Api.Catalog;
using Granary.Core.Playback;

namespace Granary.Tests.Playback;

/// <summary>The way to the next episode: the screen before the end, the countdown at it.</summary>
public sealed class NextUpFlowTests
{
    private const double Length = 2100;

    private static readonly NextEpisode Next = new("episode-1-4", 1, 4, "Schrei der Verlorenen");

    private static readonly MarkerSettings AtCredits = MarkerSettings.Default with { NextUpAtCredits = true };

    private readonly NextUpFlow _flow = new();
    private TimeSpan _now;
    private double? _credits;

    private NextUpFlow Episode(
        MarkerSettings? settings = null, bool gated = false, bool countsDownAtCredits = false, int countdownSeconds = NextUpFlow.DefaultCountdownSeconds)
    {
        _flow.Start(
            isEpisode: true, settings ?? MarkerSettings.Default, gated, countsDownAtCredits: countsDownAtCredits, countdownSeconds: countdownSeconds);
        _flow.TakeNext(Next, _now);
        return _flow;
    }

    // Plays from one second to another in steps of a quarter second, as the engine reports.
    private void Play(double from, double to)
    {
        for (double position = from; position <= to; position += 0.25)
        {
            _now += TimeSpan.FromSeconds(0.25);
            _flow.Update(position, Length, _now, _credits);
        }
    }

    private void Pause(double position) => _flow.Update(position, Length, _now, _credits, isPaused: true);

    private NextUpStep After(double seconds)
    {
        _now += TimeSpan.FromSeconds(seconds);
        return _flow.Tick(_now);
    }

    [Fact]
    public void ThePromptSecondsBeforeTheEnd_TheScreenComes_WithoutACountdownYet()
    {
        Episode();

        Play(2060, 2069.75);
        Assert.False(_flow.IsShown);

        Play(2069.75, 2071);
        Assert.True(_flow.IsShown);
        Assert.Null(_flow.Seconds);
    }

    [Theory]
    [InlineData(10, 2090)]
    [InlineData(60, 2040)]
    [InlineData(120, 1980)]
    public void TheViewersTime_MovesThePoint(int seconds, double point)
    {
        Episode(MarkerSettings.Default with { NextUpPromptSeconds = seconds });

        Play(point - 5, point - 0.25);
        Assert.False(_flow.IsShown);

        Play(point - 0.25, point);
        Assert.True(_flow.IsShown);
    }

    [Fact]
    public void AtCredits_TheScreenComesAsTheyStart_AndCountsDownAtTheEndAsUsual()
    {
        _credits = 2000;
        Episode(AtCredits);

        Play(1990, 1999.75);
        Assert.False(_flow.IsShown);

        Play(1999.75, 2000);
        Assert.True(_flow.IsShown);
        Assert.False(_flow.IsCountingDown);
        Assert.True(_flow.WillCountDown);

        Play(2000.25, 2099.75);
        _flow.End(_now);
        Assert.Equal(NextUpFlow.DefaultCountdownSeconds, _flow.Seconds);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(120)]
    public void AtCredits_TheStoredTimeDoesNotBringTheScreenBeforeThem(int seconds)
    {
        _credits = 2040;
        Episode(AtCredits with { NextUpPromptSeconds = seconds });

        Play(1970, 2039.75);
        Assert.False(_flow.IsShown);

        Play(2039.75, 2040);
        Assert.True(_flow.IsShown);
    }

    [Fact]
    public void AtCredits_ATitleWithoutTheirMarker_KeepsTheStoredTime()
    {
        Episode(AtCredits);

        Play(2035, 2069.75);
        Assert.False(_flow.IsShown);

        Play(2069.75, 2070);
        Assert.True(_flow.IsShown);
    }

    [Fact]
    public void AtCredits_ResumingOrSeekingPastTheirStart_LeavesTheStoredTime()
    {
        _credits = 2000;
        Episode(AtCredits);

        Play(2010, 2069.75);
        Assert.False(_flow.IsShown);
        Play(2069.75, 2070);
        Assert.True(_flow.IsShown);

        Episode(AtCredits);
        Play(1000, 1001);
        Play(2001, 2010);
        Assert.False(_flow.IsShown);

        // Back to before them, they start again.
        _flow.Sought();
        Play(1995, 2000);
        Assert.True(_flow.IsShown);
    }

    [Fact]
    public void AtCredits_MarkersFoundWhileItPlays_Count()
    {
        Episode(AtCredits);
        Play(1980, 1990);

        _credits = 2000;
        Play(1990.25, 1999.75);
        Assert.False(_flow.IsShown);

        Play(1999.75, 2000);
        Assert.True(_flow.IsShown);
    }

    [Fact]
    public void AtCredits_KeepWatching_HoldsPastTheStoredTimeToo()
    {
        _credits = 2000;
        Episode(AtCredits);
        Play(1995, 2005);

        _flow.Dismiss(_now);
        Play(2005.25, 2099.75);
        Assert.False(_flow.IsShown);

        _flow.End(_now);
        Assert.True(_flow.IsShown);
        Assert.False(_flow.IsCountingDown);
    }

    [Fact]
    public void AtCredits_WithCreditsSkippedByThemselves_TheSkipWins_AndTheStoredTimeApplies()
    {
        _credits = 2000;
        Episode(AtCredits with { AutoSkipCredits = true });

        Play(1995, 2069.75);
        Assert.False(_flow.IsShown);

        Play(2069.75, 2070);
        Assert.True(_flow.IsShown);
    }

    [Fact]
    public void WithATimeChosen_TheCreditsDoNotBringTheScreen()
    {
        _credits = 2000;
        Episode();

        Play(1995, 2069.75);
        Assert.False(_flow.IsShown);
    }

    [Fact]
    public void AtCredits_WithShowNextUpOff_TheyBringNoScreen()
    {
        _credits = 2000;
        Episode(AtCredits with { NextUpEnabled = false });

        Play(1995, 2099.75);

        Assert.False(_flow.IsShown);
        Assert.Equal(NextUpStep.Leave, _flow.End(_now));
    }

    [Fact]
    public void AtEnd_ShowsTheScreenOnlyThen()
    {
        Episode(MarkerSettings.Default with { NextUpPromptSeconds = 0 });
        Play(2035, 2099.75);
        Assert.False(_flow.IsShown);

        Assert.Equal(NextUpStep.None, _flow.End(_now));

        Assert.True(_flow.IsShown);
        Assert.True(_flow.IsCountingDown);
    }

    [Fact]
    public void Off_LeavesAtTheEpisodesEnd_WithoutAScreen_WhateverAutoPlaySays()
    {
        Episode(MarkerSettings.Default with { NextUpEnabled = false });

        Play(2035, 2099.75);
        Assert.False(_flow.IsShown);

        Assert.Equal(NextUpStep.Leave, _flow.End(_now));
        Assert.False(_flow.IsShown);
        Assert.False(_flow.IsCountingDown);
        // The transport's Next still has its episode.
        Assert.Equal(Next, _flow.Next);
    }

    [Fact]
    public void Off_KeepsAShufflesScreen()
    {
        _flow.Start(isEpisode: true, MarkerSettings.Default with { NextUpEnabled = false }, gated: false, isShuffle: true);
        _flow.TakeNext(Next, _now);

        Play(2065, 2071);
        Assert.True(_flow.IsShown);
        Assert.Equal(NextUpStep.None, _flow.End(_now));
        Assert.True(_flow.IsCountingDown);
    }

    [Fact]
    public void ResumingOrSeekingPastThePoint_ShowsNothingUntilTheEnd()
    {
        Episode();

        _flow.Update(2080, Length, _now);
        Play(2080.25, 2085);
        Assert.False(_flow.IsShown);

        Episode();
        Play(1000, 1001);
        _flow.Update(2080, Length, _now);
        Assert.False(_flow.IsShown);
    }

    [Fact]
    public void AtTheEnd_TheScreenCountsTenSeconds_AndPlaysTheNextEpisode()
    {
        Episode();
        Play(2065, 2099);

        Assert.Equal(NextUpStep.None, _flow.End(_now));
        Assert.True(_flow.IsShown);
        Assert.Equal(10, _flow.Seconds);

        Assert.Equal(NextUpStep.None, After(2.5));
        Assert.Equal(8, _flow.Seconds);
        Assert.Equal(NextUpStep.PlayNext, After(7.5));
    }

    [Fact]
    public void KeepWatching_KeepsTheScreenAwayUntilTheEnd_WhichThenWaitsForTheViewer()
    {
        Episode();
        Play(2065, 2075);

        _flow.Dismiss(_now);
        Play(2075.25, 2090);
        Assert.False(_flow.IsShown);

        _flow.End(_now);
        Assert.True(_flow.IsShown);
        Assert.False(_flow.IsCountingDown);
        Assert.Equal(NextUpStep.None, After(30));
    }

    [Fact]
    public void KeepWatching_ThenSkippingTheCredits_KeepsTheScreenAwayUntilTheEnd_WhichThenCountsDown()
    {
        _credits = 2000;
        Episode(AtCredits);
        Play(1995, 2005);
        _flow.Dismiss(_now);

        // What is left after the credits still plays without the screen.
        _flow.SkipCredits();
        _flow.Sought();
        Play(2090, 2099.75);
        Assert.False(_flow.IsShown);

        _flow.End(_now);
        Assert.True(_flow.IsShown);
        Assert.Equal(10, _flow.Seconds);
        Assert.Equal(NextUpStep.PlayNext, After(10));
    }

    [Theory]
    [InlineData("auto-play off")]
    [InlineData("gated")]
    [InlineData("sleep")]
    public void SkippingTheCredits_LetsGoOfNothingButKeepWatching(string hold)
    {
        Episode(MarkerSettings.Default with { AutoPlayNext = hold != "auto-play off" }, gated: hold == "gated");
        _flow.Hold(hold == "sleep", _now);
        Play(2065, 2075);
        _flow.Dismiss(_now);

        _flow.SkipCredits();
        _flow.End(_now);

        Assert.True(_flow.IsShown);
        Assert.False(_flow.IsCountingDown);
    }

    [Fact]
    public void CountingDownAtCredits_TheNextEpisodeStartsTenSecondsIntoThem()
    {
        _credits = 2000;
        Episode(AtCredits, countsDownAtCredits: true);

        Play(1995, 2000);
        Assert.True(_flow.IsShown);
        Assert.Equal(10, _flow.Seconds);
        Assert.False(_flow.WillCountDown);

        Play(2000.25, 2009.75);
        Assert.Equal(1, _flow.Seconds);
        Assert.Equal(NextUpStep.PlayNext, After(0.25));

        // The title plays on while the next one loads: nothing counts again.
        Play(2010, 2030);
        Assert.False(_flow.IsCountingDown);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(30)]
    public void TheViewersCountdownLength_RunsAtTheEnd(int seconds)
    {
        Episode(countdownSeconds: seconds);

        _flow.End(_now);
        Assert.Equal(seconds, _flow.CountdownSeconds);
        Assert.Equal(seconds, _flow.Seconds);
        Assert.Equal(1, _flow.CountdownLeft);

        Assert.Equal(NextUpStep.None, After(seconds / 2.0));
        Assert.Equal(0.5, _flow.CountdownLeft, 6);
        Assert.Equal(NextUpStep.PlayNext, After(seconds / 2.0));
    }

    [Fact]
    public void CountingDownAtCredits_ACountdownLongerThanThem_RunsOnPastTheEnd()
    {
        _credits = 2080;
        Episode(AtCredits, countsDownAtCredits: true, countdownSeconds: 30);

        Play(2075, 2080);
        Assert.Equal(30, _flow.Seconds);
        Play(2080.25, 2100);
        Assert.Equal(NextUpStep.None, _flow.End(_now));

        // The 20 s of credits count: the end does not start it anew.
        Assert.Equal(10, _flow.Seconds);
        Assert.Equal(NextUpStep.PlayNext, After(10));
    }

    [Fact]
    public void CountingDownAtCredits_ANextEpisodeFoundLate_GetsTheWholeCountdown()
    {
        _credits = 2000;
        _flow.Start(isEpisode: true, AtCredits, gated: false, countsDownAtCredits: true);
        Play(1995, 2005);
        Assert.False(_flow.IsCountingDown);

        _flow.TakeNext(Next, _now);

        Assert.Equal(10, _flow.Seconds);
    }

    [Theory]
    [InlineData("a time before the end")]
    [InlineData("no marker")]
    [InlineData("credits that skip themselves")]
    [InlineData("auto-play off")]
    [InlineData("gated")]
    [InlineData("sleep")]
    public void CountingDownAtCredits_NothingCountsBeforeTheEnd_With(string what)
    {
        _credits = what == "no marker" ? null : 2000;
        var settings = what switch
        {
            "a time before the end" => MarkerSettings.Default,
            "credits that skip themselves" => AtCredits with { AutoSkipCredits = true },
            "auto-play off" => AtCredits with { AutoPlayNext = false },
            _ => AtCredits,
        };
        Episode(settings, gated: what == "gated", countsDownAtCredits: true);
        _flow.Hold(what == "sleep", _now);

        Play(1995, 2099.75);

        Assert.True(_flow.IsShown);
        Assert.False(_flow.IsCountingDown);
    }

    [Fact]
    public void CountingDownAtCredits_APause_StopsIt_AndPlayingOnStartsItAgain()
    {
        _credits = 2000;
        Episode(AtCredits, countsDownAtCredits: true);
        Play(1995, 2005);

        Pause(2005);
        Assert.False(_flow.IsCountingDown);
        // Nor does the screen say that the next episode waits for the credits' end.
        Assert.False(_flow.WillCountDown);
        Assert.Equal(NextUpStep.None, After(60));

        Play(2005, 2005);
        Assert.Equal(10, _flow.Seconds);
        Assert.Equal(NextUpStep.PlayNext, After(10));
    }

    [Fact]
    public void CountingDownAtCredits_ASeek_LeavesItToTheEnd()
    {
        _credits = 2000;
        Episode(AtCredits, countsDownAtCredits: true);
        Play(1995, 2005);

        _flow.Sought();
        Assert.Null(_flow.Seconds);
        Play(2020, 2099.75);
        Assert.False(_flow.IsCountingDown);
        Assert.True(_flow.WillCountDown);

        _flow.End(_now);
        Assert.Equal(10, _flow.Seconds);
    }

    [Fact]
    public void CountingDownAtCredits_KeepWatching_PlaysThemToTheEnd_AlsoASecondTime()
    {
        _credits = 2000;
        Episode(AtCredits, countsDownAtCredits: true);
        Play(1995, 2005);

        _flow.Dismiss(_now);
        Play(2005.25, 2050);
        Assert.False(_flow.IsShown);
        Assert.False(_flow.IsCountingDown);

        // Skipped, then back before them: the screen stays away, so nothing may start behind the video.
        _flow.SkipCredits();
        _flow.Sought();
        Play(1995, 2050);
        Assert.False(_flow.IsShown);
        Assert.False(_flow.IsCountingDown);
    }

    [Fact]
    public void CountingDownAtCredits_AutoPlayOrTheSleepTimer_StopsItAndLetsItStartAgain()
    {
        _credits = 2000;
        Episode(AtCredits, countsDownAtCredits: true);
        Play(1995, 2005);

        _flow.SetAutoPlayNext(false, _now);
        Play(2005.25, 2006);
        Assert.False(_flow.IsCountingDown);
        _flow.SetAutoPlayNext(true, _now);
        Assert.Equal(10, _flow.Seconds);

        _flow.Hold(true, _now);
        Play(2006.25, 2007);
        Assert.False(_flow.IsCountingDown);
        _flow.Hold(false, _now);
        Assert.Equal(10, _flow.Seconds);
    }

    [Fact]
    public void CountingDownAtCredits_ShorterThanTheCountdown_TheEndGoesOnWithWhatIsLeft()
    {
        _credits = 2096;
        Episode(AtCredits, countsDownAtCredits: true);
        Play(2090, 2100);

        Assert.Equal(NextUpStep.None, _flow.End(_now));

        Assert.Equal(6, _flow.Seconds);
        Assert.Equal(NextUpStep.PlayNext, After(6));
    }

    [Fact]
    public void CountingDownAtCredits_APlaybackThatFails_StopsIt()
    {
        _credits = 2000;
        Episode(AtCredits, countsDownAtCredits: true);
        Play(1995, 2005);

        _flow.Interrupt();

        Assert.False(_flow.IsCountingDown);
        Assert.Equal(NextUpStep.None, After(60));
    }

    [Fact]
    public void AShortSkipAcrossThePoint_ShowsNothing()
    {
        Episode();
        Play(2060, 2067);

        _flow.Sought();
        Play(2071, 2075);

        Assert.False(_flow.IsShown);
    }

    [Fact]
    public void AutoPlayOff_OrTheGate_ShowTheScreenWithoutCountingDown()
    {
        Episode(MarkerSettings.Default with { AutoPlayNext = false });
        Play(2065, 2075);
        Assert.True(_flow.IsShown);
        _flow.End(_now);
        Assert.False(_flow.IsCountingDown);

        Episode(gated: true);
        Play(2065, 2075);
        Assert.True(_flow.IsShown);
        _flow.End(_now);
        Assert.False(_flow.IsCountingDown);
    }

    [Theory]
    [InlineData("dismissed")]
    [InlineData("sleep")]
    [InlineData("gated")]
    public void ANewOfferAfterAShuffleFailure_StillRespectsTheViewersHold(string hold)
    {
        Episode(gated: hold == "gated");
        Play(2065, 2075);
        switch (hold)
        {
            case "dismissed":
                _flow.Dismiss(_now);
                break;
            case "sleep":
                _flow.Hold(true, _now);
                break;
        }
        _flow.End(_now);
        _flow.WaitForViewer(_now);
        _flow.TakeNext(Next with { ContentId = "replacement" }, _now);

        Assert.False(_flow.IsCountingDown);
        Assert.Equal(NextUpStep.None, After(12));
        if (hold == "sleep")
        {
            _flow.Hold(false, _now);
            Assert.Equal(NextUpStep.PlayNext, After(10));
        }
    }

    [Fact]
    public void TheSleepTimersHold_ShowsTheScreenWithoutCountingDown()
    {
        Episode();
        _flow.Hold(true, _now);
        Play(2065, 2075);
        Assert.True(_flow.IsShown);

        _flow.End(_now);
        Assert.True(_flow.IsShown);
        Assert.False(_flow.IsCountingDown);
        Assert.False(_flow.IsAskingStillWatching);
        Assert.Equal(NextUpStep.None, After(30));
    }

    [Fact]
    public void TheSleepTimersHold_LetGoAfterTheEnd_StartsTheCountdownAsUsual()
    {
        Episode();
        _flow.Hold(true, _now);
        _flow.End(_now);
        Assert.True(_flow.IsHeld);
        Assert.False(_flow.IsCountingDown);

        _flow.Hold(false, _now);

        Assert.False(_flow.IsHeld);
        Assert.True(_flow.IsCountingDown);
        Assert.Equal(NextUpStep.PlayNext, After(NextUpFlow.DefaultCountdownSeconds));
    }

    [Fact]
    public void TheSleepTimersHold_LetGoAfterTheEnd_LeavesTheViewersKeepWatchingAlone()
    {
        Episode();
        _flow.End(_now);
        _flow.Dismiss(_now);
        _flow.Hold(true, _now);

        _flow.Hold(false, _now);

        Assert.False(_flow.IsCountingDown);
        Assert.Equal(NextUpStep.None, After(30));
    }

    [Fact]
    public void TheSleepTimersHold_StopsACountdownAtTheEnd_AndAutoPlayTurnedOnStartsItAgain()
    {
        Episode();
        _flow.End(_now);
        Assert.True(_flow.IsCountingDown);

        _flow.Hold(true, _now);
        Assert.False(_flow.IsCountingDown);
        Assert.Equal(NextUpStep.None, After(20));

        // The viewer's own choice at the screen goes before the timer's.
        _flow.SetAutoPlayNext(false, _now);
        _flow.SetAutoPlayNext(true, _now);
        Assert.True(_flow.IsCountingDown);
    }

    [Fact]
    public void TurningAutoPlayOnAtTheEnd_StartsTheCountdown_AndOffStopsIt()
    {
        Episode(MarkerSettings.Default with { AutoPlayNext = false });
        _flow.End(_now);

        _flow.SetAutoPlayNext(true, _now);
        Assert.True(_flow.IsCountingDown);

        _flow.SetAutoPlayNext(false, _now);
        Assert.False(_flow.IsCountingDown);
        Assert.Equal(NextUpStep.None, After(20));
    }

    [Fact]
    public void ANextEpisodeFoundAfterTheEnd_StillCountsDown()
    {
        _flow.Start(isEpisode: true, MarkerSettings.Default, gated: false);
        _flow.End(_now);
        Assert.True(_flow.IsShown);
        Assert.Null(_flow.Next);

        _flow.TakeNext(Next, _now);

        Assert.True(_flow.IsCountingDown);
    }

    [Fact]
    public void TheLastEpisode_GetsTheScreenToo_AndAMovieLeavesAtItsEnd()
    {
        _flow.Start(isEpisode: true, MarkerSettings.Default, gated: false);
        _flow.TakeNext(null, _now);
        Play(2065, 2071);
        Assert.True(_flow.IsShown);

        _flow.Start(isEpisode: false, MarkerSettings.Default, gated: false);
        Play(2039, 2075);
        Assert.False(_flow.IsShown);
        Assert.Equal(NextUpStep.Leave, _flow.End(_now));
    }

    [Fact]
    public void TheNextEpisode_IsTheSmallestSeasonAndEpisodeAfterThisOne()
    {
        Episode[] pool =
        [
            new() { ContentId = "s2e1", SeasonNumber = 2, EpisodeNumber = 1 },
            new() { ContentId = "s1e3", SeasonNumber = 1, EpisodeNumber = 3 },
            new() { ContentId = "s1e4", SeasonNumber = 1, EpisodeNumber = 4 },
        ];

        Assert.Equal("s1e4", NextEpisode.After(pool, 1, 3)?.ContentId);
        Assert.Equal("s2e1", NextEpisode.After(pool, 1, 4)?.ContentId);
        Assert.Null(NextEpisode.After(pool, 2, 1));
    }

    [Fact]
    public void TheStreak_GatesAtTheChosenNumber_AndFollowsAChangeOfIt()
    {
        int threshold = 5;
        var streak = new AutoPlayStreak(() => threshold);
        for (int episode = 0; episode < 4; episode++)
        {
            streak.RecordAutomatic();
        }
        Assert.False(streak.IsGated);

        streak.RecordAutomatic();
        Assert.True(streak.IsGated);

        threshold = 6;
        Assert.False(streak.IsGated);
    }

    [Fact]
    public void WithThePromptOff_TheStreakNeverGates()
    {
        var streak = new AutoPlayStreak(() => 0);
        for (int episode = 0; episode < 50; episode++)
        {
            streak.RecordAutomatic();
        }

        Assert.False(streak.IsGated);
    }

    [Fact]
    public void WhileTheGateHolds_TheFlowAsksWhetherYouAreStillWatching()
    {
        Episode(gated: true);

        Assert.True(_flow.IsAskingStillWatching);
    }

    [Fact]
    public void WithoutTheGate_TheFlowDoesNotAsk()
    {
        Episode();

        Assert.False(_flow.IsAskingStillWatching);
    }

    [Fact]
    public void WithAutoPlayOff_ItIsNotTheGateThatWaits_SoTheFlowDoesNotAsk()
    {
        Episode(MarkerSettings.Default with { AutoPlayNext = false }, gated: true);

        Assert.False(_flow.IsAskingStillWatching);
    }

    [Fact]
    public void TheStreak_GatesAtThree_AndAViewerActionResetsIt()
    {
        var streak = new AutoPlayStreak();
        streak.RecordAutomatic();
        streak.RecordAutomatic();
        Assert.False(streak.IsGated);

        streak.RecordAutomatic();
        Assert.True(streak.IsGated);

        streak.Reset();
        Assert.False(streak.IsGated);
    }
}
