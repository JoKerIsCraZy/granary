using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Auth;
using Granary.Core.Api.Home;
using Granary.Core.Playback;
using Granary.Core.ViewModels.Settings;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Settings;

public sealed partial class HomeScreenTests
{
    private const string Root = "api/v2/profile/sections";
    private const string Settings = Root + "/settings";
    private const string Flags = Root + "/flags";
    private const string Libraries = "api/v2/user/libraries";
    private const string Effective = "api/v2/settings/values/effective";
    private const string Recipes = "api/v2/sections/recipes";
    private const string Tv = "api/v2/tv/home-rows";
    private const string Empty = """{"items":[]}""";
    private const string Rows = """
        {"items":[
          {"id":"first","position":10,"section_type":"continue_watching","title":"Continue","default_title":"Continue","featured":true,"item_limit":20},
          {"id":"second","position":24,"section_type":"recently_added","title":"Mine","default_title":"Added","item_limit":40,"customized":true,
           "config":{"unknown":{"future_value":2},"sort":"date_added"}},
          {"id":"third","position":27,"section_type":"watchlist","title":"Watchlist","default_title":"Watchlist","item_limit":20},
          {"id":"custom","is_custom":true,"section_type":"favorites","title":"Faves","position":100,"item_limit":24,"config":{"rotation":true}}
        ]}
        """;
    private const string Overrides = """
        {"items":[
          {"id":"o2","section_id":"second","title":"Mine","position":null,"item_limit":null,"featured":null,"config":{"future":[1,3]}},
          {"id":"custom","is_user_added":true,"title":"Faves","section_id":"","section_type":"favorites","position":100,"item_limit":24},
          {"id":"gone","section_id":"not-on-page","removed":true}
        ]}
        """;
    private readonly BrowseFakeSilo _server = new();
    private readonly FakeSessionManager _session = BrowseFakeSilo.ReadySession();
    private readonly ViewerStateChanges _changes = new(new PlaybackStops());

    public HomeScreenTests()
    {
        _session.Account = new Account("42", "viewer", "v@example.com", "user", [], false, false, null);
        _server.Acting = _session;
        _server.Map(Libraries, """{"items":[{"id":"9","name":"Movies","type":"movies","sort_order":1}]}""");
        _server.Map(Flags, """{"allow_profile_custom_sections":true,"scoped_override_replace":true,"home_layout_baseline":true}""");
        _server.Map(Settings, Rows);
        _server.Map(Root, r => r.Method == HttpMethod.Get ? BrowseFakeSilo.Json(Overrides) : BrowseFakeSilo.NoContent());
        _server.Map(Effective, """
            {"items":[{"key":"ui.next_up_mode","value":"combined","source":"default"},
             {"key":"ui.next_up_new_releases_first","value":true,"source":"profile"},
             {"key":"home.hide_watched_items","value":false,"source":"default"}],"revision":17}
            """);
        _server.Map(Recipes, """
            {"categories":[{"category":"library_staples","recipes":[
             {"type":"favorites","admin_only":false,"presets":[{"key":"favs","display_name":"My favorites","default_params":{"order":"random"}}]},
             {"type":"admin_curated_list","admin_only":true,"presets":[{"key":"curated","display_name":"Locked","default_params":{}}]}]}]}
            """);
        _server.Map("api/v2/tv/capabilities", """{"allowed":false,"state":"disabled","home_rows":false}""");
        _server.Map("api/v2/home/capabilities", """{"allowed":true,"state":"available","collection_rows":true,"row_item_limit_max":100}""");
    }

    private async Task<HomeScreenViewModel> OpenAsync()
    {
        var vm = new HomeScreenViewModel(_session, new ImmediateDispatcher(), new HomeScreenApi(_server.Http), _changes, TimeProvider.System);
        await vm.ActivateAsync();
        return vm;
    }

    private JsonDocument Saved()
    {
        var write = Assert.Single(_server.To(Root), r => r.Method == HttpMethod.Put);
        Assert.Equal(("42", "7"), (write.AsAccount, write.AsProfile));
        return JsonDocument.Parse(write.Body!);
    }

    private static JsonElement For(JsonDocument body, string section) =>
        Assert.Single(body.RootElement.GetProperty("overrides").EnumerateArray(),
            row => row.TryGetProperty("section_id", out var id) && id.GetString() == section);

