using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class AdminDownloadsTests
{
    private const string Root = "api/v2/admin/downloads/";
    private const string Storage = Root + "storage";
    private const string Files = Storage + "/files";
    private const string Queue = Root + "preparations";
    private const string Devices = Root + "devices";
    private const string Entries = Root + "entries";
    private const string Revoke = Root + "revoke";
    private const string History = Storage + "/events";
    private const string Nodes = "api/v2/admin/nodes";
    private const string Device = """
        {"user_id":"32","profile_id":"7","device_id":"shared & tablet","device_name":"Shared","copies":2,"monitors":1,"bytes_on_device":300}
        """;
    private readonly BrowseFakeSilo _server = new();
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();

    public AdminDownloadsTests()
    {
        _server.Map(Storage, """
            {"locations":[{"key":"node:42","kind":"node","node_id":"42","online":true,"enabled":true,"name":"Node",
             "usage":{"bytes":700,"partial_bytes":200,"other_bytes":100,"fs_total_bytes":2000,"fs_used_bytes":1800},
             "in_use_bytes":1200,"cached_bytes":600,"untracked_bytes":100,"untracked_files":1,"stale_waiting_bytes":90}],
             "stale_device_days":14,"disk_ceiling_percent":95}
            """);
        _server.Map(Queue, """
            {"counts":{"running":1,"queued":200,"paused":1,"failed_recent":8},"items":[
             {"id":"1","media_title":"A","state":"running","log_session_id":"p+1","progress":{"encoded_seconds":5,"duration_seconds":100,"speed":2.3}},
             {"id":"2","media_title":"B","state":"paused"},{"id":"3","media_title":"C","state":"failed"}]}
            """);
        _server.Map(Files, """
            {"items":[{"id":"a","state":"cached","bytes":10},{"id":"b","state":"in_use","bytes":90},{"id":"c","state":"expired","bytes":20}],
             "page":{"has_more":false}}
            """);
        _server.Map(Devices, $$$"""{"items":[{{{Device}}}],"page":{"has_more":false}}""");
        _server.Map(Entries, """
            {"items":[{"id":"a","user_id":"32","profile_id":"7","device_id":"shared & tablet","status":"finished","file_size":300},
             {"id":"b","user_id":"32","profile_id":"7","device_id":"shared & tablet","status":"revoked"}],"page":{"has_more":false}}
            """);
        _server.Map(History, """{"items":[],"page":{"has_more":false}}""");
    }

    private async Task<AdminDownloadsViewModel> OpenAsync(string tab = "storage")
    {
        var vm = new AdminDownloadsViewModel(_session, new ImmediateDispatcher(), new AdminDownloadsApi(_server.Http));
        await vm.ActivateAsync();
        if (tab != "storage")
        {
            await vm.OpenAsync(new DownloadQuery(tab));
        }
        return vm;
    }

    private static void Once(HttpRequestMessage request) =>
        Assert.True(request.Options.TryGetValue(SiloRequestOptions.SingleAttempt, out bool once) && once);

    [Fact]
    public async Task OpenReadsStorageAndTheActiveCountBeyondTheReturnedRows()
    {
        var vm = await OpenAsync();
        Assert.Equal("storage", vm.Query.Tab);
        Assert.Equal(201, vm.Jobs.Counts.Active);
        Assert.Equal("200", Assert.Single(_server.To(Queue)).Query("limit"));
        Assert.All(_server.Requests, r => Assert.Equal(("1", "7"), (r.AsAccount, r.AsProfile)));
        var location = Assert.Single(vm.Storage!.Locations);
        var parts = DownloadStorageText.Meter(location);
        Assert.Equal([600L, 300L, 100L, 800L, 200L], parts.Select(p => p.Bytes));
        Assert.Equal(1.0, parts.Sum(p => p.Fraction), 5);
        Assert.Contains(DownloadStorageText.Warnings(vm.Storage), w => w.Action == "devices");
    }

    [Fact]
    public void MissingOrZeroDiskMeasurementsNeverDrawAFilledBar()
    {
        Assert.Empty(DownloadStorageText.Meter(new StorageLocation()));
        Assert.Empty(DownloadStorageText.Meter(new StorageLocation { Usage = new DiskReading() }));
    }

    [Fact]
    public async Task PreparedFilePagingRoundTripsTheLocationSearchAndCursorThenResetsOnFilter()
    {
        _server.Map(Files, """{"items":[{"id":"a","state":"cached"}],"page":{"has_more":true,"next_cursor":"a+b & /"}}""");
        var vm = await OpenAsync();
        await vm.OpenAsync(new DownloadQuery("files", Search: "music & TV", Location: "node:42", Kind: "cached", Format: "remux", Sort: "created"));
        Assert.True(vm.HasMore);
        _server.Map(Files, """{"items":[{"id":"b","state":"cached"}],"page":{"has_more":false}}""");
        await vm.MoreAsync();
        Assert.Equal(2, vm.Files.Count);
        var next = _server.To(Files).Last();
        Assert.Equal(("a+b & /", "music & TV", "node:42", "cached", "remux", "created", "50"),
            (next.Query("cursor"), next.Query("q"), next.Query("location"), next.Query("state"), next.Query("format"), next.Query("sort"), next.Query("limit")));
        vm.Select("a", true);
        await vm.OpenAsync(new DownloadQuery("files", Kind: "in_use"));
        Assert.Null(_server.To(Files).Last().Query("cursor"));
        Assert.Empty(vm.Chosen);
        Assert.Single(vm.Files);
    }

    [Fact]
    public async Task RepeatingCursorFailsWithoutLosingTheFirstPage()
    {
        _server.Map(History, """{"items":[{"id":"1","reason":"budget"}],"page":{"has_more":true,"next_cursor":"again"}}""");
        var vm = await OpenAsync();
        await vm.OpenAsync(new DownloadQuery("history", Kind: "budget", Days: 7));
        await vm.MoreAsync();
        Assert.True(vm.IsError);
        Assert.Single(vm.History);
        Assert.Equal("7", _server.To(History).Last().Query("days"));
        Assert.Equal("budget", _server.To(History).Last().Query("reason"));
    }

    [Fact]
    public async Task CachedOnlyDeleteDoesNotSendInUseOrExpiredFileIds()
    {
        var vm = await OpenAsync("files");
        _server.Map(Files + "/delete", r =>
        {
            Once(r);
            return BrowseFakeSilo.Json("""{"results":[{"id":"a","outcome":"deleted","bytes":10}]}""");
        });
        vm.SelectAll(true);
        Assert.Equal(2, vm.Chosen.Count);
        await vm.DeleteFilesAsync(vm.SelectedFiles, includeInUse: false);
        var post = Assert.Single(_server.To(Files + "/delete"));
        using var body = JsonDocument.Parse(post.Body!);
        Assert.Equal("""["a"]""", body.RootElement.GetProperty("ids").GetRawText());
        Assert.False(body.RootElement.GetProperty("include_in_use").GetBoolean());
        Assert.Empty(vm.Chosen);
        Assert.Equal(2, _server.To(Files).Count);
    }

    [Fact]
    public async Task ASelectionFromAnotherTabCannotBeDeleted()
    {
        var vm = await OpenAsync("files");
        vm.SelectAll(true);
        var stale = vm.SelectedFiles;
        await vm.OpenAsync(new DownloadQuery("history"));
        await vm.DeleteFilesAsync(stale, includeInUse: true);
        Assert.Empty(_server.To(Files + "/delete"));
    }

    [Fact]
    public async Task OnlyEligibleJobsReceiveAnAction()
    {
        var vm = await OpenAsync("preparation");
        _server.Map(Queue + "/pause", req =>
        {
            Once(req);
            return BrowseFakeSilo.Json("""{"results":[{"id":"1","outcome":"applied"}]}""");
        });
        Assert.Equal(5, DownloadPreparationText.Percent(vm.Jobs.Items[0]));
        await vm.ActionAsync("pause", vm.Jobs.Items);
        using var body = JsonDocument.Parse(Assert.Single(_server.To(Queue + "/pause")).Body!);
        Assert.Equal("""["1"]""", body.RootElement.GetProperty("ids").GetRawText());
        Assert.False(vm.IsError);
    }

    [Fact]
    public async Task DeviceEntriesAndRevocationUseTheFullSharedDeviceIdentity()
    {
        var vm = await OpenAsync("devices");
        var row = Assert.Single(vm.Devices);
        await vm.ExpandAsync(row);
        var get = Assert.Single(_server.To(Entries));
        Assert.Equal(("32", "7", "shared & tablet"), (get.Query("user_id"), get.Query("profile_id"), get.Query("device_id")));
        _server.Map(Revoke, r =>
        {
            Once(r);
            return BrowseFakeSilo.Json("""{"revoked":2,"paused_monitors":1,"bytes":300,"download_ids":["a","c"]}""");
        });
        await vm.RevokeDeviceAsync(row, pauseMonitors: true, "retrieved");
        using var doc = JsonDocument.Parse(Assert.Single(_server.To(Revoke)).Body!);
        var json = doc.RootElement;
        Assert.False(json.TryGetProperty("ids", out _));
        Assert.Equal("32", json.GetProperty("user_id").GetString());
        Assert.Equal("7", json.GetProperty("profile_id").GetString());
        Assert.Equal("shared & tablet", json.GetProperty("device_id").GetString());
        Assert.True(json.GetProperty("pause_monitors").GetBoolean());
        Assert.Equal("retrieved", json.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task AnEntryActionCannotBecomeADeviceWideRevocation()
    {
        var vm = await OpenAsync("devices");
        await vm.ExpandAsync(Assert.Single(vm.Devices));
        _server.Map(Revoke, """{"revoked":1,"paused_monitors":0,"bytes":300,"download_ids":["a"]}""");
        await vm.RevokeEntriesAsync(vm.Entries, "");
        using var doc = JsonDocument.Parse(Assert.Single(_server.To(Revoke)).Body!);
        Assert.Equal("""["a"]""", doc.RootElement.GetProperty("ids").GetRawText());
        Assert.False(doc.RootElement.TryGetProperty("device_id", out _));
        Assert.False(doc.RootElement.TryGetProperty("pause_monitors", out _));
    }

    [Fact]
    public async Task ClearingTheSessionInvalidatesAnOpenCleanup()
    {
        var vm = await OpenAsync();
        var location = Assert.Single(vm.Storage!.Locations);
        _session.Account = null;
        await vm.CleanAsync(location, untracked: true);
        Assert.False(vm.Active);
        Assert.Null(vm.Storage);
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }

    [Fact]
    public async Task NodeStorageEditsUseTheConfigValidatorAndOnlyChangeTheSpecifiedOverride()
    {
        var vm = await OpenAsync();
        _server.Map(Nodes, """
            {"items":[{"id":"42","config_etag":"\"v5\"","download_artifact_dir_override":"/keep","download_artifact_max_bytes_override":1500000000}],
            "page":{"has_more":false}}
            """);
        _server.Map(Nodes + "/42", request =>
        {
            Once(request);
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("\"v5\"", request.Headers.IfMatch.Single().Tag);
            var response = BrowseFakeSilo.Json("""{"id":"42","config_etag":"\"v6\""}""");
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"v6\"");
            return response;
        });
        await vm.EditAsync(Assert.Single(vm.Storage!.Locations));
        Assert.NotNull(vm.Editing);
        await vm.SaveNodeAsync(vm.Editing!, "/keep", null);
        using var doc = JsonDocument.Parse(Assert.Single(_server.To(Nodes + "/42")).Body!);
        Assert.False(doc.RootElement.TryGetProperty("download_artifact_dir_override", out _));
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("download_artifact_max_bytes_override").ValueKind);
    }

    [Theory]
    [InlineData(1.5, 1500000000L)]
    [InlineData(0.00001, 10000L)]
    public void NodeBudgetsAreDecimalGigabytes(double number, long expected)
    {
        Assert.True(DownloadStorageText.TryBudget(number, out long actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.MaxValue)]
    public void ACustomBudgetMustBePositiveAndRepresentable(double input) =>
        Assert.False(DownloadStorageText.TryBudget(input, out _));

    [Fact]
    public async Task SharedDeviceRejectsAnEntryFromAnotherProfile()
    {
        var vm = await OpenAsync("devices");
        _server.Map(Entries, """
            {"items":[{"id":"a","user_id":"32","profile_id":"8","device_id":"shared & tablet","status":"completed"}],
             "page":{"has_more":false}}
            """);
        await vm.ExpandAsync(Assert.Single(vm.Devices));
        Assert.Null(vm.Expanded);
        Assert.True(vm.IsError);
        Assert.Empty(vm.Entries);
        await vm.RevokeEntriesAsync(vm.Entries, "");
        Assert.Empty(_server.To(Revoke));
    }

    [Fact]
    public async Task OneSelectionSpanningPagesCanOnlyRevokeTheCheckedCopyIds()
    {
        var vm = await OpenAsync("devices");
        _server.Map(Entries, """
            {"items":[{"id":"a","user_id":"32","profile_id":"7","device_id":"shared & tablet","status":"completed"}],
             "page":{"has_more":true,"next_cursor":"c?or+"}}
            """);
        await vm.ExpandAsync(Assert.Single(vm.Devices));
        vm.Select("a", true);
        _server.Map(Entries, """
            {"items":[{"id":"c","user_id":"32","profile_id":"7","device_id":"shared & tablet","status":"completed"}],
             "page":{"has_more":false}}
            """);
        await vm.MoreEntriesAsync();
        Assert.Equal("c?or+", _server.To(Entries).Last().Query("cursor"));
        Assert.Equal("a", Assert.Single(vm.SelectedEntries).Id);
        Assert.False(vm.HasMoreEntries);
        _server.Map(Revoke, """{"revoked":1,"download_ids":["a"]}""");
        await vm.RevokeEntriesAsync(vm.SelectedEntries, "");
        using var json = JsonDocument.Parse(Assert.Single(_server.To(Revoke)).Body!);
        Assert.Equal("""["a"]""", json.RootElement.GetProperty("ids").GetRawText());
    }

    [Fact]
    public async Task MismatchedDeleteResultsCauseAnErrorAndInvalidateSelection()
    {
        var vm = await OpenAsync("files");
        _server.Map(Files + "/delete", """{"results":[{"id":"wrong","outcome":"deleted"}]}""");
        vm.SelectAll(true);
        await vm.DeleteFilesAsync(vm.SelectedFiles, false);
        Assert.True(vm.IsError);
        Assert.Empty(vm.Chosen);
        Assert.Equal(2, _server.To(Files).Count());
    }

    [Fact]
    public async Task ProgressForAnotherAttemptAndOutOfOrderEventsCannotReplaceAReading()
    {
        var vm = await OpenAsync("preparation");
        var job = vm.Jobs.Items[0];
        AdminDownloadPreparationList Update(int second, DateTimeOffset? start = null) => new()
        {
            Items = [job with
            {
                StartedAt = start,
                Progress = new(second, 100, 2) { UpdatedAt = DateTimeOffset.UnixEpoch.AddSeconds(second) },
            }],
        };
        Assert.True(vm.ApplyProgress(Update(70)));
        Assert.False(vm.ApplyProgress(Update(10)));
        Assert.False(vm.ApplyProgress(Update(90, DateTimeOffset.UnixEpoch)));
        Assert.Equal(70, DownloadPreparationText.Percent(vm.Jobs.Items[0]));
    }

    [Fact]
    public async Task FfmpegReadsOnlyTheRequestedSessionAndReversesServerOrder()
    {
        const string logs = "api/v2/admin/logs/app";
        var vm = await OpenAsync("preparation");
        _server.Map(logs, """
            {"items":[{"message":"event","attrs":{"ffmpeg_event":"finished"}},{"attrs":{"ffmpeg_line":"start"}}]}
            """);
        await vm.LogsAsync(vm.Jobs.Items[0]);
        var read = Assert.Single(_server.To(logs));
        Assert.Equal(("p+1", "ffmpeg", "12"), (read.Query("playback_session_id"), read.Query("component"), read.Query("limit")));
        Assert.Equal(["start", "finished"], vm.LogLines);
    }

    [Fact]
    public async Task CachedAndInUseSelectionIsEmittedOnlyWithExplicitConsent()
    {
        var vm = await OpenAsync("files");
        _server.Map(Files + "/delete", """
            {"results":[{"id":"a","outcome":"deleted","bytes":10},{"id":"b","outcome":"requeued","bytes":90}]}
            """);
        vm.SelectAll(true);
        await vm.DeleteFilesAsync(vm.SelectedFiles, true);
        using var json = JsonDocument.Parse(Assert.Single(_server.To(Files + "/delete")).Body!);
        Assert.True(json.RootElement.GetProperty("include_in_use").GetBoolean());
        Assert.Equal("""["a","b"]""", json.RootElement.GetProperty("ids").GetRawText());
        Assert.False(vm.IsError);
    }

    [Fact]
    public async Task AnOfflineNodeHasNoCleanupOrUntrackedDeleteAction()
    {
        _server.Map(Storage, """
            {"locations":[{"key":"node:42","kind":"node","node_id":"42","online":false,"untracked_files":9}]}
            """);
        var vm = await OpenAsync();
        var row = Assert.Single(vm.Storage!.Locations);
        await vm.CleanAsync(row, true);
        await vm.CleanAsync(row, false);
        Assert.DoesNotContain(_server.Requests, r => r.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task WeakConfigurationValidatorsCannotAuthorizeNodeUpdates()
    {
        var vm = await OpenAsync();
        _server.Map(Nodes, """
            {"items":[{"id":"42","config_etag":"W/\"v6\""}],"page":{"has_more":false}}
            """);
        await vm.EditAsync(Assert.Single(vm.Storage!.Locations));
        Assert.Null(vm.Editing);
        Assert.True(vm.IsError);
    }

    [Fact]
    public void OnDiskRequiresACompleteFreshMeasurement()
    {
        var row = new StorageLocation { CachedBytes = 120, Usage = new DiskReading { Bytes = 100, PartialBytes = 5, OtherBytes = 2 } };
        Assert.Null(DownloadStorageText.MeasuredTotal([]));
        Assert.Null(DownloadStorageText.MeasuredTotal([row, row with { Usage = null }]));
        Assert.Null(DownloadStorageText.MeasuredTotal([row with { Usage = row.Usage with { Stale = true } }]));
        Assert.Null(DownloadStorageText.MeasuredTotal([row with { Usage = row.Usage with { Error = "offline" } }]));
        Assert.Equal(214m, DownloadStorageText.MeasuredTotal([row, row]));
        Assert.Equal(0m, DownloadStorageText.MeasuredTotal([row with { Usage = new DiskReading() }]));
    }

    [Fact]
    public async Task ExplicitRefreshUsesTheUncommittedSearchAndKeepsOtherFilters()
    {
        var vm = await OpenAsync();
        await vm.OpenAsync(new("files", Search: "old", Kind: "cached"));
        await vm.RefreshSearchAsync("  D & E  ");
        Assert.Equal("D & E", vm.Query.Search);
        var request = _server.To(Files).Last();
        Assert.Equal(("D & E", "cached"), (request.Query("q"), request.Query("state")));
        Assert.Null(request.Query("cursor"));
    }

    [Fact]
    public async Task LostDeleteResponseDropsSelectionAndReadsTheServerAgain()
    {
        var vm = await OpenAsync("files");
        vm.SelectAll(true);
        _server.Map(Files + "/delete", _ => throw new IOException("lost response"));
        _server.Map(Files, """{"items":[],"page":{"has_more":false}}""");
        await vm.DeleteFilesAsync(vm.SelectedFiles, false);
        Assert.True(vm.IsError);
        Assert.Empty(vm.Chosen);
        Assert.Empty(vm.Files);
        Assert.Single(_server.To(Files + "/delete"));
        Assert.Equal(2, _server.To(Files).Count);
    }

    [Fact]
    public async Task ProgressKeepsTheConfirmedAttemptAndItsLogsAddressable()
    {
        const string logs = "api/v2/admin/logs/app";
        _server.Map(logs, """{"items":[{"message":"same attempt"}]}""");
        _server.Map(Queue + "/cancel", """{"results":[{"id":"1","outcome":"applied"}]}""");
        var vm = await OpenAsync("preparation");
        var row = vm.Jobs.Items[0];
        Assert.True(vm.ApplyProgress(new() { Items = [row with
        {
            Progress = new(23, 100, 2) { UpdatedAt = DateTimeOffset.UnixEpoch },
        }] }));
        Assert.NotSame(row, vm.Resolve(row));
        Assert.Same(vm.Jobs.Items[0], vm.Resolve(row));
        await vm.LogsAsync(row);
        Assert.Equal("same attempt", Assert.Single(vm.LogLines));
        await vm.ActionAsync("cancel", [row]);
        Assert.Single(_server.To(Queue + "/cancel"));
    }

    [Fact]
    public async Task AnotherAttemptOrVisitCannotReuseAConfirmation()
    {
        var vm = await OpenAsync("preparation");
        var first = vm.Jobs.Items[0];
        _server.Map(Queue, """{"items":[{"id":"1","state":"running","started_at":"2026-04-01T12:00:00Z"}],"counts":{}}""");
        await vm.RefreshQueueAsync();
        Assert.Null(vm.Resolve(first));
        await vm.ActionAsync("cancel", [first]);
        var latest = Assert.Single(vm.Jobs.Items);
        await vm.ActivateAsync();
        await vm.OpenAsync(new("preparation"));
        Assert.Single(vm.Jobs.Items);
        Assert.Null(vm.Resolve(latest));
        await vm.ActionAsync("cancel", [latest]);
        Assert.Empty(_server.To(Queue + "/cancel"));
    }

    [Fact]
    public async Task ForbiddenQueueDoesNotLeaveSensitiveStorageInThePage()
    {
        _server.Map(Queue, _ => BrowseFakeSilo.Problem(403, "forbidden"));
        var vm = await OpenAsync();
        Assert.False(vm.Active);
        Assert.Null(vm.Storage);
        Assert.True(vm.IsError);
        Assert.Empty(vm.Jobs.Items);
    }
}
