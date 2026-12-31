using System.Text.Json;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Settings;
using Granary.Core.Overlays;
using Granary.Core.ViewModels.Settings;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Overlays;

/// <summary>The profile's own look and images for badges in the settings, as the web's OverlayLookControls and BadgeImagesControl.</summary>
public sealed class BadgeLookTests : IDisposable
{
    private const string PrefsPath = "api/v2/settings/values/ui.card_overlays";

    private static readonly string Logo = new string('a', 64) + ".webp";
    private static readonly string Other = new string('b', 64) + ".webp";
    private static readonly string Gone = new string('c', 64) + ".webp";

    private readonly LibraryHarness _harness = new();
    private readonly ManualTimeProvider _time = new();
    private CardOverlaySettings? _overlays;
    private BadgeSettingsViewModel? _page;

    public BadgeLookTests()
    {
        _harness.Answer("api/v2/settings/overlay-config", $$"""
            { "enabled": true, "images": [
                { "ref": "{{Logo}}", "name": "4K logo", "url": "/api/v2/overlay-images/{{Logo}}", "width": 200, "height": 100 },
                { "ref": "{{Other}}", "name": "HDR logo", "url": "/api/v2/overlay-images/{{Other}}", "width": 100, "height": 100 } ] }
            """);
        Store("""{ "version": 2, "preset": "classic", "order": [], "items": {} }""");
        Revision(29);
        _harness.Answer("api/v2/capabilities/ratings", """{ "state": "available", "sources": [] }""");
        _harness.Silo.On(HttpMethod.Put, PrefsPath, ScriptedSilo.NoContent());
    }

    public void Dispose() => _page?.Dispose();

    private void Store(string document) => _harness.Answer("api/v2/settings/values/effective",
        $$"""{ "items": [ { "key": "ui.card_overlays", "source": "profile", "value": {{document}} } ], "revision": 3 }""");

    private void Revision(int revision) =>
        _harness.Answer("api/v2/settings/contract/capabilities", $$"""{ "api_version": 1, "manifest_revision": {{revision}} }""");

    private async Task<BadgeSettingsViewModel> OpenAsync()
    {
        _overlays = new CardOverlaySettings(_harness.Session, new SettingsApi(_harness.Silo.Http), new CatalogApi(_harness.Silo.Http),
            new ImmediateDispatcher(), _harness.Logs.For<CardOverlaySettings>());
        await _overlays.StartAsync();
        return _page = new BadgeSettingsViewModel(_overlays, time: _time);
    }

    private IReadOnlyList<SentRequest> Saves => _harness.Silo.SentTo(HttpMethod.Put, PrefsPath);

    private JsonElement Saved => JsonDocument.Parse(Saves[^1].Body!).RootElement.GetProperty("value");

    private static BadgeRowViewModel Row(BadgeSettingsViewModel page, string id) => page.Groups.SelectMany(group => group.Rows).Single(row => row.Id == id);

    private async Task PickAsync(SettingsChoice choice)
    {
        choice.PickCommand.Execute(null);
        await _overlays!.Working;
    }

    [Fact]
    public async Task AChoice_IsSavedOnTopOfTheStyle_AndStyleDefaultTakesItBack()
    {
        var look = (await OpenAsync()).Look;
        Assert.True(look.IsSupported);
        Assert.False(look.HasChanges);
        Assert.True(look.Shapes[0].IsSelected);

        await PickAsync(look.Shapes[1]);
        await PickAsync(look.Letters[2]);

        Assert.True(look.HasChanges);
        Assert.Equal([false, true, false, false], look.Shapes.Select(choice => choice.IsSelected));
        Assert.Equal("""{"shape":"pill","uppercase":false}""", Saved.GetProperty("style").GetRawText());

        await PickAsync(look.Shapes[0]);
        await PickAsync(look.Letters[0]);

        Assert.False(look.HasChanges);
        Assert.False(Saved.TryGetProperty("style", out _));
    }

    [Fact]
    public async Task ABorder_IsItsWidthAndColourTogether()
    {
        var look = (await OpenAsync()).Look;

        await PickAsync(look.Borders[3]);
        Assert.Equal("""{"borderWidth":2,"borderColor":"#FFFFFFB3"}""", Saved.GetProperty("style").GetRawText());

        await PickAsync(look.Borders[1]);
        Assert.Equal("""{"borderWidth":0}""", Saved.GetProperty("style").GetRawText());
        Assert.Equal([false, true, false, false], look.Borders.Select(choice => choice.IsSelected));
    }

