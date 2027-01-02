using Granary.Core.ViewModels.Player.Companion;
using Granary.Tests.Profiles;
using static Granary.Tests.ViewModels.Companion.CompanionHarness;

namespace Granary.Tests.ViewModels.Companion;

/// <summary>"Previously on": when the recaps are written, what they show, last season and the earlier episodes.</summary>
public sealed class PreviouslyViewModelTests : IDisposable
{
    private readonly CompanionHarness _h = new();

    private PreviouslyViewModel Previously => _h.Companion.Previously!;

    public void Dispose() => _h.Dispose();

    private void Show()
    {
        _h.Companion.ToggleCommand.Execute(null);
        _h.Companion.SelectCommand.Execute(CompanionTab.Previously);
    }

    [Fact]
    public async Task ARecap_ListsItsPoints_AndOneWithALineOpensToShowIt()
    {
        await _h.PlayWithTabsAsync();
        Show();

        var (key, town) = (Previously.Bullets[0], Previously.Bullets[1]);
        key.ToggleCommand.Execute(null);
        town.ToggleCommand.Execute(null);

        Assert.Equal("Season 2 · Episodes 3–4", Previously.Scope);
        Assert.Equal(("Ada finds the key.", "E3 · 5:30", "This opens it.", "Subtitle line · E3 · 5:30", true),
            (key.Text, key.Label, key.Line, key.Cited, key.IsOpen));
        Assert.Equal(("Ben leaves town.", "E4", false, false), (town.Text, town.Label, town.HasLine, town.IsOpen));
        Assert.Equal("AI summary of subtitles. Select a line to check it.", Previously.Footer);
        Assert.Null(Previously.Notice);
    }

    [Fact]
    public async Task ARecapNotStarted_IsAskedForOnce_AfterTheTitlePlayed()
    {
        string answer = Read(NotStarted);
        _h.RecapsOf = _ => answer;
        _h.Silo.On(HttpMethod.Post, Write, Ok("""{"state":"preparing"}"""));
        await _h.PlayWithTabsAsync();
        _h.Playback.RaiseReport(90, pause: 1);
        Assert.Empty(_h.Bodies(Write));

        answer = Read("""{"state":"preparing","language":"en"}""");
        _h.Playback.RaiseReport(91);
        await Until(() => _h.Queries(Recaps).Count == 2, "the recap is followed");
        _h.Playback.RaiseReport(101);
        Assert.True(Previously.Notice!.IsBusy);
        answer = Read(ReadyPreviously);
        await _h.Clock.FireNextTimerAsync(TestContext.Current.CancellationToken);
        await Until(() => Previously.Bullets.Count == 2, "the recap shows");

        var body = Assert.Single(_h.Bodies(Write));
        Assert.Equal(("42", "previously", "att-1", "en"), (body.GetProperty("file_id").GetString(), body.GetProperty("kind").GetString(),
            body.GetProperty("playback_attempt_id").GetString(), body.GetProperty("app_language").GetString()));
        Assert.False(body.TryGetProperty("at_seconds", out _));
    }

