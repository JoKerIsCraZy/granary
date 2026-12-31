using System.Text.Json;
using Granary.Core.Api.Home;
using Granary.Tests.Browse;

namespace Granary.Tests.Settings;

public sealed partial class HomeScreenTests
{
    private void LiveTv()
    {
        _server.Map("api/v2/tv/capabilities", """{"allowed":true,"state":"available","home_rows":true}""");
        _server.Map(Tv, r =>
        {
            if (r.Method != HttpMethod.Get)
            {
                Assert.Equal("\"v4\"", r.Headers.IfMatch.ToString());
                return BrowseFakeSilo.NoContent();
            }
            var reply = BrowseFakeSilo.Json("""
                {"items":[{"id":"tv-admin","own":false,"title":"Sports","after":"first","source":"group","group":"Sport","available":true,"item_limit":16},
                {"id":"tv-own","own":true,"title":"News","after":"second","source":"favorites","available":true,"item_limit":12}]}
                """);
            reply.Headers.ETag = new("\"v4\"");
            return reply;
        });
    }

    [Fact]
    public async Task OnNowOnlyMoveUsesTheSeparateValidatorAndLeavesSectionsAlone()
    {
        LiveTv();
        var vm = await OpenAsync();
        Assert.Equal("Sports", vm.Rows[1].Title);
        Assert.False(vm.Rows[1].Editable);
        await vm.MoveAsync(vm.Rows[1], 0);
        Assert.DoesNotContain(_server.To(Root), r => r.Method != HttpMethod.Get);
        var put = Assert.Single(_server.To(Tv), r => r.Method == HttpMethod.Put);
        using var doc = JsonDocument.Parse(put.Body!);
        var rows = doc.RootElement.GetProperty("items");
        Assert.Equal(JsonValueKind.Null, rows[0].GetProperty("after").ValueKind);
        Assert.False(rows[0].TryGetProperty("source", out _));
        Assert.Equal("favorites", rows[1].GetProperty("source").GetString());
        Assert.Equal("second", rows[1].GetProperty("after").GetString());
    }

    [Fact]
    public async Task FailedHomeResetDoesNotClearOnNow()
    {
        LiveTv();
        _server.Map(Root, r => r.Method == HttpMethod.Get ? BrowseFakeSilo.Json(Overrides) : BrowseFakeSilo.Problem(503, "busy"));
        var vm = await OpenAsync();
        await vm.ResetAsync();
        Assert.True(vm.IsError);
        Assert.DoesNotContain(_server.To(Tv), r => r.Method == HttpMethod.Delete);
    }

    [Fact]
    public async Task WeakLiveVersionCannotLeadToAnUnguardedWrite()
    {
        LiveTv();
        _server.Map(Tv, r =>
        {
            var reply = BrowseFakeSilo.Json(Empty);
            reply.Headers.ETag = new("\"old\"", isWeak: true);
            return reply;
        });
        var vm = await OpenAsync();
        Assert.False(vm.CanEdit);
        await vm.ResetAsync();
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }

    private const string Identity = "api/v2/system/identity";
    private const string Baseline = Root + "/baseline";
    private const string ProfileLayout = """
        {"format":"silo-home-layout","version":1,"server_id":"myserver","exported_at":"2026-09-03T00:00:00Z","libraries":[],
         "pages":[{"scope":"home","server_section_tokens":["old-token"],"overrides":[{"id":"foreign","section_id":"second","title":"Test"}]}]}
        """;

    private void Transfers()
    {
        _server.Map(Identity, """{"server_id":"myserver"}""");
        _server.Map(Baseline, """
            {"section_tokens":["old-token","new-token"],"visible_sections":[
            {"id":"first","token":"old-token","title":"Old","section_type":"recently_added"},
            {"id":"third","token":"new-token","title":"New","section_type":"favorites"}]}
            """);
    }

