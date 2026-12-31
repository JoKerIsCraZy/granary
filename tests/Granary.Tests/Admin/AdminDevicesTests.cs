using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class AdminDevicesTests
{
    private const string Root = "api/v2/admin/devices";
    private const string Accounts = Root + "/accounts";
    private const string User = "api/v2/admin/users/4";
    private const string Settings = User + "/settings/values";
    private const string Detail = Root + "/4/shared";
    private const string AccountPage = """
        {"items":[{"user_id":"4","username":"Alex","device_count":1,"profile_count":2,"override_count":1,"flagged_count":0}],
         "page":{"has_more":false},"summary":{"accounts":1,"devices":1,"profiles":2,"flagged_devices":0,"hdr_capable":1,
         "platform_kinds":[{"kind":"tv","devices":1,"median_overrides":1}],"override_counts":[{"overrides":1,"devices":1}],
         "activity":{"day":0,"week":1,"month":0,"older":0,"unknown":0}}}
        """;
    private const string Device = """
        {"user_id":"4","username":"Alex","device_id":"shared","device_name":"Shield","device_platform":"Android TV",
         "client_version":"1.0","client_build":"8","profile_count":2,"override_count":1,
         "profiles":[{"profile_id":"p1","profile_name":"Ana","override_count":1},{"profile_id":"p2","profile_name":"Sam","override_count":0}],
         "connections":[{"id":"wifi","connection":"local","learned_limit":{"kbps":6000,"expires_at":"2030-01-01T10:00:00Z"}}],
         "settings":[{"profile_id":"p1","device_id":"shared","key":"player.hdr_enabled","value":"false"}]}
        """;
    // The lists leave out what only a single device's answer has: its connections, and in an account's list whose they are.
    private const string DevicePage = """
        {"items":[{"user_id":"4","username":"Alex","email":"","device_id":"shared","device_name":"Shield","device_platform":"Android TV",
         "last_updated":null,"profile_count":2,"override_count":1,
         "profiles":[{"profile_id":"p1","profile_name":"Ana","override_count":1},{"profile_id":"p2","profile_name":"Sam","override_count":0}]}],
         "page":{"has_more":false}}
        """;
    private const string UserDevicePage = """
        {"items":[{"device_id":"shared","device_name":"Shield","device_platform":"Android TV","last_seen_at":null,"last_updated":null,"override_count":1,
         "profiles":[{"profile_id":"p1","profile_name":"Ana","override_count":1},{"profile_id":"p2","profile_name":"Sam","override_count":0}]}],
         "page":{"has_more":false}}
        """;
    private const string Stored = """
        {"revision":19,"page":{"has_more":false},"items":[
         {"key":"player.hdr_enabled","scope":"profile_device","profile_id":"p1","device_id":"shared","value":true},
         {"key":"playback.auto_play_next","scope":"profile","profile_id":"p1","value":false},
         {"key":"playback.auto_play_next","scope":"profile_device","profile_id":"p1","device_id":"another","value":true},
         {"key":"player.hdr_enabled","scope":"profile_device","profile_id":"p2","device_id":"another","value":false}]}
        """;
    private readonly BrowseFakeSilo _server = new();
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();

    public AdminDevicesTests()
    {
        _server.Map(Accounts, AccountPage);
        _server.Map(User + "/devices", UserDevicePage);
        _server.Map(Root, DevicePage);
        _server.Map(Detail, Device);
        _server.Map(Settings, Stored);
        _server.Map("api/v2/settings/contract/capabilities", """{"api_version":1,"manifest_revision":38}""");
    }

    private AdminDevicesViewModel Create() =>
        new(_session, new ImmediateDispatcher(), new AdminDevicesApi(_server.Http), new ManualTimeProvider());

    private async Task<AdminDevicesViewModel> OpenAsync()
    {
        var vm = Create();
        await vm.ActivateAsync();
        await vm.SelectAsync(Assert.Single(Assert.Single(vm.Groups).Devices));
        Assert.NotNull(vm.Selected);
        return vm;
    }

    [Fact]
    public async Task OpeningAGroupLoadsOnlyOneAccountAndSearchLoadsTheWholeList()
    {
        var vm = Create();
        await vm.ActivateAsync();
        var first = Assert.Single(_server.To(Accounts));
        Assert.Equal(("100", "true", "1", "7"), (first.Query("limit"), first.Query("summary"), first.AsAccount, first.AsProfile));
        Assert.Equal(1, vm.Totals.WithOverrides);
        Assert.True(Assert.Single(vm.Groups).Expanded);
        Assert.Single(_server.To(User + "/devices"));
        Assert.Empty(_server.To(Root));
        await vm.FilterAsync(new DeviceFilter(Query: "sam", GroupBy: "platform"));
        Assert.Single(_server.To(Root));
        Assert.Equal("tv", Assert.Single(vm.Groups).Key);
        await vm.FilterAsync(new DeviceFilter(Query: "nobody"));
        Assert.Empty(vm.Groups);
        Assert.Equal(1, vm.Totals.Devices);
        Assert.Single(_server.To(Root));
    }

    [Theory]
    [InlineData("user")]
    [InlineData("platform")]
    [InlineData("activity")]
    public async Task ListsWithoutConnectionsShowTheirDevicesInEveryGrouping(string groupBy)
    {
        var vm = Create();
        await vm.ActivateAsync();
        await vm.FilterAsync(new DeviceFilter(GroupBy: groupBy));

        var row = Assert.Single(vm.Groups.SelectMany(g => g.Devices));
        Assert.Equal(("shared", "4"), (row.Device.DeviceId, row.Device.UserId));
        Assert.Empty(row.Device.Connections);
        Assert.False(vm.IsError);

        await vm.SelectAsync(row);
        Assert.Equal("wifi", Assert.Single(vm.Selected!.Connections).Id);
    }

    [Fact]
    public async Task AnOlderServerWithoutAccountSummariesUsesMetadata()
    {
        _server.Map(Accounts, _ => BrowseFakeSilo.Problem(404, "not_found"));
        var vm = Create();
        await vm.ActivateAsync();
        Assert.Single(_server.To(Root));
        Assert.Equal("Alex", Assert.Single(vm.Groups).Title);
        Assert.False(vm.IsError);
    }

    [Fact]
    public async Task DeniedAccountsDoNotTriggerAnotherEndpoint()
    {
        _server.Map(Accounts, _ => BrowseFakeSilo.Problem(403, "forbidden"));
        var vm = Create();
        await vm.ActivateAsync();
        Assert.Empty(_server.To(Root));
        Assert.False(vm.Active);
        Assert.Empty(vm.Groups);
    }

    [Fact]
    public async Task RepeatedFleetCursorNeverPresentsAPartialSearch()
    {
        _server.Map(Root, """{"items":[],"page":{"has_more":true,"next_cursor":"a+& /"}}""");
        var vm = Create();
        await vm.ActivateAsync();
        await vm.FilterAsync(new DeviceFilter(Query: "tv"));
        Assert.True(vm.IsError);
        Assert.Equal(2, _server.To(Root).Count);
        Assert.Equal("a+& /", _server.To(Root)[1].Query("cursor"));
    }

    [Fact]
    public async Task TheCanonicalValueWinsOverTheCompatibilityArrayAndOtherDevices()
    {
        var vm = await OpenAsync();
        var setting = Assert.Single(vm.Overrides);
        Assert.Equal("player.hdr_enabled", setting.Key);
        Assert.Equal(JsonValueKind.True, setting.Value.ValueKind);
        var inherited = Assert.Single(vm.Settings, s => s.Key == "playback.auto_play_next");
        Assert.True(inherited.FromProfile);
        Assert.Equal(JsonValueKind.False, inherited.Value.ValueKind);
        Assert.DoesNotContain(vm.Settings, s => s.Key.StartsWith("tv.", StringComparison.Ordinal));
        Assert.DoesNotContain(vm.Settings, s => s.Key == "ui.high_contrast");
        vm.ChooseProfile("p2");
        Assert.Empty(vm.Overrides);
        Assert.True(vm.ShowAll);
        Assert.False(Assert.Single(vm.Settings, s => s.Key == "playback.auto_play_next").FromProfile);
    }

    [Fact]
    public async Task SaveSendsTypedJsonInTheExactDeviceScopeOnce()
    {
        var vm = await OpenAsync();
        const string path = Settings + "/playback.auto_play_next";
        _server.Map(path, req =>
        {
            Assert.True(req.Options.TryGetValue(SiloRequestOptions.SingleAttempt, out bool once) && once);
            return BrowseFakeSilo.Json("""
                {"key":"playback.auto_play_next","scope":"profile_device","device_id":"shared","profile_id":"p1","value":true}
                """);
        });
        var row = Assert.Single(vm.Settings, s => s.Key == "playback.auto_play_next");
        await vm.SaveAsync(row, "true");
        var put = Assert.Single(_server.To(path));
        Assert.Equal((HttpMethod.Put, "1", "7"), (put.Method, put.AsAccount, put.AsProfile));
        Assert.Equal(("profile_device", "p1", "shared"), (put.Query("scope"), put.Query("profile_id"), put.Query("device_id")));
        using var body = JsonDocument.Parse(put.Body!);
        Assert.True(body.RootElement.GetProperty("value").GetBoolean());
        Assert.Contains(vm.Overrides, s => s.Key == row.Key);
    }

    [Fact]
    public async Task ResetAllClearsOnlyStoredKeysOfThisDeviceAndProfile()
    {
        var vm = await OpenAsync();
        _server.Map(Settings + "/player.hdr_enabled", r =>
        {
            Assert.True(r.Options.TryGetValue(SiloRequestOptions.SingleAttempt, out bool once) && once);
            return BrowseFakeSilo.NoContent();
        });
        await vm.ResetProfileAsync(vm.Selected!, vm.ProfileId);
        var delete = Assert.Single(_server.Requests, r => r.Method == HttpMethod.Delete);
        Assert.Equal("p1", delete.Query("profile_id"));
        Assert.Equal("shared", delete.Query("device_id"));
        Assert.Empty(vm.Overrides);
    }

    [Fact]
    public async Task LoadedGroupExpandsAndCollapsesWithoutAnotherLoad()
    {
        var vm = await OpenAsync();
        int redraws = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.Groups) && vm.Ready)
            {
                redraws++;
            }
        };
        await vm.ToggleAsync(Assert.Single(vm.Groups));
        Assert.False(Assert.Single(vm.Groups).Expanded);
        await vm.ToggleAsync(Assert.Single(vm.Groups));
        Assert.True(Assert.Single(vm.Groups).Expanded);
        Assert.Equal(2, redraws);
        Assert.Single(_server.To(User + "/devices"));
    }

    [Fact]
    public async Task FailedFirstResetDoesNotUpdateActivity()
    {
        var vm = await OpenAsync();
        var selected = vm.Selected!;
        _server.Map(Settings + "/player.hdr_enabled", _ => BrowseFakeSilo.Problem(400, "invalid_request"));
        await vm.ResetProfileAsync(selected, "p1");
        Assert.True(vm.IsError);
        Assert.Same(selected, vm.Selected);
        Assert.Single(vm.Overrides);
        Assert.Single(_server.To(Accounts));
    }

    [Fact]
    public async Task PartialRosterRefreshesServerCountsWithoutClosingTheProfile()
    {
        string twoOwners = AccountPage.Replace("\"accounts\":1", "\"accounts\":2", StringComparison.Ordinal);
        _server.Map(Accounts, twoOwners);
        var vm = Create();
        await vm.ActivateAsync();
        await vm.ToggleAsync(Assert.Single(vm.Groups));
        await vm.SelectAsync(Assert.Single(Assert.Single(vm.Groups).Devices));
        _server.Map(Accounts, twoOwners.Replace("\"week\":1", "\"week\":0", StringComparison.Ordinal)
            .Replace("\"day\":0", "\"day\":1", StringComparison.Ordinal)
            .Replace("\"median_overrides\":1", "\"median_overrides\":2", StringComparison.Ordinal)
            .Replace("\"flagged_devices\":0", "\"flagged_devices\":1", StringComparison.Ordinal)
            .Replace("\"flagged_count\":0", "\"flagged_count\":1", StringComparison.Ordinal));
        _server.Map(Settings + "/player.hdr_enabled", _ => BrowseFakeSilo.NoContent());
        await vm.ResetProfileAsync(vm.Selected!, "p1");
        Assert.Equal(2, _server.To(Accounts).Count());
        Assert.Equal(1, vm.Totals.Count("anomalies"));
        Assert.Equal(1, vm.Totals.Count("recency24h"));
        var group = Assert.Single(vm.Groups);
        Assert.True(group.Expanded);
        Assert.Equal(1, group.Anomalies);
        Assert.Equal(2, Assert.Single(group.Devices).Median);
        Assert.Equal("p1", vm.ProfileId);
        Assert.Empty(vm.Overrides);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedRosterRefreshKeepsSuccessfulResetsAndOnlyThePagesJustRead(bool secondPage)
    {
        string first = AccountPage.Replace("\"accounts\":1", "\"accounts\":2", StringComparison.Ordinal);
        if (secondPage)
        {
            first = first.Replace("\"has_more\":false", "\"has_more\":true,\"next_cursor\":\"next\"", StringComparison.Ordinal);
        }
        _server.Map(Accounts, first);
        var vm = Create();
        await vm.ActivateAsync();
        if (secondPage)
        {
            _server.Map(Accounts, AccountPage.Replace("\"user_id\":\"4\"", "\"user_id\":\"5\"", StringComparison.Ordinal));
            await vm.MoreAsync();
            Assert.Equal(2, vm.Groups.Count);
        }

        await vm.ToggleAsync(vm.Groups[0]);
        await vm.SelectAsync(Assert.Single(vm.Groups[0].Devices));
        Assert.Single(vm.Overrides);
        int reads = 0;
        _server.Map(Accounts, _ => ++reads == 1 && secondPage ? BrowseFakeSilo.Json(first) : BrowseFakeSilo.Problem(500, "internal_error"));
        _server.Map(Settings + "/player.hdr_enabled", _ => BrowseFakeSilo.NoContent());
        await vm.ResetProfileAsync(vm.Selected!, "p1");

        Assert.Equal(secondPage ? 2 : 1, reads);
        Assert.Equal(HttpMethod.Delete, Assert.Single(_server.To(Settings + "/player.hdr_enabled")).Method);
        Assert.True(vm.IsError);
        Assert.Empty(vm.Overrides);
        Assert.Equal("p1", vm.ProfileId);
        if (secondPage)
        {
            Assert.True(Assert.Single(vm.Groups).Expanded);
            Assert.True(vm.More);
        }
        else
        {
            Assert.Empty(vm.Groups);
            Assert.False(vm.More);
        }
    }

    [Theory]
    [InlineData("Android TV")]
    [InlineData("android_tv")]
    [InlineData("android-tv")]
    [InlineData("AndroidTV")]
    public void TelevisionSpellingsAgreeForFiltersAndSettings(string value)
    {
        Assert.Equal("tv", DeviceFleet.Platform(value));
        Assert.Equal("android_tv", DeviceSettingDefinition.ManifestPlatform(value));
    }

    [Fact]
    public async Task ChangingProfileInvalidatesAnOpenSettingDialog()
    {
        var vm = await OpenAsync();
        var row = Assert.Single(vm.Overrides);
        vm.ChooseProfile("p2");
        await vm.SaveAsync(row, "false");
        await vm.ResetAsync(row);
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }

    [Fact]
    public async Task ResettingAProfileReflectsSuccessfulDeletionsBeforeAFailure()
    {
        _server.Map(Settings, Stored.Replace("another", "shared", StringComparison.Ordinal));
        var vm = await OpenAsync();
        var keys = vm.Overrides.Select(s => s.Key).ToArray();
        Assert.Equal(2, keys.Length);
        _server.Map(Settings + "/" + keys[0], _ => BrowseFakeSilo.NoContent());
        _server.Map(Settings + "/" + keys[1], _ => BrowseFakeSilo.Problem(400, "invalid_request"));
        await vm.ResetProfileAsync(vm.Selected!, "p1");
        Assert.True(vm.IsError);
        Assert.Equal(keys[1], Assert.Single(vm.Overrides).Key);
        vm.ChooseProfile("p2");
        Assert.Single(vm.Overrides);
    }

    [Fact]
    public async Task MismatchedDeviceDetailsCannotBecomeAnEditTarget()
    {
        _server.Map(Detail, Device.Replace("shared", "another", StringComparison.Ordinal));
        var vm = Create();
        await vm.ActivateAsync();
        await vm.SelectAsync(Assert.Single(Assert.Single(vm.Groups).Devices));
        Assert.Null(vm.Selected);
        Assert.True(vm.IsError);
        Assert.Empty(_server.To(Settings));
    }

    [Fact]
    public void AllDeviceDefaultsUseTheirDeclaredJsonTypes()
    {
        foreach (var definition in DeviceSettingDefinition.All)
        {
            var item = JsonElement.Parse(definition.DefaultJson);
            Assert.True(definition.TryValue(item.ValueKind == JsonValueKind.String ? item.GetString()! : item.GetRawText(), out var result), definition.Key);
            Assert.Equal(item.ValueKind, result.ValueKind);
            Assert.DoesNotContain("settingsManifest.", definition.Label, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AChangedAdministratorCannotResetALearnedLimit()
    {
        var vm = await OpenAsync();
        _session.Account = null;
        await vm.ResetLimitAsync(Assert.Single(vm.Selected!.Connections));
        Assert.False(vm.Active);
        Assert.Null(vm.Selected);
        Assert.Empty(vm.Groups);
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }

    [Fact]
    public async Task AConnectionResetDoesNotClearOverrides()
    {
        var vm = await OpenAsync();
        _server.Map(Detail + "/connections/wifi/learned-limit", _ => BrowseFakeSilo.NoContent());
        await vm.ResetLimitAsync(Assert.Single(vm.Selected!.Connections));
        var req = Assert.Single(_server.Requests, r => r.Method == HttpMethod.Delete);
        Assert.EndsWith("/4/shared/connections/wifi/learned-limit", req.Uri.AbsolutePath, StringComparison.Ordinal);
        Assert.Single(vm.Overrides);
    }

    [Theory]
    [InlineData("iPad", "tablet")]
    [InlineData("Android TV", "tv")]
    [InlineData("Android", "mobile")]
    [InlineData("Web browser", "desktop")]
    [InlineData("", "unknown")]
    public void PlatformsMatchTheWeb(string reported, string expected) => Assert.Equal(expected, DeviceFleet.Platform(reported));

    [Theory]
    [InlineData(2, 4, 0, true)]
    [InlineData(3, 4, 0, false)]
    [InlineData(0, 6, 0, true)]
    [InlineData(0, 1, 31, true)]
    [InlineData(0, 0, 31, false)]
    [InlineData(0, 1, 30, false)]
    public void OnlyOverrideOutliersAndStaleCustomizationsAreFlagged(int median, int count, int days, bool expected) =>
        Assert.Equal(expected, DeviceFleet.Flagged(count, median, days));

    [Theory]
    [InlineData("player.subtitle_sync_ms", "20000")]
    [InlineData("player.subtitle_sync_ms", "0.1")]
    [InlineData("playback.subtitle_appearance", "[1]")]
    [InlineData("playback.auto_play_next", "1")]
    [InlineData("playback.preferred_quality", "fake")]
    public void InvalidTypedValuesAreRejected(string key, string input) =>
        Assert.False(DeviceSettingDefinition.Find(key)!.TryValue(input, out _));

    [Theory]
    [InlineData("Roku")]
    [InlineData("")]
    public async Task UnknownClientHasOnlyPortableControlsAndResetOnlyUnsupportedOverrides(string name)
    {
        _server.Map(Detail, Device.Replace("Android TV", name, StringComparison.Ordinal));
        var vm = await OpenAsync();
        Assert.Contains(vm.Settings, s => s.Key == "playback.auto_play_next" && s.Definition is not null);
        Assert.DoesNotContain(vm.Settings, s => s.Key is "playback.cellular_max_bitrate_kbps" or "player.orientation_mode");
        var legacy = Assert.Single(vm.Overrides);
        Assert.Null(legacy.Definition);
        await vm.SaveAsync(legacy, "false");
        Assert.DoesNotContain(_server.Requests, r => r.Method == HttpMethod.Put);
        _server.Map(Settings + "/player.hdr_enabled", _ => BrowseFakeSilo.NoContent());
        await vm.ResetAsync(legacy);
        Assert.Empty(vm.Overrides);
        Assert.Single(_server.Requests, r => r.Method == HttpMethod.Delete);
    }
}
