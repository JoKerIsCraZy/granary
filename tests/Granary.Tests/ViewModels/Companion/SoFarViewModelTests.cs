using Granary.Core.Playback;
using Granary.Core.ViewModels.Player.Companion;
using Granary.Tests.Profiles;
using static Granary.Tests.ViewModels.Companion.CompanionHarness;

namespace Granary.Tests.ViewModels.Companion;

/// <summary>"So far" tells the story up to the last pause that lasted, and never past where the viewer is.</summary>
public sealed class SoFarViewModelTests : IDisposable
{
    private const string Events = """
        { "state": "ready", "language": "en", "up_to_seconds": 600, "events": [
          { "text": "Ada opens the door.", "line": { "start_seconds": 312.5, "text": "It is open." } } ] }
        """;

    private readonly CompanionHarness _h = new();
    private string _soFar = Events;

    public SoFarViewModelTests() => _h.RecapsOf = query => Read(ReadyPreviously, soFar: query.Contains("&at=", StringComparison.Ordinal) ? _soFar : null);

    private SoFarViewModel SoFar => _h.Companion.SoFar!;

    public void Dispose() => _h.Dispose();

    private async Task ShowAsync(double at = 612.7)
    {
        await _h.PlayWithTabsAsync(at);
        _h.Companion.ToggleCommand.Execute(null);
        _h.Companion.SelectCommand.Execute(CompanionTab.SoFar);
    }

    private int ReadsAt(int seconds) => _h.Queries(Recaps).Count(q => q.Contains($"&at={seconds}&", StringComparison.Ordinal));

    [Theory]
    [InlineData(60, "Available after 2:00.")]
    [InlineData(600, "Pause for a moment to summarize what’s happened so far.")]
    public async Task BeforeAPause_ItSaysWhatToDo(double at, string notice)
    {
        await ShowAsync(at);

        Assert.Equal(notice, SoFar.Notice!.Text);
        Assert.Equal(0, ReadsAt((int)at));
    }

    [Fact]
    public async Task APauseOfTwoSeconds_ShowsTheMomentsUpToIt_AndOnePlaysFromItsLine()
    {
        await ShowAsync();
        await _h.PauseAsync(612.7);
        await Until(() => SoFar.Events.Count == 1, "the moments show");

        SoFar.Events[0].SelectCommand.Execute(null);

        Assert.Equal(1, ReadsAt(612));
        Assert.Equal(("This episode · Up to 10:00", "AI summary of subtitles. Select a moment to jump there."), (SoFar.Scope, SoFar.Footer));
        Assert.Equal(("Ada opens the door.", "5:12", "Jump to 5:12: Ada opens the door."),
            (SoFar.Events[0].Text, SoFar.Events[0].Time, SoFar.Events[0].Name));
        Assert.Equal([312.5], _h.Playback.Seeks);
        Assert.Single(SoFar.Events);
    }

    [Fact]
    public async Task APauseThatDoesNotLast_OrTheServerDidNotHearOf_IsNoPoint()
    {
        await ShowAsync();

        _h.Playback.RaisePause(1);
        _h.Playback.RaiseReport(612, pause: 1);
        _h.Clock.Advance(TimeSpan.FromSeconds(1));
        _h.Playback.RaisePause(1, isPaused: false);
        _h.Clock.Advance(TimeSpan.FromSeconds(5));
        _h.Playback.RaisePause(2);
        _h.Clock.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(0, ReadsAt(612));
        _h.Playback.RaiseReport(612, pause: 2);
        await Until(() => ReadsAt(612) == 1, "the point is read");
    }

    [Fact]
    public async Task ARecapNotStarted_IsAskedForOncePerHalfMinute()
    {
        _soFar = NotStarted;
        _h.Silo.On(HttpMethod.Post, Write, Ok("""{"state":"preparing"}"""));
        await ShowAsync();
        _h.Silo.OnUrl(HttpMethod.Get, Recaps, (uri, _) =>
            Ok(Read(ReadyPreviously, soFar: _h.Bodies(Write).Count == 0 ? NotStarted : """{"state":"preparing","language":"en"}"""))());

        await _h.PauseAsync(612);
        await Until(() => _h.Bodies(Write).Count == 1, "the recap is asked for");
        _h.Playback.RaisePause(1, isPaused: false);
        await _h.PauseAsync(620, number: 2);
        await Until(() => ReadsAt(620) >= 1, "the second pause is read");

        var body = Assert.Single(_h.Bodies(Write));
        Assert.Equal(("so_far", 612), (body.GetProperty("kind").GetString(), body.GetProperty("at_seconds").GetInt32()));
        Assert.Equal("This episode · Writing…", SoFar.Scope);
        Assert.True(SoFar.Notice!.IsBusy);
    }

