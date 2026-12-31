using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Settings;
using Granary.Core.Overlays;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Settings;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Overlays;

/// <summary>The badges administrators make on the server, on cards and in the settings, as the web's lib/overlays/custom.ts.</summary>
public sealed class CustomOverlaysTests : IDisposable
{
    private const string ConfigPath = "api/v2/settings/overlay-config";
    private const string EffectivePath = "api/v2/settings/values/effective";
    private const string CapabilitiesPath = "api/v2/settings/contract/capabilities";
    private const string PrefsPath = "api/v2/settings/values/ui.card_overlays";
    private const string EnabledPath = "api/v2/settings/values/ui.card_overlays_enabled";
    private const string CustomPath = "api/v2/settings/values/ui.custom_card_overlays";
    private const string Top = "custom:top-250";
    private const string Awards = "custom:awards";
    private const string Supported = """{ "api_version": 1, "manifest_revision": 38, "supports_custom_overlays": true }""";
    private const string OwnPreset = """
        { "items": [ { "key": "ui.card_overlays", "source": "profile", "value": { "version": 2, "preset": "square", "order": [], "items": {} } } ], "revision": 4 }
        """;

    private static readonly string Logo = new string('a', 64) + ".webp";
    private static readonly string Other = new string('b', 64) + ".webp";
    private static readonly string Gone = new string('c', 64) + ".webp";

    private readonly LibraryHarness _harness = new();
    private BadgeSettingsViewModel? _page;

    public CustomOverlaysTests()
    {
        List($$"""
            { "id": "{{Top}}", "slug": "top-250", "name": "IMDb Top 250", "description": "The list", "label": "Top 250", "source": "collection",
              "label_mode": "rank", "default_enabled": true, "default_position": "bottom-left", "default_accent": "#f5c518", "sort_order": 2 }
            """, $$"""
            { "id": "{{Awards}}", "slug": "awards", "name": "Awards", "source": "items", "label_mode": "static", "default_enabled": false,
              "default_position": "right-edge", "image": "{{Logo}}", "sort_order": 1 }
            """);
        Store(null);
        _harness.Answer(CapabilitiesPath, Supported);
        _harness.Answer("api/v2/capabilities/ratings", """{ "state": "available", "sources": [] }""");
        foreach (string path in new[] { PrefsPath, EnabledPath, CustomPath })
        {
            _harness.Silo.On(HttpMethod.Put, path, ScriptedSilo.NoContent());
            _harness.Silo.On(HttpMethod.Delete, path, ScriptedSilo.NoContent());
        }
    }

    public void Dispose() => _page?.Dispose();

    private void List(params string[] definitions) => _harness.Answer(ConfigPath, $$"""
        { "enabled": true, "images": [
            { "ref": "{{Logo}}", "name": "Logo", "url": "/api/v2/overlay-images/{{Logo}}", "width": 200, "height": 100 },
            { "ref": "{{Other}}", "name": "Other", "url": "/api/v2/overlay-images/{{Other}}", "width": 100, "height": 100 } ],
          "custom_overlays": [ {{string.Join(",", definitions)}} ] }
        """);

    private void Store(string? custom) => _harness.Answer(EffectivePath, custom is null
        ? """{ "items": [ { "key": "ui.custom_card_overlays", "source": "default", "value": null } ], "revision": 3 }"""
        : $$"""{ "items": [ { "key": "ui.custom_card_overlays", "source": "profile", "value": {{custom}} } ], "revision": 3 }""");

    private async Task<CardOverlaySettings> StartAsync()
    {
        var overlays = new CardOverlaySettings(_harness.Session, new SettingsApi(_harness.Silo.Http), new CatalogApi(_harness.Silo.Http),
            new ImmediateDispatcher(), _harness.Logs.For<CardOverlaySettings>());
        await overlays.StartAsync();
        return overlays;
    }

    private JsonElement SavedItem(string id) => JsonDocument.Parse(_harness.Silo.SentTo(HttpMethod.Put, CustomPath)[^1].Body!).RootElement
        .GetProperty("value").GetProperty("items").GetProperty(id);

