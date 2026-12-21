using System.Net;
using System.Text.Json.Nodes;
using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class InsightDashboardTests
{
    private const string Path = "api/v2/admin/dashboard/layout";
    private const string Coverage = "insights-library-coverage";
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();
    private readonly BrowseFakeSilo _silo = new();

    private InsightReportsViewModel Create() => new(_session, new InsightReportsApi(_silo.Http), new AdminInsightsApi(_silo.Http),
        new AdminApi(_silo.Http), new AdminUsersApi(_silo.Http), new TestClock(AdminPayloads.Now));

    [Fact]
    public async Task AppendKeepsTheOriginalWidgetsAndUnknownProperties()
    {
        string layout = """
            {"layout":{"version":1,"entries":[{"id":"future","span":12,"rows":2,"view":"test","unknown":true}],"extra":7}}
            """;
        _silo.Map(Path, async (request, ct) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return AdminUserPayloads.Versioned(layout);
            }
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("\"v1\"", Assert.Single(request.Headers.IfMatch).ToString());
            layout = await request.Content!.ReadAsStringAsync(ct);
            var result = BrowseFakeSilo.NoContent();
            result.Headers.ETag = new("\"v2\"");
            return result;
        });
        var vm = Create();
        vm.Activate();
        await vm.ReadLayoutAsync();
        Assert.True(vm.CanPin);
        Assert.True(await vm.PinAsync(Coverage, "90d"));
        Assert.True(vm.Placed(Coverage));
        Assert.False(await vm.PinAsync(Coverage, "7d"));
        Assert.False(await vm.PinAsync("future", "30d"));
        Assert.Single(_silo.To(Path), r => r.Method == HttpMethod.Put);
        Assert.All(_silo.To(Path), r => Assert.Equal(("1", "7"), (r.AsAccount, r.AsProfile)));
        var document = JsonNode.Parse(layout)!["layout"]!;
        Assert.Equal(7, document["extra"]!.GetValue<int>());
        var items = document["entries"]!.AsArray();
        Assert.Equal(2, items.Count);
        Assert.True(items[0]!["unknown"]!.GetValue<bool>());
        Assert.Equal("test", items[0]!["view"]!.GetValue<string>());
        Assert.Equal(Coverage, items[1]!["id"]!.GetValue<string>());
        Assert.Equal("quarter", items[1]!["range"]!.GetValue<string>());
        Assert.Equal(6, items[1]!["span"]!.GetValue<int>());
        Assert.Equal(3, items[1]!["rows"]!.GetValue<int>());
    }

    [Fact]
    public async Task UnsavedLayoutUsesTheWebDefaultsAndDoesNotSaveOnRead()
    {
        _silo.Map(Path, _ => AdminUserPayloads.Versioned("""{"layout":null,"updated_at":null}"""));
        var vm = Create();
        vm.Activate();
        await vm.ReadLayoutAsync();
        Assert.True(vm.Placed("top-titles"));
        Assert.True(vm.Placed("top-profiles"));
        Assert.False(vm.Placed(Coverage));
        Assert.Equal(HttpMethod.Get, Assert.Single(_silo.To(Path)).Method);
        var added = InsightLayout.Default().Append("insights-weekday", "custom")!;
        var entries = added.Layout!["entries"]!.AsArray();
        Assert.Equal(16, entries.Count);
        Assert.Equal("month", entries[^1]!["range"]!.GetValue<string>());
        Assert.Equal(4, entries[^1]!["span"]!.GetValue<int>());
        Assert.Equal(2, entries[^1]!["rows"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(true, """{"layout":{"version":2,"entries":[]}}""")]
    [InlineData(true, """{"layout":{"version":1,"entries":{}}}""")]
    [InlineData(true, """{"error":"missing layout"}""")]
    [InlineData(false, """{"layout":null}""")]
    public async Task UnknownOrUnversionedLayoutCannotBeOverwritten(bool versioned, string json)
    {
        _silo.Map(Path, _ => versioned ? AdminUserPayloads.Versioned(json) : BrowseFakeSilo.Json(json));
        var vm = Create();
        vm.Activate();
        await vm.ReadLayoutAsync();
        Assert.False(vm.CanPin);
        Assert.False(await vm.PinAsync(Coverage, "7d"));
        Assert.Single(_silo.To(Path));
    }

    [Fact]
    public async Task DashboardLoadsOneUnfilteredReportPerRangeAndRespectsTheSavedView()
    {
        _silo.Map(Path, _ => AdminUserPayloads.Versioned("""
            {"layout":{"version":1,"entries":[
              {"id":"insights-plays","range":"quarter","view":"watch_time"},
              {"id":"insights-viewing-hours","range":"quarter"},
              {"id":"insights-library-coverage","range":"year"},
              {"id":"unknown"}]}}
            """));
        const string activity = "api/v2/admin/insights/activity";
        const string library = "api/v2/admin/insights/library";
        _silo.Map(activity, """{"summary":{"plays":4}}""");
        _silo.Map(library, """{"summary":{"titles":2}}""");
        var vm = Create();
        vm.Activate();
        var widgets = await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, widgets.Length);
        Assert.Equal(InsightUnit.WatchTime, Assert.Single(widgets[0].Plots!).Unit);
        Assert.True(widgets[1].Heatmap);
        Assert.Equal(100d, widgets[2].FixedMaximum);
        Assert.Equal("90d", Assert.Single(_silo.To(activity)).Query("range"));
        var request = Assert.Single(_silo.To(library));
        Assert.Equal("1y", request.Query("range"));
        Assert.Null(request.Query("library_id"));
        Assert.Null(request.Query("user_id"));
    }

    private const string Pins = """
        {"layout":{"version":1,"entries":[
            {"id":"insights-plays","range":"quarter"},
            {"id":"insights-library-coverage","range":"year"}]}}
        """;
    private const string Activity = "api/v2/admin/insights/activity";
    private const string Library = "api/v2/admin/insights/library";

    [Fact]
    public async Task AFailedPinRefresh_KeepsOnlyMatchingCardsAndAcceptsAConfirmedRemoval()
    {
        _silo.Map(Path, _ => AdminUserPayloads.Versioned(Pins));
        _silo.Map(Activity, """{"summary":{"plays":4}}""");
        _silo.Map(Library, """{"summary":{"titles":2}}""");
        var vm = Create();
        vm.Activate();
        var original = await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, original.Length);
        Assert.False(vm.DashboardFailed);

        _silo.Map(Library, _ => BrowseFakeSilo.Problem(503, "unavailable"));
        var partial = await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(vm.DashboardFailed);
        Assert.NotSame(original[0], partial[0]);
        Assert.Same(original[1], partial[1]);

        _silo.Map(Activity, _ => BrowseFakeSilo.Problem(503, "unavailable"));
        var outage = await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(vm.DashboardFailed);
        Assert.Equal(partial, outage);

        _silo.Map(Path, _ => AdminUserPayloads.Versioned(Pins.Replace("year", "week", StringComparison.Ordinal)));
        Assert.Same(partial[0], Assert.Single(await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken)));
        Assert.True(vm.DashboardFailed);

        _silo.Map(Path, _ => AdminUserPayloads.Versioned("""{"layout":{"version":1,"entries":[]}}"""));
        Assert.Empty(await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(vm.DashboardFailed);
    }

    [Fact]
    public async Task AFailedLayoutRead_KeepsPinsOnlyDuringTheSameVisit()
    {
        _silo.Map(Path, _ => AdminUserPayloads.Versioned(Pins));
        _silo.Map(Activity, """{"summary":{"plays":4}}""");
        _silo.Map(Library, """{"summary":{"titles":2}}""");
        var vm = Create();
        vm.Activate();
        var cards = await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken);
        _silo.Map(Path, _ => BrowseFakeSilo.Problem(503, "unavailable"));
        Assert.Equal(cards, await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(vm.DashboardFailed);
        Assert.False(vm.CanPin);

        vm.Deactivate();
        _session.ProfileId = "8";
        vm.Activate();
        Assert.Empty(await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(vm.DashboardFailed);
        _silo.Map(Path, _ => AdminUserPayloads.Versioned(Pins));
        Assert.Equal(2, (await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken)).Length);
        Assert.False(vm.DashboardFailed);
        _silo.Map(Path, _ => BrowseFakeSilo.Problem(403, "denied"));
        Assert.Empty(await vm.DashboardAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ASecondWriteWaitsForAnExplicitReloadAfterAConflict()
    {
        _silo.Map(Path, r => r.Method == HttpMethod.Get
            ? AdminUserPayloads.Versioned("""{"layout":null}""")
            : BrowseFakeSilo.Problem((int)HttpStatusCode.PreconditionFailed, "precondition_failed"));
        var vm = Create();
        vm.Activate();
        await vm.ReadLayoutAsync();
        Assert.False(await vm.PinAsync(Coverage, "7d"));
        Assert.False(vm.Placed(Coverage));
        Assert.False(vm.CanPin);
        Assert.False(await vm.PinAsync(Coverage, "7d"));
        Assert.Single(_silo.To(Path), r => r.Method == HttpMethod.Put);
        await vm.ReadLayoutAsync();
        Assert.True(vm.CanPin);
        _session.ProfileId = "8";
        Assert.False(await vm.PinAsync(Coverage, "30d"));
        Assert.Single(_silo.To(Path), r => r.Method == HttpMethod.Put);
    }
}