    [Fact]
    public async Task ExportUsesThePortableSiloFormatAndOmitsPrivateOverrideIds()
    {
        Transfers();
        var vm = await OpenAsync();
        await vm.ExportAsync();
        using var doc = JsonDocument.Parse(vm.ExportData!);
        Assert.Equal("silo-home-layout", doc.RootElement.GetProperty("format").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32());
        Assert.False(doc.RootElement.GetProperty("hide_watched_items").GetBoolean());
        var pages = doc.RootElement.GetProperty("pages");
        Assert.Equal(2, pages.GetArrayLength());
        Assert.Equal(9, pages[1].GetProperty("library_id").GetInt64());
        Assert.Equal(2, pages[0].GetProperty("server_section_tokens").GetArrayLength());
        Assert.All(pages[0].GetProperty("overrides").EnumerateArray(), r => Assert.False(r.TryGetProperty("id", out _)));
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"format\":\"silo-home-layout\",\"version\":2,\"pages\":[]}")]
    [InlineData("{\"format\":\"silo-home-layout\",\"version\":1,\"server_id\":\"myserver\",\"pages\":[{\"scope\":\"home\",\"overrides\":[null]}]}")]
    public async Task InvalidImportNeverClearsThePage(string input)
    {
        Transfers();
        var vm = await OpenAsync();
        await vm.PlanAsync(input);
        Assert.True(vm.IsError);
        Assert.Null(vm.Plan);
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }

    [Fact]
    public async Task ImportNeedsConfirmationAndReusesOnlyLocalServerOverrideIds()
    {
        Transfers();
        var vm = await OpenAsync();
        await vm.PlanAsync(ProfileLayout);
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
        var plan = vm.Plan!;
        Assert.True(plan.SameServer);
        Assert.Equal("New", Assert.Single(plan.Added).Title);
        await vm.ApplyImportAsync(plan, plan.Added);
        using var body = Saved();
        Assert.Equal("o2", For(body, "second").GetProperty("id").GetString());
        Assert.True(For(body, "third").GetProperty("hidden").GetBoolean());
        Assert.False(body.RootElement.TryGetProperty("listed_ids", out _));
        await vm.ApplyImportAsync(plan, []);
        Assert.Single(_server.To(Root), r => r.Method == HttpMethod.Put);
    }

    [Fact]
    public async Task AnImportFromAnotherServerMapsLibrariesByUniqueNameAndType()
    {
        Transfers();
        var vm = await OpenAsync();
        await vm.PlanAsync("""
            {"format":"silo-home-layout","version":1,"server_id":"another","libraries":[{"id":83,"name":" MOVIES ","type":"movies"}],
             "pages":[{"scope":"library","library_id":83,"overrides":[{"section_id":"ignore-this","hidden":true},
                {"section_type":"favorites","title":"Here","item_limit":10,"config":{"filter_library_ids":[83]}}]}]}
            """);
        var plan = vm.Plan!;
        Assert.False(plan.SameServer);
        Assert.NotEmpty(plan.Skipped);
        await vm.ApplyImportAsync(plan, []);
        using var body = Saved();
        var rows = body.RootElement.GetProperty("overrides").EnumerateArray().ToArray();
        Assert.Contains(rows, r => r.TryGetProperty("section_id", out var id) && id.GetString() == "second");
        var personal = Assert.Single(rows, r => !r.TryGetProperty("section_id", out _));
        Assert.Equal(9, personal.GetProperty("config").GetProperty("filter_library_ids")[0].GetInt32());
        Assert.Equal("9", Assert.Single(_server.To(Root), r => r.Method == HttpMethod.Put).Query("library_id"));
    }

    [Fact]
    public async Task MovingToAnotherProfileInvalidatesTheImportPreview()
    {
        Transfers();
        var vm = await OpenAsync();
        await vm.PlanAsync(ProfileLayout);
        var plan = vm.Plan!;
        _session.ProfileId = "8";
        _session.RaiseChanged();
        await vm.ApplyImportAsync(plan, []);
        Assert.Null(vm.Plan);
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }
}