    private static OverlayData On(string id, string? value = null, int? rank = null) => new() { CustomOverlays = [new(id, value, rank)] };

    private static CardBadge? Badge(CardOverlaySettings overlays, OverlayData data) => CardBadges.Resolve(data, overlays.Shown!).SingleOrDefault();

    [Fact]
    public async Task ABadgeOfTheServers_ShowsOnTheTitlesItIsOn()
    {
        var overlays = await StartAsync();

        var badge = Badge(overlays, On(Top, rank: 14));
        Assert.Equal((Top, "TOP 250 #14", OverlayPosition.BottomLeft, "#f5c518"), (badge!.Id, badge.Text, badge.Position, badge.Accent));
        Assert.Equal("TOP 250", Badge(overlays, On(Top))!.Text);
        Assert.Equal("CLASSIC", Badge(overlays, On(Top, "Classic", 14))!.Text);
        Assert.Null(Badge(overlays, On(Awards)));
        Assert.Null(Badge(overlays, On("custom:unknown")));
    }

    [Fact]
    public async Task ABadgeOfOnlyAnImage_IsThatImage_AndSaysItsNameWithoutIt()
    {
        Store($$"""{ "version": 1, "items": { "{{Awards}}": { "enabled": true } } }""");
        var overlays = await StartAsync();

        Assert.Equal((Logo, null), (Badge(overlays, On(Awards))!.ValueImage?.Ref, Badge(overlays, On(Awards))!.Image));
        // With words of its own the image stands beside them.
        var worded = Badge(overlays, On(Awards, "Best Picture"))!;
        Assert.Equal(("BEST PICTURE", Logo, null), (worded.Text, worded.Image?.Ref, worded.ValueImage));
        var lost = Assert.Single(CardBadges.Resolve(On(Awards), overlays.Shown!, new HashSet<string> { Logo }));
        Assert.Equal(("AWARDS", null), (lost.Text, lost.ValueImage));
    }

    [Fact]
    public async Task TheProfilesChanges_GoOnTopOfTheServersBadge()
    {
        Store($$"""
            { "version": 1, "items": {
                "{{Top}}": { "position": "left-edge", "accentColor": null, "valueImages": { "14": "{{Other}}", "3": "{{Gone}}" } },
                "{{Awards}}": { "enabled": true, "accentColor": "#10b981", "image": null } } }
            """);
        var overlays = await StartAsync();

        var top = Badge(overlays, On(Top, rank: 14))!;
        Assert.Equal((OverlayPosition.LeftEdge, null, Other), (top.Position, top.Accent, top.ValueImage?.Ref));
        Assert.Null(Badge(overlays, On(Top, rank: 3))!.ValueImage);
        // Its image was all it had to show.
        Assert.Null(Badge(overlays, On(Awards)));
        Assert.Equal(("OSCAR", "#10b981"), (Badge(overlays, On(Awards, "Oscar"))!.Text, Badge(overlays, On(Awards, "Oscar"))!.Accent));
    }

    [Fact]
    public async Task AnOwnImageDeletedOnTheServer_LeavesTheServersForTheBadge()
    {
        Store($$"""{ "version": 1, "items": { "{{Awards}}": { "enabled": true, "image": "{{Gone}}" } } }""");
        var overlays = await StartAsync();

        Assert.Equal(Logo, Badge(overlays, On(Awards))!.ValueImage?.Ref);
        // The settings still name it, so it can be taken back.
        Assert.Equal(Gone, overlays.Custom.ItemOf(overlays.Custom.Definitions[1]).Image);
    }

