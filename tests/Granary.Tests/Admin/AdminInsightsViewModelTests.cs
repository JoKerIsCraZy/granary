using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class AdminInsightsViewModelTests
{
    private static readonly InsightFilters Month = new("30d", "UTC", null, null, null, null);
    private const string Capabilities = "api/v2/admin/insights/capabilities";
    private const string Problems = "api/v2/admin/insights/problems";
    private const string Page = Problems + "/page";
    private const string First = """
        {
          "from": "2026-01-01T00:00:00Z", "to": "2026-01-04T00:00:00Z", "tz": "UTC",
          "coverage": { "sessions": 5, "pictured_sessions": 1, "reporting_sessions": 4, "unreported_sessions": 1,
                        "reports_since": "2026-01-01T00:00:00Z", "refusals_since": "2026-01-02T00:00:00Z" },
          "groups": [ { "key": "Silo Android", "sessions": 5, "pictured_sessions": 1, "heavy_buffering": 1 } ],
          "groups_page": { "has_more": true, "next_cursor": "g&2" }, "groups_total": 5,
          "timeline": [ { "date": "2026-01-02", "failed_starts": 1, "heavy_buffering": 1, "ended_before_picture": 2,
                        "fault": 1, "not_supported": 14, "policy": 5 } ],
          "totals": { "problems": 3, "failed_starts": 1, "heavy_buffering": 1, "ended_before_picture": 2,
                      "refused_starts": { "fault": 1, "not_supported": 14, "policy": 5 } },
          "problems": [ { "kind": "heavy_buffering", "title": "Episode", "series_title": "Series", "session_id": "s-42", "season_number": 1, "episode_number": 3, "client_name": "Silo Android",
                          "client_version": "1.3.0", "client_build": "31",
                          "user_name": "Sam", "started_at": "2026-01-02T02:55:05.678Z", "stall_total_ms": 5000, "played_ms": 15000 } ],
          "problems_page": { "has_more": true, "next_cursor": "p+1" },
          "refusals": [ { "kind": "not_supported", "title": "Movie", "reason": "client_hls_unsupported", "count": 14 } ],
          "refusals_page": { "has_more": true, "next_cursor": "r=2" }
        }
        """;

    private readonly BrowseFakeSilo _silo = new();
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();

    public AdminInsightsViewModelTests()
    {
        _silo.Map(Capabilities, """{ "available": true, "problems": true, "problems_page": true }""");
        _silo.Map(Page, First);
    }

    private AdminInsightsViewModel Create(TimeProvider? clock = null) => new(_session, new AdminInsightsApi(_silo.Http), clock ?? new TestClock(AdminPayloads.Now),
        _silo.Logs.For<AdminInsightsViewModel>());

    [Fact]
    public async Task ReadsTheAdministratorsMonth_AndKeepsPolicyAndUnsupportedStartsOutOfProblems()
    {
        var vm = Create();

        await vm.LoadAsync(Month, false, false);

        Assert.Equal(LibraryLoadState.Ready, vm.State);
        Assert.Equal("30d", Assert.Single(_silo.To(Page)).Query("range"));
        Assert.All(_silo.Requests, request => Assert.Equal((HttpMethod.Get, "1", "7"), (request.Method, request.AsAccount, request.AsProfile)));
        Assert.Equal("3", vm.Cards[0].Value);
        Assert.Equal("2", vm.Cards[1].Value);
        Assert.Equal("14", vm.Cards[4].Value);
        Assert.Equal(5, vm.Cards.Count);
        Assert.Equal("20", vm.RefusalChart.Total);
        Assert.Equal("4", vm.ProblemChart.Total);
        Assert.Equal(3, vm.ProblemChart.Buckets.Count);
        Assert.Equal(0d, vm.ProblemChart.Buckets[0].First);
        Assert.Equal(30d, vm.ProblemChart.Buckets[1].First);
        Assert.NotEmpty(vm.Coverage);
        Assert.True(vm.ShowRetention);
        var row = Assert.Single(vm.Problems);
        Assert.Contains("25%", row.Evidence, StringComparison.Ordinal);
        Assert.Equal(("Silo Android", "1.3.0 (31)"), (row.Client, row.Version));
        Assert.Empty(Assert.Single(vm.Refusals).Version);
        Assert.Equal("Series", row.Title);
        Assert.Equal("S01E03 · Episode", row.Subtitle);
        Assert.Contains("HLS not supported by client", Assert.Single(vm.Refusals).Evidence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AThirtyOneDayTimeline_GroupsPairsAndEndsWithASingleDay()
    {
        _silo.Map(Page, """
            {
              "from": "2026-01-01T00:00:00Z", "to": "2026-02-01T00:00:00Z", "tz": "UTC",
              "totals": { "failed_starts": 5, "heavy_buffering": 3, "ended_before_picture": 2, "refused_starts": {} },
              "timeline": [
                { "date": "2026-01-01", "failed_starts": 2 },
                { "date": "2026-01-02", "failed_starts": 2, "heavy_buffering": 2 },
                { "date": "2026-01-03", "ended_before_picture": 1 },
                { "date": "2026-01-31", "failed_starts": 1, "heavy_buffering": 1, "ended_before_picture": 1 }
              ]
            }
            """);
        var vm = Create();
        await vm.LoadAsync(new("custom", "UTC", "2026-01-01", "2026-01-31", null, null), false, false);

        var chart = vm.ProblemChart;
        Assert.Equal(16, chart.Buckets.Count);
        Assert.Equal("6", chart.Maximum);
        Assert.Equal("10", chart.Total);
        Assert.Equal((80d, 40d, 0d), Heights(chart.Buckets[0]));
        Assert.Equal((0d, 0d, 20d), Heights(chart.Buckets[1]));
        Assert.Equal((0d, 0d, 0d), Heights(chart.Buckets[^2]));
        Assert.Equal((20d, 20d, 20d), Heights(chart.Buckets[^1]));
        Assert.Equal(["50%", "30%", "20%"], chart.Legend.Select(series => series.Share));
        Assert.Equal(DateText.MediumDate(new DateTime(2026, 1, 31)), chart.End);
        Assert.Equal(chart.End, chart.Buckets[^1].Hint.Split('\n')[0]);
        Assert.Equal($"{chart.Start} – {DateText.MediumDate(new DateTime(2026, 1, 2))}", chart.Buckets[0].Hint.Split('\n')[0]);

        static (double, double, double) Heights(ProblemBucket bar) => (bar.First, bar.Second, bar.Third);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task MissingGroupKeys_CannotApplyAnEmptyFilter(int index)
    {
        _silo.Map(Page, """
            { "totals": { "refused_starts": {} }, "groups": [ { "key": null }, { "key": "" }, { "key": " " } ] }
            """);
        var vm = Create();
        await vm.LoadAsync(Month, false, false);
        await vm.SelectGroupAsync(index);
        int reads = _silo.Requests.Count;

        Assert.Equal(3, vm.Groups.Count);
        foreach (var group in vm.Groups)
        {
            Assert.False(group.CanFilter);
            await vm.ApplyGroupAsync(group);
        }
        Assert.Empty(vm.Chips);
        Assert.Equal(reads, _silo.Requests.Count);
    }

    [Fact]
    public async Task UtcFilter_UsesTheReportDayForBothListsChartsCoverageAndSession()
    {
        var clock = new ManualTimeProvider { Zone = TimeZoneInfo.CreateCustomTimeZone("West", TimeSpan.FromHours(-8), "West", "West") };
        _silo.Map(Page, """
            {
              "from": "2026-01-02T00:00:00Z", "to": "2026-01-03T00:00:00Z",
              "coverage": { "sessions": 1, "reports_since": "2026-01-02T00:30:00Z" },
              "totals": { "failed_starts": 1, "refused_starts": { "fault": 1 } },
              "timeline": [ { "date": "2026-01-02", "failed_starts": 1, "fault": 1 } ],
              "problems": [ { "kind": "failed_start", "session_id": "s", "started_at": "2026-01-02T00:30:00Z" } ],
              "refusals": [ { "kind": "fault", "last_at": "2026-01-02T00:30:00Z" } ]
            }
            """);
        _silo.Map("api/v2/admin/playback-history/s", """{ "session_id": "s", "started_at": "2026-01-02T00:30:00Z" }""");
        var vm = Create(clock);
        await vm.LoadAsync(Month, false, false);

        var instant = new DateTime(2026, 1, 2, 0, 30, 0, DateTimeKind.Utc);
        string day = DateText.MediumDate(instant);
        string stamp = DateText.DateTime(instant, seconds: false, medium: true);
        Assert.Equal("UTC", Assert.Single(_silo.To(Page)).Query("tz"));
        var row = Assert.Single(vm.Problems);
        Assert.Equal(stamp, row.When);
        Assert.Equal(stamp, Assert.Single(vm.Refusals).When);
        Assert.Contains(day, vm.Coverage, StringComparison.Ordinal);
        Assert.Equal(day, vm.ProblemChart.Start);
        Assert.Equal(day, vm.RefusalChart.Start);
        await vm.OpenSessionAsync(row);
        Assert.Contains(vm.Details, field => field.Value == stamp);

        await vm.LoadAsync(Month with { Zone = clock.Zone.Id }, false, false);
        Assert.Equal(DateText.DateTime(instant.AddHours(-8), seconds: false, medium: true), Assert.Single(vm.Problems).When);
    }

    [Fact]
    public async Task EachTableKeepsItsCursor_WhenAnotherPagesOrFilters()
    {
        var vm = Create();
        await vm.LoadAsync(Month, false, false);
        _silo.Map(Page, First.Replace("p+1", "p+2", StringComparison.Ordinal));
        await vm.ChangePageAsync(ProblemList.Problems, 1);
        Assert.True(vm.ProblemsPage.HasPrevious);
        Assert.Single(vm.Problems);
        _silo.Map(Page, First.Replace("p+1", "p+2", StringComparison.Ordinal).Replace("r=2", "r=3", StringComparison.Ordinal));
        await vm.ChangePageAsync(ProblemList.Refusals, 1);
        await vm.FilterKindAsync(ProblemList.Problems, "failed_start");
        await vm.ChangePageAsync(ProblemList.Refusals, -1);
        await vm.LoadAsync(Month with { Range = "7d" }, false, false);
        var reads = _silo.To(Page);
        Assert.Equal("true", reads[0].Query("include_total"));
        Assert.Equal("10", reads[0].Query("groups_limit"));
        Assert.Equal("7d", reads[^1].Query("range"));
        Assert.Equal([null, "p+1", "p+1", null, null, null], reads.Select(r => r.Query("problems_cursor")));
        Assert.Equal([null, null, "r=2", "r=2", null, null], reads.Select(r => r.Query("refusals_cursor")));
        Assert.Equal("failed_start", reads[^1].Query("problem_kind"));
        Assert.False(vm.ProblemsPage.HasPrevious);
        Assert.False(vm.RefusalsPage.HasPrevious);
    }

    [Fact]
    public async Task TheSharedFiltersAndDrillDownsApplyTogether_AndResetClearsLocalChoices()
    {
        var vm = Create();
        var scope = new InsightFilters("custom", "Europe/Berlin", "2026-01-01", "2026-01-03", "5", "9");
        await vm.LoadAsync(scope, false, false);
        Assert.False(vm.HasPreferences);
        await vm.ResizeAsync(ProblemList.Groups, 1);
        Assert.True(vm.HasPreferences);
        await vm.ApplyGroupAsync(Assert.Single(vm.Groups));
        await vm.SelectGroupAsync(3);
        await vm.SelectMethodAsync(2);
        await vm.SelectReasonAsync(1);
        await vm.LoadAsync(scope, true, false);
        var query = _silo.To(Page)[^1];
        Assert.Equal("true", query.Query("refresh"));
        Assert.Equal("2026-01-01", query.Query("from_date"));
        Assert.Equal("Europe/Berlin", query.Query("tz"));
        Assert.Equal("9", query.Query("user_id"));
        Assert.Equal("5", query.Query("library_id"));
        Assert.Equal("Silo Android", query.Query("client_name"));
        Assert.Equal("25", query.Query("groups_limit"));
        Assert.Equal("play_method", query.Query("group_by"));
        Assert.Equal("remux", query.Query("play_method"));
        Assert.Equal("video_codec_unsupported", query.Query("adaptation_reason"));

        await vm.LoadAsync(Month, false, true);
        Assert.False(vm.HasPreferences);
        var reset = _silo.To(Page)[^1];
        Assert.Equal("10", reset.Query("groups_limit"));
        Assert.Equal("client", reset.Query("group_by"));
        Assert.Null(reset.Query("play_method"));
        Assert.Null(reset.Query("client_name"));
        Assert.Null(reset.Query("adaptation_reason"));
    }

    [Fact]
    public async Task AProblemOpensOnlyItsOwnSession_AndLeavingClearsIt()
    {
        const string path = "api/v2/admin/playback-history/s-42";
        _silo.Map(path, """
            { "session_id": "s-42", "media_title": "Episode", "played_seconds": 90, "source_video_codec": "hevc", "client_name": "Silo Android",
              "client_version": "1.3.0", "client_build": "31", "device_platform": "Android", "media_transport": "direct" }
            """);
        var vm = Create();
        await vm.LoadAsync(Month, false, false);
        await vm.OpenSessionAsync(Assert.Single(vm.Problems));
        Assert.Equal("7", Assert.Single(_silo.To(path)).AsProfile);
        Assert.Contains(vm.Details, detail => detail.Value.Contains("hevc", StringComparison.Ordinal));
        Assert.Contains(vm.Details, detail => detail.Value == "Silo Android 1.3.0 (31) · Android");
        Assert.Contains(vm.Details, detail => detail.Value.EndsWith("Silo Direct", StringComparison.Ordinal));
        vm.Deactivate();
        Assert.Empty(vm.Details);
    }

    [Fact]
    public async Task AServerWithoutPaging_ShowsItsLatestRowsAndWarnsAboutTruncation()
    {
        _silo.Map(Capabilities, """{ "available": true, "problems": true }""");
        _silo.Map(Problems, """{ "totals": { "refused_starts": {} }, "problems": [ { "kind": "failed_start" } ], "problems_truncated": true }""");
        var vm = Create();

        await vm.LoadAsync(Month, false, false);

        Assert.Empty(_silo.To(Page));
        Assert.Single(vm.Problems);
        Assert.NotEmpty(vm.ProblemsPage.TruncatedText);
        Assert.False(vm.ProblemChart.Available);
        Assert.False(vm.ProblemsPage.HasNext);
    }

    [Fact]
    public async Task WithoutTheCapability_TheReportIsNotRequested()
    {
        _silo.Map(Capabilities, """{ "available": true }""");
        var vm = Create();
        await vm.LoadAsync(Month, false, false);

        Assert.Equal(LibraryLoadState.Unavailable, vm.State);
        Assert.Single(_silo.Requests);
    }

    [Fact]
    public async Task AnotherProfileNeverGetsTheReportsContinuation()
    {
        var vm = Create();
        await vm.LoadAsync(Month, false, false);
        _session.ProfileId = "8";

        await vm.ChangePageAsync(ProblemList.Problems, 1);

        Assert.Single(_silo.To(Page));
        Assert.Empty(vm.Problems);
        Assert.Empty(vm.Refusals);
    }

    [Fact]
    public async Task AReadFinishedAfterLeaving_IsDiscarded()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Page, (_, _) => answer.Task);
        var vm = Create();

        var loading = vm.LoadAsync(Month, false, false);
        vm.Deactivate();
        answer.SetResult(BrowseFakeSilo.Json(First));
        await loading;

        Assert.Equal(LibraryLoadState.Idle, vm.State);
        Assert.Empty(vm.Problems);
    }

    [Fact]
    public async Task AServerWithoutInsights_ReturnsNotFoundAndShowsUnavailable()
    {
        _silo.Map(Capabilities, _ => BrowseFakeSilo.Problem(404, "not_found"));
        var vm = Create();

        await vm.LoadAsync(Month, false, false);

        Assert.True(vm.IsUnavailable);
        Assert.Empty(_silo.To(Page));
    }

    [Fact]
    public async Task AnExpiredCursor_ReplacesBothListsWithOneFreshReport()
    {
        var vm = Create();
        await vm.LoadAsync(Month, false, false);
        _silo.Map(Page, request => request.RequestUri!.Query.Contains("problems_cursor", StringComparison.Ordinal)
            ? BrowseFakeSilo.Problem(400, "invalid_cursor")
            : BrowseFakeSilo.Json("""{ "totals": { "refused_starts": {} }, "problems": [], "refusals": [] }"""));

        await vm.ChangePageAsync(ProblemList.Problems, 1);

        Assert.True(vm.HasReport);
        Assert.True(vm.IsEmpty);
        Assert.False(vm.ProblemsPage.HasNext);
        Assert.False(vm.RefusalsPage.HasNext);
        Assert.Equal([null, "p+1", null], _silo.To(Page).Select(r => r.Query("problems_cursor")));
    }

    [Fact]
    public async Task AServerRefusal_ClearsEarlierResultsInsteadOfKeepingThemOnScreen()
    {
        var vm = Create();
        await vm.LoadAsync(Month, false, false);
        _silo.Map(Page, _ => BrowseFakeSilo.Problem(403, "forbidden"));

        await vm.ChangePageAsync(ProblemList.Refusals, 1);

        Assert.Equal(LibraryErrors.Denied, vm.ErrorText);
        Assert.Empty(vm.Refusals);
        Assert.Empty(vm.Problems);
        Assert.False(vm.IsLoading);
    }
}
