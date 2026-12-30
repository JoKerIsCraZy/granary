using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class AdminRequestsViewModelTests
{
    private const string Root = "api/v2/admin/requests";
    private const string Access = Root + "/capabilities";
    private const string CountPath = Root + "/counts";
    private const string ActionPath = Root + "/r-1/";
    private const string Pending = """
        {"id":"r-1","title":"Heat","year":1995,"media_type":"movie","status":"pending","outcome":"active",
         "requested_by_user_id":"3","tmdb_id":949,"source":"watchlist","created_at":"2026-01-02T03:04:05.678Z"}
        """;
    private const string Failed = """
        {"id":"r-1","title":"Heat","status":"approved","outcome":"failed","last_error":"unavailable"}
        """;
    private const string FirstPage = """{"items":[{"id":"r-1","title":"One","status":"pending","outcome":"active"}],"page":{"has_more":true,"next_cursor":"a+b /"}}""";
    private const string Empty = """{"items":[],"page":{"has_more":false}}""";
    private readonly BrowseFakeSilo _silo = new();
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();
    private readonly ManualTimeProvider _clock = new();

    public AdminRequestsViewModelTests()
    {
        _silo.Map(Access, """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(CountPath, """{"needs_approval":1,"in_progress":2,"failed":1,"done":5,"requests_enabled":true}""");
        _silo.Map("api/v2/admin/users", """{"items":[{"id":"3","username":"ana"}],"page":{"has_more":false}}""");
        _silo.Map(Root, Page(Pending));
    }

    private static string Page(string item) => $$"""{"items":[{{item}}],"page":{"has_more":false} }""";

    private AdminRequestsViewModel Create() => new(_session, new AdminRequestsApi(_silo.Http), new AdminUsersApi(_silo.Http), _clock);

    private async Task<AdminRequestsViewModel> OpenAsync()
    {
        var vm = Create();
        await vm.ActivateAsync();
        return vm;
    }

    [Fact]
    public async Task OpensPendingWithCountsAndNamesBoundToTheActingAdministrator()
    {
        var vm = await OpenAsync();
        Assert.Equal(AdminRequestView.Pending, vm.View);
        Assert.Equal(1, vm.Pending);
        Assert.Equal(5, vm.Done);
        Assert.True(vm.CanAct);
        var row = Assert.Single(vm.Rows);
        Assert.Equal("Heat", row.Title);
        Assert.Equal("ana", row.Requester);
        Assert.True(row.CanApprove);
        Assert.True(row.CanDecline);
        Assert.False(row.CanCancel);
        Assert.False(row.CanRetry);
        var request = Assert.Single(_silo.To(Root));
        Assert.Equal("needs_approval", request.Query("view"));
        Assert.Equal("25", request.Query("limit"));
        Assert.Null(request.Query("q"));
        Assert.All(_silo.Requests, r => Assert.Equal(("1", "7"), (r.AsAccount, r.AsProfile)));
    }

    [Fact]
    public async Task NoPendingStartsOnInProgressAndARefreshKeepsTheChosenTab()
    {
        _silo.Map(CountPath, """{"needs_approval":0,"in_progress":2,"failed":1,"done":5}""");
        _silo.Map(Root, Empty);
        var vm = await OpenAsync();
        Assert.Equal(AdminRequestView.InProgress, vm.View);
        await vm.SelectAsync(AdminRequestView.Failed);
        await vm.RefreshAsync();
        Assert.Equal(["in_progress", "failed", "failed"], _silo.To(Root).Select(r => r.Query("view")));
        Assert.True(vm.IsEmpty);
    }

    [Theory]
    [InlineData("pending", "active", "[]", true, false, false)]
    [InlineData("approved", "active", "[]", false, false, true)]
    [InlineData("approved", "active", "[{\"status\":\"failed\"}]", false, false, true)]
    [InlineData("approved", "active", "[{\"status\":\"failed\"},{\"status\":\"queued\"}]", false, false, false)]
    [InlineData("approved", "active", "[{}]", false, false, false)]
    [InlineData("queued", "active", "[]", false, false, false)]
    [InlineData("downloading", "active", "[]", false, false, false)]
    [InlineData("approved", "failed", "[]", false, true, true)]
    [InlineData("pending", "declined", "[]", false, false, false)]
    [InlineData("pending", "cancelled", "[]", false, false, false)]
    [InlineData("completed", "active", "[]", false, false, false)]
    [InlineData("pending", "new", "[]", false, false, false)]
    public async Task ActionsMatchSilosQueueRules(string status, string outcome, string targets, bool decide, bool retry, bool cancel)
    {
        _silo.Map(Root, Page($$"""{"id":"r-1","title":"Heat","status":"{{status}}","outcome":"{{outcome}}","targets":{{targets}} }"""));
        var vm = await OpenAsync();
        var row = Assert.Single(vm.Rows);
        Assert.Equal((decide, decide, retry, cancel), (row.CanApprove, row.CanDecline, row.CanRetry, row.CanCancel));
    }

    [Theory]
    [InlineData(AdminRequestAction.Approve, "approve", false, null)]
    [InlineData(AdminRequestAction.Decline, "decline", false, "Already in library")]
    [InlineData(AdminRequestAction.Cancel, "cancel", true, "No longer needed")]
    [InlineData(AdminRequestAction.Retry, "retry", true, null)]
    public async Task DecisionsUseTheAdminRouteOnceAndReadTheQueueAgain(AdminRequestAction action, string operation, bool failed, string? reason)
    {
        _silo.Map(Root, Page(failed ? Failed : Pending));
        var vm = await OpenAsync();
        var row = Assert.Single(vm.Rows);
        _silo.Map(ActionPath + operation, """{"id":"r-1","status":"approved","outcome":"active"}""");
        _silo.Map(Root, Empty);
        _silo.Map(CountPath, """{"needs_approval":0,"failed":0,"done":6}""");
        await vm.ApplyAsync(row, action, reason is null ? "ignored" : $"  {reason}  ");
        var sent = Assert.Single(_silo.To(ActionPath + operation));
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(("1", "7"), (sent.AsAccount, sent.AsProfile));
        using var body = JsonDocument.Parse(sent.Body!);
        Assert.Equal(reason, body.RootElement.TryGetProperty("reason", out var value) ? value.GetString() : null);
        Assert.Equal(reason is null ? 0 : 1, body.RootElement.EnumerateObject().Count());
        Assert.Empty(vm.Rows);
        Assert.Equal(0, vm.Pending);
        Assert.Equal(2, _silo.To(Root).Count);
        Assert.False(vm.NoticeIsError);
        Assert.NotEmpty(vm.Notice);
    }

    [Fact]
    public async Task DoubleClickAndAnOldDialogCannotSubmitTwice()
    {
        var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(ActionPath + "approve", (_, _) => pending.Task);
        var vm = await OpenAsync();
        var row = Assert.Single(vm.Rows);
        var approval = vm.ApplyAsync(row, AdminRequestAction.Approve);
        Assert.False(vm.CanAct);
        await vm.ApplyAsync(row, AdminRequestAction.Decline, "no");
        await vm.ApplyAsync(row, AdminRequestAction.Approve);
        pending.SetResult(BrowseFakeSilo.Json(Pending));
        await approval;
        await vm.ApplyAsync(row, AdminRequestAction.Approve);
        Assert.Single(_silo.To(ActionPath + "approve"));
        Assert.Empty(_silo.To(ActionPath + "decline"));
    }

    [Fact]
    public async Task IneligibleActionAndMalformedIdNeverReachTheServer()
    {
        _silo.Map(Root, Page(Pending.Replace("r-1", "..", StringComparison.Ordinal)));
        var vm = await OpenAsync();
        Assert.Empty(vm.Rows);
        _silo.Map(Root, Page(Pending));
        await vm.RefreshAsync();
        await vm.ApplyAsync(Assert.Single(vm.Rows), AdminRequestAction.Retry);
        Assert.DoesNotContain(_silo.Requests, r => r.Method != HttpMethod.Get);
    }

    [Theory]
    [InlineData(409)]
    [InlineData(404)]
    [InlineData(503)]
    public async Task AnotherDecisionOrUncertainOutcomeRefreshesInsteadOfReplayingTheWrite(int status)
    {
        var vm = await OpenAsync();
        var row = Assert.Single(vm.Rows);
        _silo.Map(ActionPath + "approve", _ => BrowseFakeSilo.Problem(status, "conflict"));
        _silo.Map(Root, Empty);
        await vm.ApplyAsync(row, AdminRequestAction.Approve);
        Assert.Empty(vm.Rows);
        Assert.True(vm.NoticeIsError);
        Assert.NotEmpty(vm.Notice);
        Assert.Single(_silo.To(ActionPath + "approve"));
        Assert.Equal(2, _silo.To(Root).Count);
    }

    [Fact]
    public async Task FailedReloadAfterAWriteNeverLeavesAStaleAction()
    {
        var vm = await OpenAsync();
        _silo.Map(ActionPath + "decline", Pending);
        _silo.Map(Root, _ => BrowseFakeSilo.Problem(503, "internal"));
        var row = Assert.Single(vm.Rows);
        await vm.ApplyAsync(row, AdminRequestAction.Decline, "  ");
        Assert.Equal("{}", Assert.Single(_silo.To(ActionPath + "decline")).Body);
        Assert.True(vm.HasError);
        Assert.Empty(vm.Rows);
        Assert.False(vm.CanAct);
    }

    [Fact]
    public async Task ASecondSearchRestartsTheDelayAndLeavingCancelsIt()
    {
        var vm = await OpenAsync();
        var first = vm.FilterAsync("H", null, null, debounce: true);
        _clock.Advance(TimeSpan.FromMilliseconds(290));
        var last = vm.FilterAsync("Heat", null, null, debounce: true);
        _clock.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Single(_silo.To(Root));
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await Task.WhenAll(first, last).WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal([null, "Heat"], _silo.To(Root).Select(r => r.Query("q")));

        var leaving = vm.FilterAsync("Next", null, null, debounce: true);
        vm.Deactivate();
        _clock.Advance(TimeSpan.FromSeconds(1));
        await leaving.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, _silo.To(Root).Count);
        Assert.Empty(vm.Rows);
    }

    [Fact]
    public async Task AFilterCannotBypassAnInFlightPermissionCheck()
    {
        var vm = await OpenAsync();
        var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Access, (_, _) => pending.Task);
        var refresh = vm.RefreshAsync();
        Assert.False(vm.CanFilter);
        await vm.FilterAsync("Another", null, null);
        pending.SetResult(BrowseFakeSilo.Json("""{"available":true,"allowed":false,"state":"denied"}"""));
        await refresh;

        Assert.Single(_silo.To(Root));
        Assert.Empty(vm.Rows);
        Assert.False(vm.CanAct);
        Assert.False(vm.IsAvailable);
    }

    [Fact]
    public async Task RequestHistoryUsesTheSameActorAndShowsTheReason()
    {
        var vm = await OpenAsync();
        _silo.Map(ActionPath + "events", """
            {"items":[{"type":"outcome_declined","actor_username":"Alex","message":"Already here","created_at":"2026-03-26T14:37:42Z"}]}
            """);
        var history = await vm.EventsAsync(Assert.Single(vm.Rows));
        var item = Assert.Single(history!);
        Assert.Contains("Alex", item.Title, StringComparison.Ordinal);
        Assert.Equal("Already here", item.Message);
        Assert.NotEmpty(item.When);
        var call = Assert.Single(_silo.To(ActionPath + "events"));
        Assert.Equal(("1", "7"), (call.AsAccount, call.AsProfile));
    }

    [Fact]
    public async Task AnInvalidContinuationRestartsTheFilteredListingOnlyOnce()
    {
        var vm = await OpenAsync();
        _silo.Map(Root, FirstPage);
        await vm.FilterAsync("Heat", "movie", "3");
        int calls = 0;
        _silo.Map(Root, _ => ++calls == 1 ? BrowseFakeSilo.Problem(400, "invalid_cursor") : BrowseFakeSilo.Json(Empty));
        await vm.MoreAsync();
        Assert.Equal(2, calls);
        Assert.Empty(vm.Rows);
        Assert.False(vm.HasMore);
        Assert.False(vm.HasError);
        var last = _silo.To(Root)[^1];
        Assert.Null(last.Query("cursor"));
        Assert.Equal(("Heat", "movie", "3"), (last.Query("q"), last.Query("media_type"), last.Query("requested_by_user_id")));
    }

    [Fact]
    public async Task OlderSearchReplyIsDiscardedWhenTheViewChanges()
    {
        var vm = await OpenAsync();
        var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Root, (_, _) => pending.Task);
        var search = vm.FilterAsync("  123 & 4  ", "series", "3");
        Assert.False(vm.CanAct);
        _silo.Map(Root, Empty);
        await vm.SelectAsync(AdminRequestView.Done);
        pending.SetResult(BrowseFakeSilo.Json(Page(Pending)));
        await search;
        Assert.Empty(vm.Rows);
        var request = _silo.To(Root)[^1];
        Assert.Equal(("done", "123 & 4", "series", "3"),
            (request.Query("view"), request.Query("q"), request.Query("media_type"), request.Query("requested_by_user_id")));
    }

    [Fact]
    public async Task AFailedContinuationPreservesThePageAndARepeatedCursorStops()
    {
        _silo.Map(Root, FirstPage);
        var vm = await OpenAsync();
        _silo.Map(Root, _ => BrowseFakeSilo.Problem(500, "internal"));
        await vm.MoreAsync();
        Assert.True(vm.HasMore);
        Assert.Single(vm.Rows);
        _silo.Map(Root, """
            {"items":[{"id":"r-1","status":"pending","outcome":"active"},{"id":"r-2","status":"pending","outcome":"active"}],
             "page":{"has_more":true,"next_cursor":"a+b /"}}
            """);
        await vm.MoreAsync();
        Assert.Equal(["r-1", "r-2"], vm.Rows.Select(row => row.Id));
        Assert.False(vm.HasMore);
        Assert.Equal("a+b /", _silo.To(Root)[^1].Query("cursor"));
    }

    [Fact]
    public async Task NoCursorOnAClaimedContinuationFailsVisibly()
    {
        _silo.Map(Root, """{"items":[],"page":{"has_more":true}}""");
        var vm = await OpenAsync();
        Assert.True(vm.HasError);
        Assert.False(vm.HasMore);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    public async Task UnavailableOrRefusedCapabilitiesNeverLoadTheQueue(int status)
    {
        _silo.Map(Access, _ => BrowseFakeSilo.Problem(status, "access_denied"));
        var vm = await OpenAsync();
        Assert.False(vm.CanAct);
        Assert.False(vm.IsAvailable);
        Assert.Empty(_silo.To(Root));
    }

    [Fact]
    public async Task NonAdminNeverReadsOrActs()
    {
        _session.Account = BrowseFakeSilo.ReadySession().Account;
        var vm = await OpenAsync();
        Assert.Empty(_silo.Requests);
        Assert.False(vm.CanAct);
    }

    [Fact]
    public async Task MissingGrantNeverReadsQueuesOrActions()
    {
        _silo.Map(Access, """{"available":true,"state":"available","allowed":false}""");
        var vm = await OpenAsync();
        Assert.Empty(_silo.To(Root));
        Assert.False(vm.CanAct);
    }

    [Fact]
    public async Task RejectedActionClearsTheQueueAndItsNames()
    {
        _silo.Map(ActionPath + "approve", _ => BrowseFakeSilo.Problem(403, "permission_denied"));
        var vm = await OpenAsync();
        await vm.ApplyAsync(Assert.Single(vm.Rows), AdminRequestAction.Approve);
        Assert.Empty(vm.Rows);
        Assert.False(vm.CanAct);
        Assert.False(vm.IsAvailable);
    }

    [Fact]
    public async Task AChangeOfProfileStopsAnOldDecisionAndDiscardsHistory()
    {
        var history = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(ActionPath + "events", (_, _) => history.Task);
        var vm = await OpenAsync();
        var row = Assert.Single(vm.Rows);
        var pending = vm.EventsAsync(row);
        _session.ProfileId = "8";
        await vm.ApplyAsync(row, AdminRequestAction.Decline);
        history.SetResult(BrowseFakeSilo.Json("""{"items":[{"type":"created","actor_username":"Alex"}]}"""));
        Assert.Null(await pending);
        Assert.Empty(_silo.To(ActionPath + "decline"));
    }

    [Fact]
    public async Task AnOldDecisionCannotRefreshAnotherVisit()
    {
        var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(ActionPath + "approve", (_, _) => pending.Task);
        var vm = await OpenAsync();
        var approval = vm.ApplyAsync(Assert.Single(vm.Rows), AdminRequestAction.Approve);
        vm.Deactivate();
        _session.ProfileId = "8";
        _silo.Map(Root, Page(Failed));
        await vm.ActivateAsync();
        pending.SetResult(BrowseFakeSilo.Json(Pending));
        await approval;
        Assert.True(Assert.Single(vm.Rows).CanRetry);
        Assert.Empty(vm.Notice);
        Assert.Equal(2, _silo.To(Root).Count);
    }
}