    [Fact]
    public async Task AColour_IsSaved_AndShowsPickedInAnyCase()
    {
        Store("""{ "version": 2, "preset": "classic", "style": { "textColor": "#f5c518" }, "order": [], "items": {} }""");
        var look = (await OpenAsync()).Look;
        Assert.True(look.TextColors.Single(swatch => swatch.Hex == "#F5C518").Choice.IsSelected);
        Assert.False(look.DefaultText.IsSelected);

        await PickAsync(look.Fills[0].Choice);

        Assert.Equal("""{"textColor":"#f5c518","background":"#000000B3"}""", Saved.GetProperty("style").GetRawText());
    }

    [Fact]
    public async Task ADraggedSize_IsSavedOnce_WhenItRests()
    {
        var look = (await OpenAsync()).Look;

        look.Size = 1.1;
        _time.Advance(BadgeLookViewModel.SizeSettles / 2);
        look.Size = 1.25;
        _time.Advance(BadgeLookViewModel.SizeSettles / 2);
        Assert.Empty(Saves);
        Assert.Equal("125%", look.SizeText);

        _time.Advance(BadgeLookViewModel.SizeSettles / 2);
        await look.Settling;
        await _overlays!.Working;

        Assert.Equal(1.25, Assert.Single(Saves).Body is { } body
            ? JsonDocument.Parse(body).RootElement.GetProperty("value").GetProperty("style").GetProperty("size").GetDouble()
            : 0);
    }

    [Fact]
    public async Task ASizeStillWaiting_GoesWithTheNextChange_AndWithTheClosedPage()
    {
        var page = await OpenAsync();

        page.Look.Size = 1.5;
        Row(page, "year").IsEnabled = true;
        await _overlays!.Working;

        Assert.Equal(1.5, Saved.GetProperty("style").GetProperty("size").GetDouble());
        Assert.True(Saved.GetProperty("items").GetProperty("year").GetProperty("enabled").GetBoolean());

        page.Look.Size = 1;
        page.Dispose();
        await _overlays.Working;

        Assert.False(Saved.TryGetProperty("style", out _));
    }

