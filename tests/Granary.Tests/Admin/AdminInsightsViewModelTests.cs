using Granary.Core.Api.Admin;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class AdminInsightsViewModelTests
{
    private const string Capabilities = "api/v2/admin/insights/capabilities";
    private const string Problems = "api/v2/admin/insights/problems";
    private const string Page = Problems + "/page";
    private const string First = """
        {
          "totals": { "problems": 3, "failed_starts": 1, "heavy_buffering": 1, "ended_before_picture": 2,
                      "refused_starts": { "fault": 1, "not_supported": 14, "policy": 5 } },
          "problems": [ { "kind": "heavy_buffering", "title": "Episode", "series_title": "Series", "client_name": "Silo Android",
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

    private AdminInsightsViewModel Create() => new(_session, new AdminInsightsApi(_silo.Http), new TestClock(AdminPayloads.Now),
        _silo.Logs.For<AdminInsightsViewModel>());

    [Fact]
    public async Task ReadsTheAdministratorsMonth_AndKeepsPolicyAndUnsupportedStartsOutOfProblems()
    {
        var vm = Create();

        await vm.ActivateAsync();

        Assert.Equal(LibraryLoadState.Ready, vm.State);
        Assert.Equal("30d", Assert.Single(_silo.To(Page)).Query("range"));
        Assert.All(_silo.Requests, request => Assert.Equal((HttpMethod.Get, "1", "7"), (request.Method, request.AsAccount, request.AsProfile)));
        Assert.Equal("3", vm.Total.Value);
        Assert.Equal("20", vm.Refused.Value);
        var row = Assert.Single(vm.Problems);
        Assert.Contains("25%", row.Evidence, StringComparison.Ordinal);
        Assert.Contains("Silo Android", row.Detail, StringComparison.Ordinal);
        Assert.Contains("HLS not supported by client", Assert.Single(vm.Refusals).Evidence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EachListContinuesAlone_AndChangingTheRangeStartsBothOver()
    {
        var vm = Create();
        await vm.ActivateAsync();
        _silo.Map(Page, """
            { "totals": { "refused_starts": {} }, "problems": [ { "kind": "failed_start", "title": "Another" } ],
              "refusals": [ { "kind": "policy", "title": "Refused", "count": 1 } ] }
            """);

        await vm.MoreProblemsCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Problems.Count);
        Assert.Single(vm.Refusals);
        Assert.False(vm.HasMoreProblems);
        Assert.True(vm.HasMoreRefusals);
        await vm.MoreRefusalsCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Refusals.Count);
        Assert.Equal(2, vm.Problems.Count);

        await vm.ShowRangeAsync(0);
        var reads = _silo.To(Page);
        Assert.Equal("7d", reads[^1].Query("range"));
        Assert.Equal([null, "p+1", null, null], reads.Select(r => r.Query("problems_cursor")));
        Assert.Equal([null, null, "r=2", null], reads.Select(r => r.Query("refusals_cursor")));
        Assert.Single(vm.Problems);
        Assert.Single(vm.Refusals);
    }

    [Fact]
    public async Task AServerWithoutPaging_ShowsItsLatestRowsAndWarnsAboutTruncation()
    {
        _silo.Map(Capabilities, """{ "available": true, "problems": true }""");
        _silo.Map(Problems, """{ "totals": { "refused_starts": {} }, "problems": [ { "kind": "failed_start" } ], "problems_truncated": true }""");
        var vm = Create();

        await vm.ActivateAsync();

        Assert.Empty(_silo.To(Page));
        Assert.Single(vm.Problems);
        Assert.True(vm.Truncated);
        Assert.False(vm.HasMoreProblems);
    }

    [Fact]
    public async Task WithoutTheCapability_TheReportIsNotRequested()
    {
        _silo.Map(Capabilities, """{ "available": true }""");
        var vm = Create();
        await vm.ActivateAsync();

        Assert.Equal(LibraryLoadState.Unavailable, vm.State);
        Assert.Single(_silo.Requests);
    }

    [Fact]
    public async Task AnotherProfileNeverGetsTheReportsContinuation()
    {
        var vm = Create();
        await vm.ActivateAsync();
        _session.ProfileId = "8";

        await vm.MoreProblemsCommand.ExecuteAsync(null);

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

        var loading = vm.ActivateAsync();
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

        await vm.ActivateAsync();

        Assert.True(vm.IsUnavailable);
        Assert.Empty(_silo.To(Page));
    }

    [Fact]
    public async Task AnExpiredCursor_ReplacesBothListsWithOneFreshReport()
    {
        var vm = Create();
        await vm.ActivateAsync();
        _silo.Map(Page, request => request.RequestUri!.Query.Contains("problems_cursor", StringComparison.Ordinal)
            ? BrowseFakeSilo.Problem(400, "invalid_cursor")
            : BrowseFakeSilo.Json("""{ "totals": { "refused_starts": {} }, "problems": [], "refusals": [] }"""));

        await vm.MoreProblemsCommand.ExecuteAsync(null);

        Assert.True(vm.HasReport);
        Assert.True(vm.IsEmpty);
        Assert.False(vm.HasMoreProblems);
        Assert.False(vm.HasMoreRefusals);
        Assert.Equal([null, "p+1", null], _silo.To(Page).Select(r => r.Query("problems_cursor")));
    }

    [Fact]
    public async Task AServerRefusal_ClearsEarlierResultsInsteadOfKeepingThemOnScreen()
    {
        var vm = Create();
        await vm.ActivateAsync();
        _silo.Map(Page, _ => BrowseFakeSilo.Problem(403, "forbidden"));

        await vm.MoreRefusalsCommand.ExecuteAsync(null);

        Assert.Equal(LibraryErrors.Denied, vm.ErrorText);
        Assert.Empty(vm.Refusals);
        Assert.Empty(vm.Problems);
        Assert.False(vm.IsLoading);
    }
}