    [Fact]
    public async Task OlderMomentsStandIn_WhileNewerOnesAreWritten()
    {
        _soFar = Events.Replace("ready", "preparing", StringComparison.Ordinal);
        await ShowAsync();

        await _h.PauseAsync(914);
        await Until(() => SoFar.Events.Count == 1, "the older moments show");

        Assert.Equal(("This episode · Up to 10:00", "Writing up to 15:00…"), (SoFar.Scope, SoFar.Notice!.Text));
    }

    [Fact]
    public async Task ARefusedRecap_SaysSo()
    {
        _soFar = NotStarted;
        _h.Silo.On(HttpMethod.Post, Write, ScriptedSilo.Problem(409, "conflict"));
        await ShowAsync();

        await _h.PauseAsync(612);

        await Until(() => SoFar.Notice!.Text == "Couldn’t write a recap. Try again later.", "the refusal shows");
    }

    [Fact]
    public async Task ASeekOfTheViewerBackBeforeThePause_ClearsIt()
    {
        await ShowAsync();
        await _h.PauseAsync(612);
        await Until(() => SoFar.Events.Count == 1, "the moments show");

        _h.Player.SeekTo(611);

        Assert.Empty(SoFar.Events);
        Assert.Equal("Pause for a moment to summarize what’s happened so far.", SoFar.Notice!.Text);
    }

    [Fact]
    public async Task Minimized_OrAtTheEnd_APauseAsksForNothing()
    {
        await ShowAsync();
        _h.Companion.IsCompact = true;
        _h.Playback.RaisePause(1);
        _h.Playback.RaiseReport(612, pause: 1);
        _h.Clock.Advance(TimeSpan.FromSeconds(2));
        _h.Companion.IsCompact = false;

        _h.Engine.RaiseState(new PlaybackSnapshot(true, true, TimeSpan.FromSeconds(3000), TimeSpan.FromSeconds(3000), null, HasStarted: true)
            with { IsAtEnd = true });
        _h.Playback.RaisePause(2);
        _h.Playback.RaiseReport(3000, pause: 2);
        _h.Clock.Advance(TimeSpan.FromSeconds(2));

        Assert.DoesNotContain(_h.Queries(Recaps), q => q.Contains("&at=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APauseWithTheSectionOffScreen_CostsTheServerNothing_UntilItIsShown()
    {
        _soFar = NotStarted;
        _h.Silo.On(HttpMethod.Post, Write, Ok("""{"state":"preparing"}"""));
        await _h.PlayWithTabsAsync(612);
        await _h.PauseAsync(612);
        await Until(() => ReadsAt(612) == 1, "the point is read");
        _h.Companion.ToggleCommand.Execute(null);
        Assert.Empty(_h.Bodies(Write));

        _h.Companion.SelectCommand.Execute(CompanionTab.SoFar);

        await Until(() => _h.Bodies(Write).Count == 1, "the recap is asked for");
    }

    [Fact]
    public async Task ANewAttemptWhileMinimized_AsksForNothing_UntilThePlayerIsBack()
    {
        _soFar = NotStarted;
        _h.Silo.On(HttpMethod.Post, Write, Ok("""{"state":"preparing"}"""));
        await ShowAsync();
        await _h.PauseAsync(612);
        await Until(() => _h.Bodies(Write).Count == 1, "the recap is asked for");

        _h.Companion.IsCompact = true;
        _h.Playback.AttemptId = "att-2";
        _h.Playback.RaiseSubtitles([], null);
        Assert.Single(_h.Bodies(Write));
        _h.Companion.IsCompact = false;

        await Until(() => _h.Bodies(Write).Count == 2, "the new attempt asks");
        Assert.Equal("att-2", _h.Bodies(Write)[1].GetProperty("playback_attempt_id").GetString());
    }
}
