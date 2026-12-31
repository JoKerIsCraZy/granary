using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Realtime;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class AdminLogsTests
{
    private const string Root = "api/v2/admin/logs";
    private const string Ticket = "abcdefghijklmnopqrstuvwxyz0123456789abcdefg";
    private const string Snapshot = """
        {"type":"snapshot","entries":[{"id":1,"user_id":2,"level":"info","component":"ffmpeg","message":"hello","playback_session_id":"ab",
          "attrs":{"duration_ms":12,"status":200,"path":"/a"}}]}
        """;
    private readonly BrowseFakeSilo _silo = new();
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();
    private readonly ManualTimeProvider _time = new();
    private readonly List<FakeRealtimeSocket> _sockets = [];

    public AdminLogsTests()
    {
        _silo.Map(Root + "/ws-ticket", r =>
        {
            Assert.True(r.Options.TryGetValue(SiloRequestOptions.SingleAttempt, out bool once) && once);
            return BrowseFakeSilo.Json($$"""{"ticket":"{{Ticket}}","protocol":"silo.admin-logs.v2","expires_in":30}""");
        });
        _silo.Map(Root + "/app", """{"items":[{"id":"3","message":"older"}],"page":{"has_more":true,"next_cursor":"a& +/"}}""");
        _silo.Map(Root + "/audit", """{"items":[],"page":{"has_more":false}}""");
    }

    private AdminLogsViewModel Create(string? session = null)
    {
        IRealtimeSocket Socket()
        {
            var socket = new FakeRealtimeSocket { Picks = AdminLogsApi.Protocol };
            _sockets.Add(socket);
            socket.Push(Snapshot);
            return socket;
        }
        return new AdminLogsViewModel(_session, new ImmediateDispatcher(), new AdminLogsApi(_silo.Http, Socket), _time)
        {
            InitialPlayback = session,
        };
    }

    [Fact]
    public async Task AScopedSingleUseTicketTravelsOnlyInTheSocketHandshake()
    {
        var vm = Create("ab");
        await vm.ActivateAsync();
        var sent = Assert.Single(_silo.Requests);
        Assert.Equal((HttpMethod.Post, "1", "7"), (sent.Method, sent.AsAccount, sent.AsProfile));
        var socket = Assert.Single(_sockets);
        Assert.Equal(["silo.admin-logs.v2", "silo.ticket." + Ticket], socket.Offered);
        Assert.StartsWith("wss://silo.test/media/api/v2/admin/logs/ws?", socket.Uri!.AbsoluteUri, StringComparison.Ordinal);
        Assert.DoesNotContain(Ticket, socket.Uri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("playback_session_id=ab", socket.Uri.Query, StringComparison.Ordinal);
        var row = Assert.Single(vm.Rows);
        Assert.Equal("1", row.Id);
        Assert.Equal("2", row.Entry.UserId);
        Assert.Equal("12 ms", row.Duration);
        Assert.Equal("200", row.Status);
        Assert.True(vm.LiveStream);
        vm.Deactivate();
        Assert.Empty(vm.Rows);
    }

    [Fact]
    public async Task AnUnexpectedProtocolOrMalformedCredentialNeverOpensASocket()
    {
        _silo.Map(Root + "/ws-ticket", """{"protocol":"other","ticket":"bad"}""");
        var vm = Create();
        await vm.ActivateAsync();
        Assert.True(vm.Disconnected);
        Assert.Empty(_sockets);
        Assert.Empty(vm.Rows);
        vm.Deactivate();
    }

    [Fact]
    public async Task HistoryOwnsItsCursorAndReturningToLiveUsesAnotherTicket()
    {
        var vm = Create();
        await vm.ActivateAsync();
        await vm.BrowseAsync();
        Assert.Equal("older", Assert.Single(vm.Rows).Message);
        Assert.True(vm.OlderAvailable);
        await vm.OlderAsync();
        Assert.Equal("a& +/", _silo.To(Root + "/app").Last().Query("cursor"));
        Assert.False(vm.OlderAvailable);
        Assert.True(vm.NewerAvailable);
        await vm.NewerAsync();
        Assert.Null(_silo.To(Root + "/app").Last().Query("cursor"));
        await vm.ReconnectAsync();
        Assert.Equal(2, _sockets.Count);
        Assert.False(vm.History);
        Assert.Equal("hello", Assert.Single(vm.Rows).Message);
        vm.Deactivate();
    }

    [Fact]
    public async Task ChangeToAuditSendsOnlyAuditFiltersAndStartsOnItsOwnFirstPage()
    {
        var vm = Create();
        await vm.ActivateAsync();
        await vm.BrowseAsync();
        await vm.SetAsync(new LogFilter(Audit: true, Level: "error", Component: "ffmpeg", Action: "user.updated",
            ClientIp: "::1", RequestId: "a&b", PlaybackSession: "abc"));
        Assert.False(vm.History);
        var socket = _sockets.Last();
        Assert.Contains("stream=audit", socket.Uri!.Query, StringComparison.Ordinal);
        Assert.DoesNotContain("component", socket.Uri.Query, StringComparison.Ordinal);
        await vm.BrowseAsync();
        var audit = Assert.Single(_silo.To(Root + "/audit"));
        Assert.Equal("a&b", audit.Query("request_id"));
        Assert.Equal("::1", audit.Query("client_ip"));
        Assert.Equal("user.updated", audit.Query("action"));
        Assert.Equal("abc", audit.Query("playback_session_id"));
        Assert.Null(audit.Query("level"));
        Assert.Null(audit.Query("cursor"));
        vm.Deactivate();
    }

    [Fact]
    public async Task RetryLoadsTheFailedCursorAndOnlyAdvancesOnSuccess()
    {
        var vm = Create();
        await vm.ActivateAsync();
        await vm.BrowseAsync();
        _silo.Map(Root + "/app", _ => BrowseFakeSilo.Problem(400, "invalid_request"));
        await vm.OlderAsync();
        Assert.True(vm.CanRetry);
        Assert.False(vm.NewerAvailable);
        Assert.Equal("older", Assert.Single(vm.Rows).Message);
        _silo.Map(Root + "/app", """{"items":[],"page":{"has_more":false}}""");
        await vm.RetryAsync();
        Assert.Equal("a& +/", _silo.To(Root + "/app").Last().Query("cursor"));
        Assert.False(vm.CanRetry);
        Assert.True(vm.NewerAvailable);
        Assert.True(vm.Empty);
        vm.Deactivate();
    }

    [Fact]
    public async Task AccessRevocationDropsTheDisplayedSnapshotAndTheStream()
    {
        var vm = Create("ab");
        await vm.ActivateAsync();
        var denied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(vm.Message) && !vm.Active && vm.HasMessage)
            {
                denied.TrySetResult();
            }
        };
        Assert.NotNull(vm.Summary);
        _sockets.Single().Close(4403);
        await denied.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Empty(vm.Rows);
        Assert.Null(vm.Summary);
        Assert.False(vm.Active);
    }

    [Fact]
    public async Task AFilterCannotOpenAnotherProfilesLogs()
    {
        var vm = Create();
        await vm.ActivateAsync();
        _session.Account = null;
        await vm.SetAsync(new LogFilter(RequestId: "one"));
        Assert.Single(_sockets);
        Assert.Empty(vm.Rows);
        Assert.False(vm.Active);
    }

    [Fact]
    public void LiveAppendsReplaceMatchingRowsAndKeepOnlyTheNewestHundred()
    {
        var entries = Enumerable.Range(1, 105).Select(i => new ServerLog { Id = i.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        var merged = AdminLogsViewModel.Append([], [.. entries, new ServerLog { Id = "99", Message = "new" }]);
        Assert.Equal(100, merged.Count);
        Assert.Equal("new", merged[0].Message);
        Assert.Equal("105", merged[1].Id);
        Assert.Single(merged, entry => entry.Id == "99");
        Assert.DoesNotContain(merged, entry => entry.Id == "1");
    }

    [Theory]
    [InlineData("true", "true", "changed")]
    [InlineData("false", "true", "set")]
    [InlineData("true", "false", "cleared")]
    public void ProfilePinChangesNeverExposeTheInputValues(string before, string after, string expected)
    {
        var row = new LogRow(new ServerLog { TargetType = "profile", Changes = [new AuditChange("pin", before, after)] });
        Assert.Contains(expected, row.Changes, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("true", row.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("false", row.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public void AuditChangesDistinguishInheritedAccessFromAnEmptyApiScope()
    {
        var row = new LogRow(new ServerLog { TargetType = "access_group",
            Changes = [new AuditChange("library_ids", "null", "[1,3]"), new AuditChange("scopes", "[]", null)] });
        Assert.Contains("all libraries", row.Changes, StringComparison.Ordinal);
        Assert.Contains("1, 3", row.Changes, StringComparison.Ordinal);
        Assert.Contains("full access", row.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public void BrokenHistoryMetadataIsNotTreatedAsTheLastPage()
    {
        Assert.Throws<JsonException>(() => AdminLogsApi.Validate(new LogHistory([], new(true, null))));
        Assert.Throws<JsonException>(() => AdminLogsApi.Validate(new LogHistory([], null)));
    }
}