    [Fact]
    public async Task TheyComeAfterTheBuiltInBadges_InTheProfilesOrder_WithinThePlacesLimit()
    {
        static string Def(string slug, int order) => $$"""
            { "id": "custom:{{slug}}", "name": "{{slug}}", "label": "{{slug}}", "label_mode": "static",
              "default_enabled": true, "default_position": "top-left", "sort_order": {{order}} }
            """;
        List(Def("a", 1), Def("b", 2), Def("c", 3));
        Store("""{ "version": 1, "items": {}, "order": ["custom:c"] }""");
        var overlays = await StartAsync();
        var data = new OverlayData { CustomOverlays = [new("custom:a"), new("custom:b"), new("custom:c")] };

        Assert.Equal(["C", "A", "B"], CardBadges.Resolve(data, overlays.Shown!).Select(badge => badge.Text));
        Assert.Equal(["4K", "ATMOS", "C"], CardBadges.Resolve(data with { Resolution = "2160p", Audio = "Atmos" }, overlays.Shown!).Select(badge => badge.Text));
    }

    [Fact]
    public async Task TheSettings_ListThemLast_AndSaveOnlyWhatTheProfileChanges()
    {
        var overlays = await StartAsync();
        var page = _page = new BadgeSettingsViewModel(overlays);
        var group = page.Groups[^1];
        var row = group.Rows[0];
        Assert.Equal(("IMDb Top 250", "The list", true, true), (row.Label, row.Description, row.IsEnabled, row.IsDefaultColor));
        Assert.Equal(["IMDb Top 250", "Awards"], group.Rows.Select(shown => shown.Label));
        Assert.False(row.CanShowIcon);
        Assert.True(row.Images.TakesValues);
        Assert.False(page.HasOverride);
        group.ToggleCommand.Execute(null);

        await row.PickPlaceCommand.ExecuteAsync("TopLeft");
        await row.PickColorCommand.ExecuteAsync("#10b981");

        Assert.Equal("""{"position":"top-left","accentColor":"#10b981"}""", SavedItem(Top).GetRawText());
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Put, PrefsPath));
        Assert.Equal((OverlayPosition.TopLeft, "#10b981"), (Badge(overlays, On(Top))!.Position, Badge(overlays, On(Top))!.Accent));
        Assert.True(page.HasOverride);
        Assert.Same(row, page.Groups[^1].Rows[0]);
        Assert.True(page.Groups[^1].IsExpanded);

        await row.PickColorCommand.ExecuteAsync(null);
        Assert.Equal("""{"position":"top-left"}""", SavedItem(Top).GetRawText());
        Assert.Equal("#f5c518", Badge(overlays, On(Top))!.Accent);
    }

    [Fact]
    public async Task TakingTheServersImageAway_IsSavedAsNone_AndAnotherOnesAsItIs()
    {
        Store($$"""{ "version": 1, "items": { "{{Awards}}": { "enabled": true }, "custom:deleted": { "enabled": false } }, "order": ["custom:deleted"] }""");
        var overlays = await StartAsync();
        var images = (_page = new BadgeSettingsViewModel(overlays)).Groups[^1].Rows[1].Images;
        Assert.Equal(Logo, images.Icon.Selected?.Reference);

        images.Icon.Selected = images.Icon.Choices[0];
        await overlays.Working;
        Assert.Equal("""{"enabled":true,"image":null}""", SavedItem(Awards).GetRawText());

        images.Icon.Selected = images.Icon.Choices[2];
        images.NewValue = "Oscar";
        images.NewImage.Selected = images.NewImage.Choices[1];
        images.AddCommand.Execute(null);
        await overlays.Working;

        Assert.Equal($$$"""{"enabled":true,"image":"{{{Other}}}","valueImages":{"Oscar":"{{{Logo}}}"}}""", SavedItem(Awards).GetRawText());
        // A badge deleted on the server takes its changes with it.
        Assert.DoesNotContain("deleted", _harness.Silo.SentTo(HttpMethod.Put, CustomPath)[^1].Body, StringComparison.Ordinal);
        Assert.Equal(Logo, Badge(overlays, On(Awards, "Oscar"))!.ValueImage?.Ref);
    }

    [Fact]
    public async Task Reset_DropsTheChangesToThemToo()
    {
        Store($$"""{ "version": 1, "items": { "{{Top}}": { "enabled": false } } }""");
        var overlays = await StartAsync();
        Assert.True(overlays.HasOverride);
        Assert.Null(Badge(overlays, On(Top)));

        Store(null);
        await overlays.ResetAsync();

        Assert.Single(_harness.Silo.SentTo(HttpMethod.Delete, CustomPath));
        Assert.False(overlays.HasOverride);
        Assert.Equal("TOP 250", Badge(overlays, On(Top))!.Text);
    }

    [Fact]
    public async Task AServerWithoutThem_IsNotAskedForThem()
    {
        _harness.Answer(ConfigPath, """{ "enabled": true, "images": [] }""");
        _harness.Answer(CapabilitiesPath, """{ "api_version": 1, "manifest_revision": 37 }""");
        var overlays = await StartAsync();

        Assert.False(overlays.OffersCustom);
        Assert.DoesNotContain(_harness.Silo.SentTo(HttpMethod.Get, EffectivePath), request => request.Uri.Query.Contains("custom", StringComparison.Ordinal));
        await overlays.ResetAsync();
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Delete, CustomPath));
    }

    [Fact]
    public async Task ChangesThatCannotBeRead_LeaveTheServersBadges_AndOfferNoWayToOverwriteThem()
    {
        _harness.Silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Problem(503, "unavailable"));
        var overlays = await StartAsync();

        Assert.Equal("TOP 250", Badge(overlays, On(Top))!.Text);
        Assert.False(overlays.OffersCustom);
        await overlays.SetCustomAsync(Top, item => item with { Enabled = false });
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Put, CustomPath));

        Store($$"""{ "version": 1, "items": { "{{Top}}": { "enabled": false } } }""");
        await overlays.RefreshAsync();
        Assert.True(overlays.OffersCustom);
        Assert.Null(Badge(overlays, On(Top)));

        // Known once, they stay when a later read fails, but a change could overwrite one made elsewhere meanwhile.
        _harness.Silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Problem(503, "unavailable"));
        await overlays.RefreshAsync();
        Assert.Null(Badge(overlays, On(Top)));
        Assert.False(overlays.OffersCustom);
    }

    [Fact]
    public async Task TheDefaultColour_TakesAStoredNoColourAway_AndAnotherChangeKeepsIt()
    {
        Store($$"""{ "version": 1, "items": { "{{Top}}": { "accentColor": null, "position": "top-left" } } }""");
        var overlays = await StartAsync();

        await overlays.SetCustomAsync(Top, item => item with { Position = OverlayPosition.BottomLeft });
        Assert.Equal(JsonValueKind.Null, overlays.Custom.Prefs.ToJson().GetProperty("items").GetProperty(Top).GetProperty("accentColor").ValueKind);

        await overlays.SetCustomAsync(Top, item => item with { AccentColor = null });
        Assert.False(overlays.Custom.Prefs.ToJson().GetProperty("items").GetProperty(Top).TryGetProperty("accentColor", out _));
    }

    [Fact]
    public async Task AReset_ClearsNothingOfAProfileSwitchedToMeanwhile()
    {
        var saving = new TaskCompletionSource<HttpResponseMessage>();
        _harness.Silo.OnUrl(HttpMethod.Put, CustomPath, (_, _) => saving.Task);
        var overlays = await StartAsync();
        _ = overlays.SetCustomAsync(Top, item => item with { Enabled = false });

        var reset = overlays.ResetAsync();
        _harness.Session.ProfileId = "8";
        saving.SetResult(new HttpResponseMessage(System.Net.HttpStatusCode.NoContent));
        await reset;

        Assert.DoesNotContain(_harness.Silo.Sent, request => request.Method == HttpMethod.Delete);
    }

    [Fact]
    public async Task WhileTheServersBadgesCannotBeRead_ThereIsNoWayToDropAChangeToAnotherOne()
    {
        var overlays = await StartAsync();
        _harness.Silo.On(HttpMethod.Get, ConfigPath, ScriptedSilo.Problem(503, "unavailable"));
        // Made elsewhere since, for a badge that is not known here yet.
        Store($$"""{ "version": 1, "items": { "custom:new": { "enabled": false } } }""");

        await overlays.RefreshAsync();
        await overlays.SetCustomAsync(Top, item => item with { Enabled = false });

        Assert.False(overlays.OffersCustom);
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Put, CustomPath));
        Assert.Equal("TOP 250", Badge(overlays, On(Top))!.Text);
    }

    [Fact]
    public async Task AChange_GoesOutOnlyAsTheProfileItWasMadeFor()
    {
        var overlays = await StartAsync();
        await overlays.SetCustomAsync(Top, item => item with { Position = OverlayPosition.TopLeft });
        await overlays.SetPrefsAsync(overlays.Prefs with { Preset = OverlayPresetId.Square });
        Assert.Equal("7", Assert.Single(_harness.Silo.SentTo(HttpMethod.Put, CustomPath)).AsProfile);
        Assert.Equal("7", Assert.Single(_harness.Silo.SentTo(HttpMethod.Put, PrefsPath)).AsProfile);

        // The server acts as another profile already, before the session says so: nothing failed, and nothing is read again.
        _harness.Silo.OnUrl(HttpMethod.Put, CustomPath, (_, _) => Task.FromException<HttpResponseMessage>(new ProfileChangedException()));
        int reads = _harness.Count(EffectivePath);
        await overlays.SetCustomAsync(Top, item => item with { Enabled = false });
        Assert.Equal(reads, _harness.Count(EffectivePath));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AResetWhoseBadgesCannotBeReadAgain_ShowsTheServersBadges_UnlessItFailedToo(bool isRefused)
    {
        _harness.Answer(EffectivePath, $$"""
            { "items": [
                { "key": "ui.card_overlays", "source": "profile", "value": { "version": 2, "preset": "square", "order": [], "items": {} } },
                { "key": "ui.custom_card_overlays", "source": "profile", "value": { "version": 1, "items": { "{{Top}}": { "enabled": false } } } }
              ], "revision": 4 }
            """);
        var overlays = await StartAsync();
        if (isRefused)
        {
            _harness.Silo.On(HttpMethod.Delete, PrefsPath, ScriptedSilo.Problem(503, "unavailable"));
            _harness.Silo.On(HttpMethod.Delete, CustomPath, ScriptedSilo.Problem(503, "unavailable"));
        }

        _harness.Silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Problem(503, "unavailable"));
        await overlays.ResetAsync();

        Assert.Equal(isRefused, overlays.HasOverride);
        Assert.Equal(isRefused, overlays.Prefs.Preset == OverlayPresetId.Square);
        Assert.Equal(isRefused, Badge(overlays, On(Top)) is null);
    }

    [Fact]
    public async Task AChangeToABuiltInBadgeDuringARead_KeepsTheChangesReadToTheServersOnes()
    {
        var overlays = await StartAsync();
        var release = new TaskCompletionSource();
        _harness.Answer(CapabilitiesPath, LibraryHarness.Held(release, Supported));
        Store($$"""{ "version": 1, "items": { "{{Top}}": { "enabled": false } } }""");

        var reading = overlays.RefreshAsync();
        var saving = overlays.SetPrefsAsync(overlays.Prefs with { Preset = OverlayPresetId.Square });
        release.SetResult();
        await Task.WhenAll(reading, saving);
        await overlays.SetCustomAsync(Top, item => item with { Position = OverlayPosition.TopLeft });

        Assert.Equal(OverlayPresetId.Square, overlays.Shown?.Preset);
        Assert.False(SavedItem(Top).GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task AChangeToAServersBadgeDuringARead_KeepsTheBuiltInOnesRead()
    {
        var overlays = await StartAsync();
        var release = new TaskCompletionSource();
        _harness.Answer(CapabilitiesPath, LibraryHarness.Held(release, Supported));
        _harness.Answer(EffectivePath, OwnPreset);

        var reading = overlays.RefreshAsync();
        var saving = overlays.SetCustomAsync(Top, item => item with { Enabled = false });
        release.SetResult();
        await Task.WhenAll(reading, saving);

        Assert.Equal(OverlayPresetId.Square, overlays.Shown?.Preset);
        Assert.Null(Badge(overlays, On(Top)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reset_FollowsTheChangesRead_AlsoWhenTheBuiltInBadgesAreNot(bool hasOwnPreset)
    {
        if (hasOwnPreset)
        {
            _harness.Answer(EffectivePath, OwnPreset);
        }
        var overlays = await StartAsync();
        Assert.Equal(hasOwnPreset, overlays.HasOverride);

        // Another client changed one of the server's badges, then took the change back.
        await ReadOnlyCustomAsync(overlays, """{ "key": "ui.custom_card_overlays", "source": "profile", "value": { "version": 1, "items": {} } }""");
        Assert.True(overlays.HasOverride);
        await ReadOnlyCustomAsync(overlays, """{ "key": "ui.custom_card_overlays", "source": "default", "value": null }""");
        Assert.Equal(hasOwnPreset, overlays.HasOverride);
    }

    private Task ReadOnlyCustomAsync(CardOverlaySettings overlays, string item)
    {
        var custom = ScriptedSilo.Json(System.Net.HttpStatusCode.OK, $$"""{ "items": [ {{item}} ], "revision": 4 }""");
        var failed = ScriptedSilo.Problem(503, "unavailable");
        _harness.Silo.OnUrl(HttpMethod.Get, EffectivePath, (uri, _) => uri.Query.Contains("custom", StringComparison.Ordinal) ? custom() : failed());
        return overlays.RefreshAsync();
    }

    [Fact]
    public async Task TheSameBadgesReadAgain_AreNotNewOnes()
    {
        Store($$"""{ "version": 1, "items": { "{{Top}}": { "position": "top-left" } } }""");
        var overlays = await StartAsync();
        var (shown, custom) = (overlays.Shown, overlays.Custom);

        await overlays.RefreshAsync();

        Assert.Same(shown, overlays.Shown);
        Assert.Same(custom, overlays.Custom);
    }

    [Fact]
    public void ACard_TakesItsBadgesFromTheTitle()
    {
        var item = JsonSerializer.Deserialize("""
            { "content_id": "m1", "type": "movie", "title": "Film", "custom_overlays": [ { "id": "custom:top-250", "rank": 3 }, { "id": "custom:awards", "value": "Oscar" } ] }
            """, Granary.Core.Api.SiloJsonContext.Default.CatalogItem)!;

        Assert.Equal([new(Top, null, 3), new(Awards, "Oscar")], MediaCardFactory.OverlayOf(item).CustomOverlays);
        Assert.Empty(MediaCardFactory.OverlayOf(item with { CustomOverlays = null! }).CustomOverlays);
    }

    // A row read again keeps the cards that are equal, so an unchanged title must give an equal card.
    [Fact]
    public void ATitleReadAgain_IsTheSameCard_UntilItsBadgesChange()
    {
        static MediaCard Read(string overlays) => MediaCardFactory.ForSection("recently_added", JsonSerializer.Deserialize($$"""
            { "content_id": "m1", "type": "movie", "title": "Film", "custom_overlays": [ {{overlays}} ] }
            """, Granary.Core.Api.SiloJsonContext.Default.CatalogItem)!, new Uri("https://nas.example/silo"));
        const string rank = """{ "id": "custom:top-250", "rank": 3 }""";
        const string award = """{ "id": "custom:awards", "value": "Oscar" }""";
        var card = Read(rank);

        Assert.Equal(card, Read(rank));
        Assert.Equal(card.GetHashCode(), Read(rank).GetHashCode());
        Assert.NotEqual(card, Read("""{ "id": "custom:top-250", "rank": 4 }"""));
        Assert.NotEqual(card, Read(""));
        Assert.NotEqual(Read($"{rank}, {award}"), Read($"{award}, {rank}"));
    }
}
