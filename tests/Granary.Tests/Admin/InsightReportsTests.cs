using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class InsightReportsTests
{
    private const string Root = "api/v2/admin/insights/";
    private const string History = "api/v2/admin/playback-history";
    private const string Jobs = "api/v2/admin/subtitle-jobs";
    private const string FirstPage = """{"items":[],"page":{"has_more":true,"next_cursor":"first"}}""";
    private const string NewPage = """{"items":[],"page":{"has_more":true,"next_cursor":"new"}}""";
    private const string LatePage = """{"items":[],"page":{"has_more":true,"next_cursor":"late"}}""";
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();
    private readonly BrowseFakeSilo _silo = new();
    private static readonly InsightFilters Filters = new("custom", "Europe/Berlin", "2026-01-01", "2026-01-30", "2", "4");

    private InsightReportsViewModel Create() => new(_session, new InsightReportsApi(_silo.Http), new AdminInsightsApi(_silo.Http),
        new AdminApi(_silo.Http), new AdminUsersApi(_silo.Http), new TestClock(AdminPayloads.Now));

    [Theory]
    [InlineData(InsightTab.Playback, "activity", true, true)]
    [InlineData(InsightTab.People, "people", true, false)]
    [InlineData(InsightTab.Devices, "devices", true, true)]
    [InlineData(InsightTab.Titles, "titles", true, true)]
    [InlineData(InsightTab.Library, "library", true, true)]
    [InlineData(InsightTab.Bandwidth, "bandwidth", false, false)]
    [InlineData(InsightTab.Ai, "ai", false, false)]
    public async Task OnlyTheVisibleFiltersGoToEachReport(InsightTab tab, string path, bool library, bool account)
    {
        _silo.Map(Root + path, """{ "summary": {}, "accounts": [] }""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(tab, Filters), refresh: true);
        var r = Assert.Single(_silo.To(Root + path));
        Assert.Equal(("1", "7"), (r.AsAccount, r.AsProfile));
        Assert.Equal("custom", r.Query("range"));
        Assert.Equal("2026-01-01", r.Query("from_date"));
        Assert.Equal("2026-01-30", r.Query("to_date"));
        Assert.Equal("true", r.Query("refresh"));
        Assert.Equal(library ? "2" : null, r.Query("library_id"));
        Assert.Equal(account ? "4" : null, r.Query("user_id"));
        Assert.NotEmpty(vm.Report.Sections);
        Assert.Empty(vm.Error);
    }

    [Fact]
    public async Task LateReplyFromAnEarlierTabCannotReplaceTheCurrentReport()
    {
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Root + "activity", (_, _) => reply.Task);
        _silo.Map(Root + "ai", """{"summary":{"requests":52}}""");
        var vm = Create();
        vm.Activate();
        var first = vm.LoadAsync(new(InsightTab.Playback, Filters));
        await vm.LoadAsync(new(InsightTab.Ai, Filters));
        reply.SetResult(BrowseFakeSilo.Json("""{"summary":{"plays":45}}"""));
        await first;
        Assert.Contains(vm.Report.Cards, card => card.Value == "52");
        Assert.Empty(vm.Error);
    }

    [Fact]
    public async Task PeoplePaginationRetainsQueryAndDoesNotLeakAcrossProfiles()
    {
        _silo.Map(Root + "people", """{"total_accounts":3,"accounts":[{"user_id":"2","username":"Alex"}]}""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.People, Filters, Search: "Alex"));
        Assert.True(vm.CanContinue);
        await vm.MoreAsync();
        var second = _silo.To(Root + "people")[1];
        Assert.Equal("1", second.Query("offset"));
        Assert.Equal("Alex", second.Query("search"));
        _session.ProfileId = "8";
        await vm.MoreAsync();
        Assert.Equal(2, _silo.To(Root + "people").Count);
        Assert.Empty(vm.Report.Sections);
        Assert.False(vm.CanContinue);
    }

    [Fact]
    public async Task TitleSortAndDetailsUseTheSameAccountScope()
    {
        _silo.Map(Root + "titles", """{"movies":[{"title":"Film","content_id":"film","plays":4,"viewers":3}]}""");
        _silo.Map(Root + "titles/film", """{"title":"Film","summary":{"plays":4}}""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Titles, Filters, Sort: "viewers"));
        var row = Assert.Single(vm.Report.Sections[0].Rows);
        Assert.Equal("Film", row.Label);
        var detail = await vm.DetailAsync(row.Link!);
        Assert.Equal("Film", detail.Title);
        Assert.Equal("viewers", Assert.Single(_silo.To(Root + "titles")).Query("sort"));
        Assert.Equal("4", Assert.Single(_silo.To(Root + "titles/film")).Query("user_id"));
    }

    [Fact]
    public async Task TheWeekStartsOnMondayAsInTheServersHeatmap()
    {
        _silo.Map(Root + "activity", """
            {"summary": {"plays": 4}, "heatmap": [{"day_of_week": 0, "hour": 9, "plays": 4}]}
            """);
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Playback, Filters));
        var grid = Assert.Single(vm.Report.Sections, section => section.Heatmap);
        Assert.Equal("Mon", grid.Rows[0].Label);
        Assert.Equal("4", grid.Rows[0].Cells[9]);
        Assert.Equal("Sun", grid.Rows[6].Label);
    }

    [Fact]
    public async Task AiAverageIncludesQuietDaysAndExcludesDaysBeforeTrackingAndTheExclusiveEnd()
    {
        _silo.Map(Root + "ai", """
            {"from": "2026-01-01T00:00:00Z", "to": "2026-01-05T00:00:00Z", "tracking_since": "2026-01-02",
             "summary": {"requests": 12}, "points": [{"date": "2026-01-03", "input_tokens": 100}]}
            """);
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Ai, Filters));
        Assert.StartsWith("4 ", vm.Report.Cards[1].Hint, StringComparison.Ordinal);
        var points = vm.Report.Sections[0].Plots![0].Points;
        Assert.Equal(["2026-01-02", "2026-01-03", "2026-01-04"], points.Select(p => p.Label));
        Assert.Equal([0d, 100d, 0d], points.Select(p => p.Values[0]));
    }

    [Fact]
    public async Task ANewDrillDown_DisplacesAnOlderDetailRead()
    {
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Root + "titles", "{}");
        _silo.Map(Root + "titles/first", (_, _) => held.Task);
        _silo.Map(Root + "titles/second", """{"title":"Second","summary":{"plays":4}}""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Titles, Filters));

        var old = vm.DetailAsync(new(TitleId: "first"));
        var current = await vm.DetailAsync(new(TitleId: "second"));
        held.SetResult(BrowseFakeSilo.Json("""{"title":"First","summary":{"plays":3}}"""));

        Assert.Equal("Second", current.Title);
        Assert.Same(InsightReport.Empty, await old);
    }

    [Fact]
    public async Task ClosingADialog_DropsAnInFlightTitleAndCancelsItsRead()
    {
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken read = default;
        _silo.Map(Root + "titles", "{}");
        _silo.Map(Root + "titles/film", (_, token) =>
        {
            read = token;
            return held.Task;
        });
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Titles, Filters));
        var loading = vm.DetailAsync(new(TitleId: "film"));

        vm.CloseDialog();
        held.SetResult(BrowseFakeSilo.Json("""{"title":"Film","summary":{"plays":1}}"""));
        Assert.Same(InsightReport.Empty, await loading);
        Assert.True(read.IsCancellationRequested);
        Assert.NotEmpty(vm.Report.Sections);
    }

    [Fact]
    public async Task History_LabelsTheStartTime()
    {
        _silo.Map(History, """{"items":[{"media_title":"Film","started_at":"2026-01-02T00:30:00Z"}]}""");
        var vm = Create();
        vm.Activate();
        var section = Assert.Single((await vm.HistoryAsync()).Sections);
        Assert.Equal("Started", section.Headers![^1]);
        Assert.NotEmpty(Assert.Single(section.Rows).Cells[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReopeningHistory_DiscardsThePreviousDialogsContinuation(bool closeFirst)
    {
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(History, FirstPage);
        var vm = Create();
        vm.Activate();
        await vm.HistoryAsync();
        _silo.Map(History, (_, _) => held.Task);
        var old = vm.HistoryAsync(true);
        if (closeFirst)
        {
            vm.CloseDialog();
            Assert.False(vm.HasMoreHistory);
            Assert.Same(InsightReport.Empty, await vm.HistoryAsync(true));
        }
        _silo.Map(History, NewPage);
        await vm.HistoryAsync();
        held.SetResult(BrowseFakeSilo.Json(LatePage));
        var late = await old;

        await vm.HistoryAsync(true);
        Assert.Equal([null, "first", null, "new"], _silo.To(History).Select(r => r.Query("cursor")));
        Assert.Same(InsightReport.Empty, late);
        Assert.False(vm.HasMoreHistory);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefreshingJobs_DiscardsThePreviousContinuation(bool clearFirst)
    {
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(Jobs, FirstPage);
        var vm = Create();
        vm.Activate();
        await vm.JobsAsync();
        _silo.Map(Jobs, (_, _) => held.Task);
        var old = vm.JobsAsync(true);
        if (clearFirst)
        {
            vm.ClearReport();
            Assert.False(vm.HasMoreJobs);
            Assert.Null(await vm.JobsAsync(true));
        }
        _silo.Map(Jobs, NewPage);
        await vm.JobsAsync();
        held.SetResult(BrowseFakeSilo.Json(LatePage));
        var late = await old;

        await vm.JobsAsync(true);
        Assert.Equal([null, "first", null, "new"], _silo.To(Jobs).Select(r => r.Query("cursor")));
        Assert.Null(late);
        Assert.False(vm.HasMoreJobs);
    }

    [Fact]
    public async Task FailedJobsContinuation_RetriesTheSamePage()
    {
        _silo.Map(Jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(Jobs, FirstPage);
        var vm = Create();
        vm.Activate();
        await vm.JobsAsync();
        _silo.Map(Jobs, _ => BrowseFakeSilo.Problem(500, "internal"));
        Assert.Null(await vm.JobsAsync(true));
        Assert.True(vm.HasMoreJobs);

        _silo.Map(Jobs, """{"items":[{"title":"Second page"}]}""");
        Assert.Equal("Second page", Assert.Single((await vm.JobsAsync(true))!.Rows).Label);
        Assert.Equal([null, "first", "first"], _silo.To(Jobs).Select(r => r.Query("cursor")));
        Assert.False(vm.HasMoreJobs);
    }

    [Fact]
    public async Task OptionalJobsWaitForAnAvailableCapabilityAndFollowTheSelectedPeriod()
    {
        const string jobs = "api/v2/admin/subtitle-jobs";
        _silo.Map(jobs + "/capabilities", """{"available":true,"allowed":false,"state":"denied"}""");
        var vm = Create();
        vm.Activate();
        Assert.Null(await vm.JobsAsync());
        Assert.Empty(_silo.To(jobs));
        _silo.Map(jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(jobs, """{"total":1,"items":[{"title":"Example","progress":0.5}]}""");
        _silo.Map(jobs + "/history", """{"completed":3,"failed":1,"recent":[{"title":"Example"}]}""");
        Assert.Equal("Example", Assert.Single((await vm.JobsAsync())!.Rows).Label);
        Assert.Single((await vm.RecentAsync("week"))!.Rows);
        Assert.Equal("week", Assert.Single(_silo.To(jobs + "/history")).Query("period"));
    }
}
