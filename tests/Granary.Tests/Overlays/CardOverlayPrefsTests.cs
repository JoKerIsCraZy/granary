using System.Text.Json;
using Granary.Core.Overlays;

namespace Granary.Tests.Overlays;

/// <summary>The profile's badge document, read and written as the web's (lib/overlays/schema.ts).</summary>
public sealed class CardOverlayPrefsTests
{
    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    [Fact]
    public void AVersion2Document_IsRead_AndEveryOtherBadgeKeepsItsDefault()
    {
        var prefs = CardOverlayPrefs.Parse(Json("""
            { "version": 2, "preset": "pill", "order": ["rating_imdb", "nonsense"],
              "items": { "rating_imdb": { "enabled": true, "position": "bottom-left", "accentColor": "#3b82f6", "showIcon": false } } }
            """));

        Assert.Equal(OverlayPresetId.Pill, prefs.Preset);
        Assert.Equal(["rating_imdb"], prefs.Order);
        Assert.Equal(new OverlayItemConfig(true, OverlayPosition.BottomLeft, "#3b82f6", false), prefs.ItemOf("rating_imdb"));
        Assert.Equal(new OverlayItemConfig(true, OverlayPosition.TopLeft), prefs.ItemOf("resolution"));
    }

    [Fact]
    public void TheLegacyString_AndAVersion1Map_AreRead()
    {
        var text = CardOverlayPrefs.Parse(Json("""
            "{\"version\":2,\"preset\":\"square\",\"order\":[],\"items\":{}}"
            """));
        var version1 = CardOverlayPrefs.Parse(Json("""{ "year": { "enabled": true, "position": "top-right" } }"""));

        Assert.Equal(OverlayPresetId.Square, text.Preset);
        Assert.Equal(OverlayPresetId.Classic, version1.Preset);
        // That corner is the watch status's now: a badge from there moves to the edge on its side.
        Assert.Equal(new OverlayItemConfig(true, OverlayPosition.RightEdge), version1.ItemOf("year"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    public void NothingOrSomethingMalformed_IsTheDefault(string? json)
    {
        Assert.Same(CardOverlayPrefs.Default, CardOverlayPrefs.ParseText(json));
    }

    [Fact]
    public void WritingAndReadingAgain_KeepsEveryChoice()
    {
        var prefs = (CardOverlayPrefs.Default with { Preset = OverlayPresetId.Vibrant, Order = ["year"] })
            .With("year", new OverlayItemConfig(true, OverlayPosition.BottomRight, "#ec4899", true));

        var json = prefs.ToJson();
        var again = CardOverlayPrefs.Parse(json);

        Assert.Equal(2, json.GetProperty("version").GetInt32());
        Assert.Equal("vibrant", json.GetProperty("preset").GetString());
        Assert.Equal("bottom-right", json.GetProperty("items").GetProperty("year").GetProperty("position").GetString());
        Assert.Equal(prefs.ItemOf("year"), again.ItemOf("year"));
        Assert.Equal(prefs.Order, again.Order);
    }

    [Fact]
    public void AnotherClientsChoice_ForAnIdGranaryDoesNotDraw_IsKept()
    {
        var prefs = CardOverlayPrefs.Parse(Json("""
            { "version": 2, "preset": "classic", "order": [], "items": { "imdb_top_250": { "enabled": true, "position": "top-left" } } }
            """));

        var written = prefs.ToJson().GetProperty("items").GetProperty("imdb_top_250");

        Assert.True(written.GetProperty("enabled").GetBoolean());
    }

    private const string NewerWeb = """
        {
          "version": 2, "preset": "neon", "style": { "size": 1.25, "background": "#112233cc", "glow": 3 },
          "order": ["imdb_top_250_tv", "year", "resolution"],
          "items": {
            "year": { "enabled": true, "position": "middle", "accentColor": "#ec4899" },
            "resolution": { "enabled": true, "position": "top-left", "valueImages": { "4K": "aa.webp" }, "image": "bb.webp" },
            "resolution_hdr_audio": { "enabled": false, "position": "right-edge" },
            "imdb_top_250_tv": { "enabled": true, "position": "bottom-left", "image": "cc.webp" }
          }
        }
        """;

    private static JsonElement Saved(CardOverlayPrefs prefs) => prefs.ToJson();

    [Fact]
    public void WhatANewerWebStored_IsWrittenBackAsItCame()
    {
        var saved = Saved(CardOverlayPrefs.ParseText(NewerWeb).With("audio", new OverlayItemConfig(false, OverlayPosition.TopLeft)));

        Assert.Equal("neon", saved.GetProperty("preset").GetString());
        Assert.Equal("""{"size":1.25,"background":"#112233cc","glow":3}""", Compact(saved.GetProperty("style")));
        Assert.Equal(["imdb_top_250_tv", "year", "resolution"], saved.GetProperty("order").EnumerateArray().Select(id => id.GetString()));
        var items = saved.GetProperty("items");
        Assert.Equal("middle", items.GetProperty("year").GetProperty("position").GetString());
        Assert.Equal("""{"4K":"aa.webp"}""", Compact(items.GetProperty("resolution").GetProperty("valueImages")));
        Assert.Equal("bb.webp", items.GetProperty("resolution").GetProperty("image").GetString());
        Assert.Equal("right-edge", items.GetProperty("resolution_hdr_audio").GetProperty("position").GetString());
        Assert.Equal("""{"enabled":true,"position":"bottom-left","image":"cc.webp"}""", Compact(items.GetProperty("imdb_top_250_tv")));
        Assert.False(items.GetProperty("audio").GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public void WhatGranaryDoesNotDraw_ComesOutAsBefore()
    {
        var prefs = CardOverlayPrefs.ParseText(NewerWeb);

        // The badge in the registry's corner, the badges in the classic style.
        Assert.Equal(OverlayPresetId.Classic, prefs.Preset);
        Assert.Contains(prefs.OrderedFor(OverlayPosition.BottomLeft), def => def.Id == "year");
        Assert.True(prefs.SameAs(CardOverlayPrefs.Parse(prefs.ToJson())));
    }

    private const string Styled = """
        {
          "version": 2, "preset": "band", "style": { "size": 1.25, "shape": "square", "borderWidth": 9, "textColor": "red", "shadow": false },
          "order": ["availability", "year", "resolution"],
          "items": {
            "year": { "enabled": true, "position": "left-edge" },
            "network": { "enabled": true, "position": "top-right" },
            "availability": { "enabled": true, "position": "bottom-left" },
            "resolution": {
              "enabled": true, "position": "top-left", "image": "00000000000000000000000000000000000000000000000000000000000000aa.webp",
              "valueImages": { "2160p": "00000000000000000000000000000000000000000000000000000000000000bb.webp", "720p": "../secret" }
            }
          }
        }
        """;

    [Fact]
    public void EdgesStylesAndImages_AreRead_AndAWrongFieldLeftOut()
    {
        var prefs = CardOverlayPrefs.ParseText(Styled);

        Assert.Equal(OverlayPresetId.Band, prefs.Preset);
        Assert.Equal(new OverlayStyle(Size: 1.25, Shape: OverlayShape.Square, Shadow: false), prefs.Style);
        Assert.Equal(OverlayPosition.LeftEdge, prefs.ItemOf("year").Position);
        Assert.Equal(OverlayPosition.RightEdge, prefs.ItemOf("network").Position);
        Assert.EndsWith("aa.webp", prefs.ItemOf("resolution").Image, StringComparison.Ordinal);
        Assert.Equal(["2160p"], prefs.ItemOf("resolution").ValueImages!.Keys);
        // As the web saves it, under the edge's name; the style and images as they came.
        var saved = Saved(prefs.ForServer(25, new HashSet<string>()));
        Assert.Equal("right-edge", saved.GetProperty("items").GetProperty("network").GetProperty("position").GetString());
        Assert.Equal(9, saved.GetProperty("style").GetProperty("borderWidth").GetInt32());
        Assert.Equal("../secret", saved.GetProperty("items").GetProperty("resolution").GetProperty("valueImages").GetProperty("720p").GetString());
    }

    [Fact]
    public void AChangeOfTheStyle_LeavesTheFieldsItDoesNotName_AsTheyWereStored()
    {
        var prefs = CardOverlayPrefs.ParseText(Styled).WithStyle(style => style with { Size = null, Shape = OverlayShape.Pill, TextColor = "#FFFFFF" });

        var style = Saved(prefs).GetProperty("style");
        Assert.Equal(new OverlayStyle(Shape: OverlayShape.Pill, Shadow: false, TextColor: "#FFFFFF"), prefs.Style);
        Assert.False(style.TryGetProperty("size", out _));
        Assert.Equal("pill", style.GetProperty("shape").GetString());
        Assert.Equal("#FFFFFF", style.GetProperty("textColor").GetString());
        // No width Granary draws.
        Assert.Equal(9, style.GetProperty("borderWidth").GetInt32());
        var last = prefs.WithStyle(_ => OverlayStyle.None);
        Assert.Null(last.Style);
        // Something is left that Reset can take back.
        Assert.True(last.HasStyle);
        Assert.False(last.WithoutStyle().HasStyle);
        Assert.Equal("""{"borderWidth":9}""", Compact(Saved(last).GetProperty("style")));
        Assert.False(Saved(last.WithoutStyle()).TryGetProperty("style", out _));
    }

    [Fact]
    public void AnImageForOneValue_LeavesTheOthersAsTheyWereStored()
    {
        var item = CardOverlayPrefs.ParseText(Styled).ItemOf("resolution");

        var images = Saved(CardOverlayPrefs.Default.With("resolution", item.WithValueImage("1080p", "new.webp").WithValueImage("2160p", null)))
            .GetProperty("items").GetProperty("resolution").GetProperty("valueImages");

        Assert.Equal("""{"720p":"../secret","1080p":"new.webp"}""", Compact(images));
    }

    [Fact]
    public void AServerFromBeforeTheEdgesAndStyles_IsSentNoneOfThem()
    {
        var saved = Saved(CardOverlayPrefs.ParseText(Styled).ForServer(24, new HashSet<string>()));

        Assert.Equal("classic", saved.GetProperty("preset").GetString());
        Assert.False(saved.TryGetProperty("style", out _));
        Assert.Equal(["year", "resolution"], saved.GetProperty("order").EnumerateArray().Select(id => id.GetString()));
        var items = saved.GetProperty("items");
        // A side as the corner over it.
        Assert.Equal("top-left", items.GetProperty("year").GetProperty("position").GetString());
        Assert.Equal("top-right", items.GetProperty("network").GetProperty("position").GetString());
        Assert.False(items.GetProperty("resolution").TryGetProperty("image", out _));
        Assert.False(items.TryGetProperty("availability", out _));
    }

    [Fact]
    public void WhileTheRevisionIsUnknown_EdgesAndStylesGoToAServerThatStoredThem()
    {
        var prefs = CardOverlayPrefs.ParseText(Styled);

        Assert.True(CardOverlayPrefs.StoresStyles(Json(Styled)));
        // A style newer than Granary came after these.
        Assert.True(CardOverlayPrefs.StoresStyles(Json("""{ "version": 2, "preset": "neon", "order": [], "items": {} }""")));
        Assert.False(CardOverlayPrefs.StoresStyles(CardOverlayPrefs.Default.ForServer(24, new HashSet<string>()).ToJson()));
        Assert.Equal("band", Saved(prefs.ForServer(null, new HashSet<string>(), storedStyles: true)).GetProperty("preset").GetString());
        Assert.Equal("classic", Saved(prefs.ForServer(null, new HashSet<string>())).GetProperty("preset").GetString());
    }

    private static string Compact(JsonElement value) => JsonSerializer.Serialize(value);

    [Fact]
    public void AServer_IsSentOnlyTheIdsItsManifestKnows()
    {
        var prefs = CardOverlayPrefs.Default;

        var older = prefs.ForServer(manifestRevision: 12, storedIds: new HashSet<string>());
        var newer = prefs.ForServer(manifestRevision: 15, storedIds: new HashSet<string>());
        var unknown = prefs.ForServer(manifestRevision: null, storedIds: new HashSet<string> { "advisory_age" });

        Assert.DoesNotContain("advisory_age", older.Items.Keys);
        Assert.DoesNotContain("request_status", older.Items.Keys);
        Assert.Contains("request_status", newer.Items.Keys);
        Assert.Contains("advisory_age", unknown.Items.Keys);
        Assert.DoesNotContain("request_status", unknown.Items.Keys);
        Assert.Contains("resolution", older.Items.Keys);
    }
}