    [Fact]
    public async Task Reset_DropsTheWholeLook_AndKeepsTheStyleAndBadges()
    {
        Store("""{ "version": 2, "preset": "band", "style": { "size": 1.2, "glow": true }, "order": [], "items": { "year": { "enabled": true, "position": "bottom-left" } } }""");
        var look = (await OpenAsync()).Look;
        Assert.Equal(1.2, look.Size);

        look.ResetCommand.Execute(null);
        await _overlays!.Working;

        Assert.Equal(1, look.Size);
        Assert.False(look.HasChanges);
        Assert.False(Saved.TryGetProperty("style", out _));
        Assert.Equal("band", Saved.GetProperty("preset").GetString());
        Assert.True(Saved.GetProperty("items").GetProperty("year").GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task ResettingTheBadges_DropsASizeThatStillWaits()
    {
        _harness.Silo.On(HttpMethod.Delete, PrefsPath, ScriptedSilo.NoContent());
        _harness.Silo.On(HttpMethod.Delete, "api/v2/settings/values/ui.card_overlays_enabled", ScriptedSilo.NoContent());
        var page = await OpenAsync();
        page.Look.Size = 1.5;

        await page.ResetCommand.ExecuteAsync(null);
        _time.Advance(BadgeLookViewModel.SizeSettles);
        await page.Look.Settling;

        Assert.Empty(Saves);
        Assert.Equal(1, page.Look.Size);
    }

    [Fact]
    public async Task AChange_KeepsWhatANewerWebSetInTheLook()
    {
        Store("""{ "version": 2, "preset": "classic", "style": { "size": 1.2, "glow": true }, "order": [], "items": {} }""");
        var look = (await OpenAsync()).Look;

        await PickAsync(look.Shadows[2]);

        Assert.Equal("""{"size":1.2,"glow":true,"shadow":false}""", Saved.GetProperty("style").GetRawText());
    }

    [Fact]
    public async Task AnOlderServer_IsOfferedNeitherLookNorImagesNorTheSides()
    {
        Revision(24);
        var page = await OpenAsync();

        Assert.False(page.Look.IsSupported);
        Assert.False(Row(page, "resolution").Images.IsShown);
        Assert.False(Row(page, "resolution").OffersSides);
    }

    [Fact]
    public async Task AnImage_TakesTheIconsPlace_UntilTheBuiltInIconIsPicked()
    {
        var images = Row(await OpenAsync(), "resolution").Images;
        Assert.True(images.IsShown);
        Assert.Equal(["Built-in icon", "4K logo", "HDR logo"], images.Icon.Choices.Select(choice => choice.Name));
        Assert.Null(images.Icon.Selected?.Reference);

        images.Icon.Selected = images.Icon.Choices[1];
        await _overlays!.Working;
        Assert.Equal(Logo, Saved.GetProperty("items").GetProperty("resolution").GetProperty("image").GetString());

        images.Icon.Selected = images.Icon.Choices[0];
        await _overlays.Working;
        Assert.False(Saved.GetProperty("items").GetProperty("resolution").TryGetProperty("image", out _));
    }

    [Fact]
    public async Task AnImageForAValue_IsAdded_Changed_AndRemoved()
    {
        var images = Row(await OpenAsync(), "resolution").Images;
        Assert.Equal(["2160p", "1080p", "720p", "480p"], images.Suggestions);

        images.NewValue = " 2160p ";
        Assert.False(images.AddCommand.CanExecute(null));
        images.NewImage.Selected = images.NewImage.Choices[1];
        Assert.True(images.AddCommand.CanExecute(null));
        images.AddCommand.Execute(null);
        await _overlays!.Working;

        var row = Assert.Single(images.Values);
        Assert.Equal(("2160p", Logo), (row.Value, row.Image.Selected?.Reference));
        Assert.Equal($$"""{"2160p":"{{Logo}}"}""", Saved.GetProperty("items").GetProperty("resolution").GetProperty("valueImages").GetRawText());
        Assert.Equal(("", null, false), (images.NewValue, images.NewImage.Selected?.Reference, images.AddCommand.CanExecute(null)));
        Assert.Equal(["1080p", "720p", "480p"], images.Suggestions);

        row.Image.Selected = row.Image.Choices[2];
        await _overlays.Working;
        Assert.Same(row, Assert.Single(images.Values));
        Assert.Equal($$"""{"2160p":"{{Other}}"}""", Saved.GetProperty("items").GetProperty("resolution").GetProperty("valueImages").GetRawText());

        row.RemoveCommand.Execute(null);
        await _overlays.Working;
        Assert.Empty(images.Values);
        Assert.False(Saved.GetProperty("items").GetProperty("resolution").TryGetProperty("valueImages", out _));
    }

    [Fact]
    public async Task AnImageTheServerNoLongerHas_CanStillBeTakenBack()
    {
        Store($$"""{ "version": 2, "preset": "classic", "order": [], "items": { "year": { "enabled": true, "position": "bottom-left", "image": "{{Gone}}" } } }""");
        var images = Row(await OpenAsync(), "year").Images;

        Assert.Equal(("Removed image", Gone), (images.Icon.Selected?.Name, images.Icon.Selected?.Reference));
        Assert.False(images.TakesValues);
    }

    [Fact]
    public async Task Suggestions_NarrowAsAValueIsTyped()
    {
        var images = Row(await OpenAsync(), "audio").Images;

        images.Suggest("dts");
        Assert.Equal(["DTS-HD", "DTS"], images.Suggestions);

        // Going down the list writes each into the box; the list stays to go on in.
        images.NewValue = "DTS-HD";
        Assert.Equal(["DTS-HD", "DTS"], images.Suggestions);
    }

    [Fact]
    public async Task ThePreview_ShowsASampleOfEachKind_AndRequestedOnlyWhereItsBadgeExists()
    {
        await OpenAsync();
        using var preview = new BadgePreviewViewModel(_overlays!);
        Assert.Equal(["Movie", "Show", "Requested"], preview.Samples.Select(choice => choice.Label));
        Assert.True(preview.Card.IsWatched);

        preview.Samples[2].PickCommand.Execute(null);
        Assert.Equal("Downloading 43%", preview.Card.Overlay?.RequestStatus);

        Revision(14);
        await _overlays!.RefreshAsync();

        Assert.Equal(["Movie", "Show"], preview.Samples.Select(choice => choice.Label));
        Assert.Equal((true, "Northern Lights"), (preview.Samples[0].IsSelected, preview.Card.Title));
    }
}
