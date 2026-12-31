using System.Net.Http.Headers;
using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class AdminTasksTests
{
    private const string Root = "api/v2/admin/tasks";
    private const string Path = Root + "/scan_libraries";
    private const string Idle = """{"key":"scan_libraries","name":"Scan","category":"library","state":"idle","triggers":[]}""";
    private const string Schedule = """{"task_key":"scan_libraries","triggers":[{"type":"daily","time_of_day":"04:20"}]}""";
    private readonly BrowseFakeSilo _silo = new();
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();

    public AdminTasksTests()
    {
        _silo.Map(Root, $$"""{"items":[{{Idle}}]}""");
        _silo.Map(Path, Idle);
        _silo.Map(Path + "/history", """{"items":[]}""");
        _silo.Map(Path + "/triggers", _ => Revision("one"));
    }

    private static HttpResponseMessage Revision(string value)
    {
        var response = BrowseFakeSilo.Json(Schedule);
        response.Headers.ETag = new EntityTagHeaderValue($"\"{value}\"");
        return response;
    }

    [Theory]
    [InlineData("completed", false, false)]
    [InlineData("failed", true, false)]
    [InlineData("cancelled", false, true)]
    public void ARun_SaysHowItEnded(string status, bool failed, bool cancelled)
    {
        var row = new AdminTaskRow(new AdminTask
        {
            Key = "scan_libraries",
            State = "idle",
            LastExecution = new TaskExecution("1", "scan_libraries", null, null, 0, status, null, null, null, null),
        }, DateTimeOffset.UnixEpoch);

        Assert.Equal((failed, cancelled), (row.Failed, row.Cancelled));
    }

    private async Task<AdminTasksViewModel> OpenAsync()
    {
        var vm = new AdminTasksViewModel(_session, new AdminTasksApi(_silo.Http), new ManualTimeProvider());
        await vm.ActivateAsync();
        return vm;
    }

    [Fact]
    public async Task GroupsTheVisibleTasksInWebOrderAndKeepsOnDemandSeparate()
    {
        _silo.Map(Root, $$"""
            {"items":[{"key":"repair","state":"idle","category":"library","manual_only":true},
              {"key":"plugin:a:b","name":"My plugin","category":"system","state":"running","progress":99.99},
              {{Idle}}]}
            """);
        var vm = await OpenAsync();
        Assert.Equal(["scan_libraries", "plugin:a:b", "repair"], vm.Groups.SelectMany(g => g.Rows).Select(r => r.Key));
        var plugin = Assert.Single(vm.Groups[1].Rows);
        Assert.Equal("My plugin", plugin.Title);
        Assert.Contains("99.9%", plugin.ProgressText, StringComparison.Ordinal);
        Assert.Equal("", Assert.Single(_silo.Requests).Uri.Query);
    }

    [Fact]
    public async Task RunAndCancelAreBoundToTheAdministratorAndTheCurrentState()
    {
        _silo.Map(Path + "/run", Idle.Replace("idle", "running", StringComparison.Ordinal));
        _silo.Map(Path + "/cancel", Idle.Replace("idle", "cancelling", StringComparison.Ordinal));
        var vm = await OpenAsync();
        var row = Assert.Single(Assert.Single(vm.Groups).Rows);
        await vm.ChangeRunAsync(row);
        await vm.ChangeRunAsync(row);
        await vm.ChangeRunAsync(row);
        Assert.Equal(["run", "cancel"], _silo.Requests.Where(r => r.Method == HttpMethod.Post).Select(r => r.Uri.Segments.Last()));
        Assert.All(_silo.Requests, r => Assert.Equal(("1", "7"), (r.AsAccount, r.AsProfile)));
    }

    [Fact]
    public async Task SigningOutStopsActionsEvenBeforeThePageCloses()
    {
        var vm = await OpenAsync();
        _session.Account = null;
        await vm.ChangeRunAsync(vm.Groups[0].Rows[0]);
        Assert.Single(_silo.Requests);
    }

    [Fact]
    public async Task SwitchingOnlyTheProfileStopsActionsOnAPreviouslyLoadedTask()
    {
        var vm = await OpenAsync();
        var row = Assert.Single(Assert.Single(vm.Groups).Rows);
        var admin = _session.Account;
        Assert.NotNull(admin);
        Assert.Equal("7", _session.ProfileId);

        _session.ProfileId = "8";
        await vm.ChangeRunAsync(row);

        Assert.Same(admin, _session.Account);
        Assert.Equal(HttpMethod.Get, Assert.Single(_silo.Requests).Method);
    }

    [Fact]
    public async Task AStaleScheduleKeepsTheDraftUntilTheNewVersionHasBeenSeenAndAccepted()
    {
        var vm = await OpenAsync();
        await vm.ShowAsync(vm.Groups[0].Rows[0]);
        await vm.EditAsync();
        Assert.Equal("04:20", Assert.Single(vm.Draft).TimeOfDay);
        var versions = new List<string>();
        _silo.Map(Path + "/triggers", request =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Revision("two");
            }
            versions.Add(request.Headers.IfMatch.ToString());
            return versions.Count == 1 ? BrowseFakeSilo.Problem(412, "stale") : BrowseFakeSilo.Json(Schedule);
        });
        var draft = new TaskTrigger("weekly", DayOfWeek: 0, TimeOfDay: "08:45");
        await vm.SaveAsync([draft]);
        Assert.True(vm.NeedsReview);
        Assert.Equal(draft, Assert.Single(vm.Draft));
        await vm.SaveAsync([draft]);
        await vm.ReviewAsync();
        await vm.SaveAsync([draft]);
        Assert.Single(versions);
        vm.AcceptRevision();
        await vm.SaveAsync([draft]);
        Assert.Equal(["\"one\"", "\"two\""], versions);
        using var json = JsonDocument.Parse(_silo.Requests.Last(r => r.Method == HttpMethod.Put).Body!);
        var trigger = json.RootElement.GetProperty("triggers")[0];
        Assert.Equal(0, trigger.GetProperty("day_of_week").GetInt32());
        Assert.False(trigger.TryGetProperty("interval_ms", out _));
        Assert.False(vm.Editing);
    }

    [Fact]
    public async Task AManualTaskCannotOpenTheScheduleEditor()
    {
        _silo.Map(Path, """{"key":"scan_libraries","state":"idle","manual_only":true}""");
        var vm = await OpenAsync();
        await vm.ShowAsync(vm.Groups[0].Rows[0]);
        await vm.EditAsync();
        Assert.Empty(_silo.To(Path + "/triggers"));
    }

    [Fact]
    public async Task HistoryPagesCarryTheOpaqueCursorAndDoNotRepeatTheSameExecution()
    {
        _silo.Map(Path + "/history", r => BrowseFakeSilo.Json(r.RequestUri!.Query.Contains("cursor", StringComparison.Ordinal)
            ? """{"items":[{"id":"1"},{"id":"2"}],"page":{"has_more":false}}"""
            : """{"items":[{"id":"1"}],"page":{"has_more":true,"next_cursor":"a&b /+"}}"""));
        var vm = await OpenAsync();
        await vm.ShowAsync(vm.Groups[0].Rows[0]);
        Assert.True(vm.HasOlder);
        await vm.OlderAsync();
        Assert.Equal("a&b /+", _silo.To(Path + "/history").Last().Query("cursor"));
        Assert.Equal(["1", "2"], vm.History.Select(entry => entry.Id));
        Assert.False(vm.HasOlder);
    }

    [Theory]
    [InlineData("weekly", 0, "00:00", true)]
    [InlineData("weekly", 6, "23:59", true)]
    [InlineData("weekly", 7, "14:11", false)]
    [InlineData("daily", null, "24:00", false)]
    [InlineData("startup", null, null, true)]
    [InlineData("invalid", null, null, false)]
    public void ValidatesWeekdayAndTimeWithoutConvertingTheServersClock(string type, int? day, string? time, bool valid) =>
        Assert.Equal(valid, new TaskTrigger(type, DayOfWeek: day, TimeOfDay: time).Valid);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(9223372036854, true)]
    [InlineData(9223372036855, false)]
    public void RespectsIntervalBounds(long milliseconds, bool valid) =>
        Assert.Equal(valid, new TaskTrigger("interval", milliseconds).Valid);

    [Fact]
    public async Task ARunWithAnUnknownOutcomeIsNeverReplayed()
    {
        _silo.Map(Path + "/run", request =>
        {
            Assert.True(request.Options.TryGetValue(SiloRequestOptions.SingleAttempt, out bool once) && once);
            return BrowseFakeSilo.Problem(503, "busy");
        });
        var vm = await OpenAsync();
        await vm.ChangeRunAsync(vm.Groups[0].Rows[0]);
        Assert.Single(_silo.To(Path + "/run"));
        Assert.True(vm.IsError);
    }

    [Fact]
    public async Task WeakETagsCannotAuthorizeAChange()
    {
        _silo.Map(Path + "/triggers", _ =>
        {
            var response = Revision("one");
            response.Headers.ETag = new EntityTagHeaderValue("\"one\"", isWeak: true);
            return response;
        });
        var vm = await OpenAsync();
        await vm.ShowAsync(vm.Groups[0].Rows[0]);
        await vm.EditAsync();
        Assert.True(vm.IsError);
        Assert.False(vm.Editing);
    }

    [Fact]
    public void AnOmittedWeekdayIsSundayAndTheIntervalIncludesItsCount()
    {
        Assert.Contains("Sunday", TaskWords.Schedule([new TaskTrigger("weekly", TimeOfDay: "08:00")]), StringComparison.Ordinal);
        Assert.Contains("2", TaskWords.Schedule([new TaskTrigger("interval", 7_200_000)]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task LeavingWhileReadingCannotRepopulateTheList()
    {
        var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Root, (_, _) => pending.Task);
        var vm = new AdminTasksViewModel(_session, new AdminTasksApi(_silo.Http), new ManualTimeProvider());
        var load = vm.ActivateAsync();
        vm.Deactivate();
        pending.SetResult(BrowseFakeSilo.Json($$"""{"items":[{{Idle}}]}"""));
        await load;
        Assert.Empty(vm.Groups);
        Assert.False(vm.Busy);
    }

    [Theory]
    [InlineData("3000000000000", 3_600_000, null)]
    [InlineData("0.0001", 1000, null)]
    [InlineData("0.001", 1000, 1L)]
    [InlineData("9223372036.854", 1000, TaskTrigger.Maximum)]
    [InlineData("9223372036.855", 1000, null)]
    public void IntervalConversionChecksMillisecondsBeforeCasting(string text, int unit, long? expected) =>
        Assert.Equal(expected, TaskWords.Milliseconds(text, unit));

    [Fact]
    public async Task HistoryIsRetriedOnTheNextTickAfterAReadFailure()
    {
        _silo.Map(Path + "/history", _ => BrowseFakeSilo.Problem(503, "busy"));
        var vm = await OpenAsync();
        await vm.ShowAsync(vm.Groups[0].Rows[0]);
        Assert.True(vm.IsError);
        _silo.Map(Path + "/history", """{"items":[{"id":"done"}]}""");
        await vm.RefreshAsync(automatic: true);
        Assert.Equal("done", Assert.Single(vm.History).Id);
        Assert.False(vm.IsError);
        await vm.RefreshAsync(automatic: true);
        Assert.Equal(2, _silo.To(Path + "/history").Count);
    }

    [Fact]
    public async Task ARefreshDisablesRunUntilItKnowsTheLatestState()
    {
        var vm = await OpenAsync();
        var row = vm.Groups[0].Rows[0];
        var waiting = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Root, (_, _) => waiting.Task);
        var refresh = vm.RefreshAsync(automatic: true);
        Assert.False(row.CanRunOrStop);
        waiting.SetResult(BrowseFakeSilo.Json($$"""{"items":[{{Idle}}]}"""));
        await refresh;
        Assert.True(row.CanRunOrStop);
        Assert.Same(row, vm.Groups[0].Rows[0]);
    }
}