    [Fact]
    public async Task OrdinaryViewerLoadsBothProjectionsAndTheirOwnLibraries()
    {
        var vm = await OpenAsync();
        Assert.True(vm.CanEdit);
        Assert.Equal(4, vm.Rows.Count);
        Assert.Equal("9", Assert.Single(vm.Libraries).Id);
        Assert.All(_server.Requests, r => Assert.Equal(("42", "7"), (r.AsAccount, r.AsProfile)));
        Assert.Equal("home", Assert.Single(_server.To(Settings)).Query("scope"));
        Assert.Null(Assert.Single(_server.To(Root)).Query("library_id"));
        Assert.Equal("combined", vm.NextUp);
        Assert.True(vm.NewFirst);
        Assert.False(vm.HideWatched);
        Assert.Empty(_server.To(Tv));
    }

    [Fact]
    public async Task SingleRenameKeepsOnlyPreviouslyPinnedFieldsAndListedIds()
    {
        var vm = await OpenAsync();
        await vm.EditAsync(vm.Rows[0], new("  Keep watching  ", 20, true, null));
        using var body = Saved();
        Assert.Equal(["first", "second", "third", "custom"], body.RootElement.GetProperty("listed_ids").EnumerateArray().Select(e => e.GetString()));
        var first = For(body, "first");
        Assert.Equal("Keep watching", first.GetProperty("title").GetString());
        Assert.False(first.TryGetProperty("position", out _));
        Assert.False(first.TryGetProperty("item_limit", out _));
        Assert.False(first.TryGetProperty("featured", out _));
        var other = For(body, "second");
        Assert.Equal("o2", other.GetProperty("id").GetString());
        Assert.Equal("[1,3]", other.GetProperty("config").GetProperty("future").GetRawText());
        Assert.False(other.TryGetProperty("position", out _));
        Assert.Equal(3, body.RootElement.GetProperty("overrides").GetArrayLength());
        Assert.Equal(1, _changes.Version);
        Assert.Equal(2, _server.To(Settings).Count);
    }

    [Fact]
    public async Task RestoringTheOriginalNameUnpinsOnlyTheName()
    {
        var vm = await OpenAsync();
        await vm.RestoreTitleAsync(vm.Rows[1]);
        using var body = Saved();
        var row = For(body, "second");
        Assert.False(row.TryGetProperty("title", out _));
        Assert.True(row.TryGetProperty("config", out _));
    }

    [Fact]
    public async Task ReorderingPinsEveryPositionAndAppendsNoGhostOverrides()
    {
        var vm = await OpenAsync();
        await vm.MoveAsync(vm.Rows[2], 0);
        using var body = Saved();
        var rows = body.RootElement.GetProperty("overrides").EnumerateArray().ToArray();
        Assert.Equal([0, 1, 2, 3], rows.Select(e => e.GetProperty("position").GetInt32()));
        Assert.Equal("third", rows[0].GetProperty("section_id").GetString());
        Assert.Equal("custom", rows[3].GetProperty("id").GetString());
        Assert.False(rows[3].TryGetProperty("section_id", out _));
    }

    [Fact]
    public async Task PromotingARowClearsTheOldHero()
    {
        var vm = await OpenAsync();
        await vm.HeroAsync(vm.Rows[2]);
        using var body = Saved();
        Assert.False(For(body, "first").GetProperty("featured").GetBoolean());
        Assert.True(For(body, "third").GetProperty("featured").GetBoolean());
    }

    [Fact]
    public async Task AHiddenRowsSavedHeroSurvivesAnUnrelatedEdit()
    {
        _server.Map(Settings, Rows.Replace("\"item_limit\":40", "\"item_limit\":40,\"hidden\":true", StringComparison.Ordinal));
        _server.Map(Root, r => r.Method == HttpMethod.Get ? BrowseFakeSilo.Json(
            Overrides.Replace("\"featured\":null", "\"featured\":true", StringComparison.Ordinal)) : BrowseFakeSilo.NoContent());
        var vm = await OpenAsync();
        await vm.ToggleAsync([vm.Rows[2]]);
        using var body = Saved();
        Assert.True(For(body, "second").GetProperty("featured").GetBoolean());
        Assert.True(For(body, "third").GetProperty("hidden").GetBoolean());
    }

    [Fact]
    public async Task BulkRemovalDropsOwnRowsAndTombstonesListedServerRowsOnly()
    {
        var vm = await OpenAsync();
        await vm.RemoveAsync([vm.Rows[1], vm.Rows[3]]);
        using var body = Saved();
        var removed = Assert.Single(body.RootElement.GetProperty("overrides").EnumerateArray());
        Assert.Equal("second", removed.GetProperty("section_id").GetString());
        Assert.Equal("o2", removed.GetProperty("id").GetString());
        Assert.True(removed.GetProperty("removed").GetBoolean());
    }