    [Fact]
    public async Task Minimized_NoRecapIsStarted_UntilThePlayerIsBack()
    {
        _h.RecapsOf = _ => Read(NotStarted);
        _h.Silo.On(HttpMethod.Post, Write, Ok("""{"state":"preparing"}"""));
        await _h.PlayWithTabsAsync();
        _h.Companion.IsCompact = true;
        _h.Playback.RaiseReport(91);
        Assert.Empty(_h.Bodies(Write));

        _h.Companion.IsCompact = false;

        await Until(() => _h.Bodies(Write).Count == 1, "the recap is asked for");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARecapTheServerWillNotWrite_SaysSo_RatherThanWaitForever(bool isRefused)
    {
        _h.RecapsOf = _ => Read(NotStarted);
        _h.Silo.On(HttpMethod.Post, Write, isRefused ? ScriptedSilo.Problem(409, "conflict") : Ok("""{"state":"preparing"}"""));
        await _h.PlayWithTabsAsync();
        Show();
        Assert.True(Previously.Notice!.IsBusy);

        _h.Playback.RaiseReport(91);

        await Until(() => Previously.Notice is { IsBusy: false }, "the recap is given up");
        Assert.Equal("Couldn’t write a recap. Try again later.", Previously.Notice!.Text);
        Assert.Single(_h.Bodies(Write));
    }

    [Fact]
    public async Task APoll_KeepsTheRowsOnScreen_OpenedAsTheyAre()
    {
        string preparing = NotAPremiere.Replace("empty", "preparing", StringComparison.Ordinal);
        _h.RecapsOf = _ => Read(ReadyPreviously, preparing);
        await _h.PlayWithTabsAsync();
        Show();
        var rows = Previously.Bullets;
        rows[0].ToggleCommand.Execute(null);

        await _h.Clock.FireNextTimerAsync(TestContext.Current.CancellationToken);
        await Until(() => _h.Queries(Recaps).Count == 2, "the recaps are read again");

        Assert.Same(rows, Previously.Bullets);
        Assert.True(rows[0].IsOpen);
    }

    [Fact]
    public async Task ATranslatedRecap_SaysFromWhat_AndShowsTheOriginalOnRequest()
    {
        const string Translated = """
            { "state": "ready", "language": "es", "translation": { "state": "ready", "language": "en" },
              "bullets": [ { "text": "Ada finds the key." } ] }
            """;
        const string Original = """{ "state": "ready", "language": "es", "bullets": [ { "text": "Ada encuentra la llave." } ] }""";
        _h.RecapsOf = query => Read(query.Contains("original=true", StringComparison.Ordinal) ? Original : Translated);
        await _h.PlayWithTabsAsync();
        Show();
        Assert.Equal(("Translated from Spanish", "Show original"), (Previously.Translation.Status, Previously.Translation.ToggleLabel));

        Previously.Translation.ToggleCommand.Execute(null);
        await Until(() => Previously.Bullets[0].Text == "Ada encuentra la llave.", "the original shows");
        Assert.Equal(("", "Show translation"), (Previously.Translation.Status, Previously.Translation.ToggleLabel));

        Previously.Translation.ToggleCommand.Execute(null);
        Assert.Equal("Ada finds the key.", Previously.Bullets[0].Text);
    }

    [Fact]
    public async Task ARecapWithoutItsTranslation_IsAskedForOnceMore()
    {
        _h.RecapsOf = _ => Read("""
            { "state": "ready", "language": "es", "translation": { "state": "not_started", "language": "en" }, "bullets": [ { "text": "Ada." } ] }
            """);
        _h.Silo.On(HttpMethod.Post, Write, Ok("""{"state":"ready"}"""));
        await _h.PlayWithTabsAsync();

        _h.Playback.RaiseReport(91);
        await Until(() => _h.Queries(Recaps).Count == 2, "the recaps are read again");

        Assert.Single(_h.Bodies(Write));
    }

    [Fact]
    public async Task LastSeason_IsAClosedGroup_ThatReadsItsRecapOnceOpened()
    {
        const string Closed = """{ "state": "ready", "language": "en", "range": { "season": 1, "first_episode": 3, "last_episode": 10 } }""";
        const string Opened = """
            { "state": "ready", "language": "en", "range": { "season": 1, "first_episode": 3, "last_episode": 10 },
              "bullets": [ { "text": "The bridge falls.", "episode": { "season": 1, "number": 10 }, "line": { "start_seconds": 61, "text": "Run!" } } ] }
            """;
        _h.RecapsOf = query => Read("""{"state":"empty","reason":"no_earlier"}""",
            query.Contains("open=last_season", StringComparison.Ordinal) ? Opened : Closed);
        await _h.PlayWithTabsAsync();
        Show();
        var group = Previously.LastSeason;
        Assert.Equal((true, "Season 1", "Last 8 episodes · Show", false), (group.IsShown, group.Title, group.Meta, group.IsOpen));
        Assert.DoesNotContain(_h.Queries(Recaps), q => q.Contains("open=", StringComparison.Ordinal));

        group.ToggleCommand.Execute(null);
        await Until(() => group.Bullets.Count == 1, "the recap shows");

        Assert.Equal("Last 8 episodes · Hide", group.Meta);
        Assert.Equal("S1 · E10 · 1:01", group.Bullets[0].Label);
        Assert.Equal("Nothing earlier in this season.", Previously.Notice!.Text);
        Assert.NotEqual("", Previously.Footer);
    }

    [Fact]
    public async Task EarlierEpisodes_ComeAPageAtATime_AndAPageThatFailedCanBeAskedForAgain()
    {
        _h.RecapsOf = _ => Read(ReadyPreviously, earlier: true);
        _h.Silo.On(HttpMethod.Get, Earlier,
            Ok("""
                { "items": [ { "episode": { "season": 2, "number": 2 }, "events": [ { "text": "They meet.", "line": { "start_seconds": 5, "text": "Hi." } } ] } ],
                  "page": { "has_more": true, "next_cursor": "c1" } }
                """),
            ScriptedSilo.Problem(403, "forbidden"),
            Ok("""{ "items": [ { "episode": { "season": 2, "number": 1 }, "synopsis": "A storm." } ], "page": { "has_more": false } }"""));
        await _h.PlayWithTabsAsync();
        Show();
        Assert.True(Previously.HasEarlier);

        var changed = new List<string?>();
        Previously.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Previously.ShowEarlierCommand.Execute(null);
        var earlier = Previously.Earlier!;
        Assert.True(Previously.IsShowingEarlier);
        await Until(() => earlier.Rows.Count == 1, "the first page shows");
        await earlier.LoadMoreCommand.ExecuteAsync(null);
        Assert.Equal(("Couldn’t load earlier episodes.", 1, true), (earlier.Notice!.Text, earlier.Rows.Count, earlier.HasMore));
        await earlier.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(["They meet.", "A storm."], earlier.Rows.Select(r => r.Text));
        Assert.Equal(("Earlier episodes · E1–E2", false, null), (earlier.Scope, earlier.HasMore, earlier.Notice));
        Assert.EndsWith("&cursor=c1", _h.Queries(Earlier)[2], StringComparison.Ordinal);
        Previously.BackToRecapCommand.Execute(null);
        Assert.Null(Previously.Earlier);
        Assert.False(Previously.IsShowingEarlier);
        Assert.Equal(2, changed.Count(name => name == nameof(Previously.IsShowingEarlier)));
    }

    [Fact]
    public async Task EarlierEpisodesThatCouldNotBeRead_CanBeAskedForAgain()
    {
        _h.RecapsOf = _ => Read(ReadyPreviously, earlier: true);
        _h.Silo.On(HttpMethod.Get, Earlier, ScriptedSilo.Problem(403, "forbidden"),
            Ok("""{ "items": [ { "episode": { "season": 2, "number": 1 }, "synopsis": "A storm." } ], "page": { "has_more": false } }"""));
        await _h.PlayWithTabsAsync();
        Show();

        Previously.ShowEarlierCommand.Execute(null);
        var earlier = Previously.Earlier!;
        await Until(() => earlier.Notice is { IsBusy: false }, "the failure shows");
        Assert.True(earlier.HasMore);
        await earlier.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal((1, false, null), (earlier.Rows.Count, earlier.HasMore, earlier.Notice));
    }

    [Fact]
    public async Task AnOpenGroupOfLastSeason_OffScreen_IsNotReadOn()
    {
        string state = "not_started";
        _h.RecapsOf = _ => Read("""{"state":"empty","reason":"no_earlier"}""",
            $$"""{ "state": "{{state}}", "language": "en", "range": { "season": 1, "first_episode": 3, "last_episode": 10 } }""");
        _h.Silo.On(HttpMethod.Post, Write, Ok("""{"state":"preparing"}"""));
        await _h.PlayWithTabsAsync();
        Show();
        Previously.LastSeason.ToggleCommand.Execute(null);
        await Until(() => OpenedReads() == 1, "the group is read");

        _h.Companion.SelectCommand.Execute(CompanionTab.JustSaid);
        state = "preparing";
        _h.Playback.RaiseReport(91);
        await Until(() => _h.Queries(Recaps).Count == 3, "the recaps are read again");

        Assert.Equal(1, OpenedReads());
        _h.Companion.SelectCommand.Execute(CompanionTab.Previously);
        await Until(() => OpenedReads() == 2, "the group is read again on screen");

        int OpenedReads() => _h.Queries(Recaps).Count(q => q.Contains("open=last_season", StringComparison.Ordinal));
    }
}