    [Fact]
    public async Task LibraryResetAndWritesRemainScopedToThatPage()
    {
        var vm = await OpenAsync();
        var home = vm.Rows[0];
        await vm.OpenPageAsync("9");
        await vm.MoveAsync(home, 2);
        Assert.DoesNotContain(_server.To(Root), r => r.Method == HttpMethod.Put);
        await vm.ToggleAsync([vm.Rows[1]]);
        await vm.ResetAsync();
        var writes = _server.To(Root).Where(r => r.Method != HttpMethod.Get).ToArray();
        Assert.Equal([HttpMethod.Put, HttpMethod.Delete], writes.Select(r => r.Method));
        Assert.All(writes, r => Assert.Equal(("library", "9"), (r.Query("scope"), r.Query("library_id"))));
        Assert.Empty(_server.To(Tv));
    }

    [Fact]
    public async Task FailedOverridesLeaveRowsVisibleButReadOnly()
    {
        _server.Map(Root, _ => BrowseFakeSilo.Problem(500, "unavailable"));
        var vm = await OpenAsync();
        Assert.False(vm.CanEdit);
        Assert.NotEmpty(vm.Rows);
        await vm.MoveAsync(vm.Rows[1], 0);
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }

    [Fact]
    public async Task AnAmbiguousSaveDoesNotReplayAndMustReadTheAuthoritativeRows()
    {
        _server.Map(Root, r =>
        {
            if (r.Method == HttpMethod.Get)
            {
                return BrowseFakeSilo.Json(Overrides);
            }
            Assert.True(r.Options.TryGetValue(SiloRequestOptions.SingleAttempt, out bool once) && once);
            _server.Map(Settings, Empty);
            throw new IOException("response lost");
        });
        var vm = await OpenAsync();
        await vm.ToggleAsync([vm.Rows[0]]);
        Assert.True(vm.IsError);
        Assert.Empty(vm.Rows);
        Assert.Single(_server.To(Root), r => r.Method == HttpMethod.Put);
        Assert.Equal(2, _server.To(Settings).Count);
    }

    [Fact]
    public async Task AnotherProfileDoesNotInheritAnOpenDialog()
    {
        var vm = await OpenAsync();
        var row = vm.Rows[0];
        _session.ProfileId = "14";
        _session.RaiseChanged();
        await vm.HeroAsync(row);
        Assert.False(vm.Active);
        Assert.Empty(vm.Rows);
        Assert.Empty(vm.Libraries);
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }

    [Fact]
    public async Task PreferencesUseTheProfileScopeAndRejectUnknownSettings()
    {
        const string key = "ui.next_up_mode";
        const string path = "api/v2/settings/values/" + key;
        _server.Map(path, _ => BrowseFakeSilo.NoContent());
        var vm = await OpenAsync();
        await vm.PreferenceAsync("other", "value");
        await vm.PreferenceAsync(key, "unknown");
        await vm.PreferenceAsync(key, "separate");
        await vm.PreferenceAsync(key, null);
        var writes = _server.Requests.Where(r => r.Method != HttpMethod.Get).ToArray();
        Assert.Equal([HttpMethod.Put, HttpMethod.Delete], writes.Select(r => r.Method));
        Assert.All(writes, r => Assert.Equal(("profile", "42", "7"), (r.Query("scope"), r.AsAccount, r.AsProfile)));
        using var body = JsonDocument.Parse(writes[0].Body!);
        Assert.Equal("separate", body.RootElement.GetProperty("value").GetString());
    }

    [Fact]
    public async Task PresetsRespectServerPermissionsAndKeepDefaults()
    {
        var vm = await OpenAsync();
        await vm.LoadRecipesAsync();
        var preset = Assert.Single(vm.Presets);
        Assert.Equal("favorites", preset.Type);
        await vm.AddAsync(preset, new("Top picks", 20, false, preset.Config));
        using var doc = Saved();
        var added = doc.RootElement.GetProperty("overrides").EnumerateArray().Last();
        Assert.True(Guid.TryParse(added.GetProperty("id").GetString(), out _));
        Assert.Equal("random", added.GetProperty("config").GetProperty("order").GetString());
        Assert.Equal(101, added.GetProperty("position").GetInt32());
        Assert.False(For(doc, "second").TryGetProperty("position", out _));
    }
}
