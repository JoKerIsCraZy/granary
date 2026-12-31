using System.Text.Json;

namespace Granary.Core.Overlays;

/// <summary>The badge styles, as the web's presets.</summary>
public enum OverlayPresetId
{
    Minimal,
    Classic,
    Vibrant,
    Pill,
    Square,
    Plate,
    Band,
}

/// <summary>One badge's choice: shown or not, where, its colour ("#f5c518") and whether it shows its icon.</summary>
public sealed record OverlayItemConfig(bool Enabled, OverlayPosition Position, string? AccentColor = null, bool? ShowIcon = null)
{
    /// <summary>
    /// The place to store when it is not <see cref="Position"/>'s own name: one Granary does not know, written back until the
    /// viewer picks another (Granary draws the badge in <see cref="Position"/> meanwhile), or the one an older server takes.
    /// </summary>
    public string? StoredPosition { get; init; }

    /// <summary>The uploaded image in the badge's icon's place, by reference (<see cref="OverlayImage.Ref"/>).</summary>
    public string? Image { get; init; }

    /// <summary>The uploaded images that replace the whole badge, by the value they stand for (<see cref="OverlayDef.GetValueKey"/>).</summary>
    public IReadOnlyDictionary<string, string>? ValueImages { get; init; }

    /// <summary>
    /// What else the badge's entry holds, and its images as they were stored: a JSON object as text, written back as it came.
    /// </summary>
    public string? Kept { get; init; }

    /// <summary>The badge with another image in its icon's place, or none.</summary>
    public OverlayItemConfig WithImage(string? reference) => reference == Image ? this : this with
    {
        Image = reference,
        Kept = KeptMembers.With(Kept, "image", reference is null ? null : writer => writer.WriteStringValue(reference)),
    };

    /// <summary>The badge with an image that stands for the whole of it while it says <paramref name="value"/>, or none for it.</summary>
    public OverlayItemConfig WithValueImage(string value, string? reference)
    {
        if (reference == ValueImages?.GetValueOrDefault(value))
        {
            return this;
        }
        // In the order they were added, as the settings list them.
        var images = (ValueImages ?? new Dictionary<string, string>()).ToList();
        int known = images.FindIndex(image => image.Key == value);
        if (known >= 0)
        {
            images.RemoveAt(known);
        }
        if (reference is not null)
        {
            images.Insert(known >= 0 ? known : images.Count, new(value, reference));
        }
        // Only this value's entry changes: one Granary could not read stays as it was stored.
        string? stored = KeptMembers.With(KeptMembers.ObjectOf(Kept, "valueImages"), value, reference is null ? null : writer => writer.WriteStringValue(reference));
        return this with
        {
            ValueImages = images.Count > 0 ? images.ToDictionary(StringComparer.Ordinal) : null,
            Kept = KeptMembers.WithObject(Kept, "valueImages", stored),
        };
    }
}

/// <summary>
/// The profile's badges, as the web stores them in <c>ui.card_overlays</c> (<c>lib/overlays/schema.ts</c>, version 2): a
/// style, an order, and every badge's choice. Reading takes the stored object, the legacy JSON string, a version-1 flat
/// map, or anything malformed, and always ends with every badge set. A version-2 document keeps what Granary does not draw
/// (badges, places, a style and members of a newer web), since a save replaces the whole document and would take those
/// choices away on every client (silo-server <c>docs/architecture/card-overlays.md</c>).
/// </summary>
public sealed record CardOverlayPrefs(OverlayPresetId Preset, IReadOnlyList<string> Order, IReadOnlyDictionary<string, OverlayItemConfig> Items)
{
    // The settings manifest whose schema first takes the edges, the presets plate and band, the style and uploaded images.
    private const int StylesManifest = 25;

    // As many images for values as the settings contract takes on one badge, and as long a value.
    internal const int MostValueImages = 32;
    internal const int LongestValue = 64;

    private static readonly IReadOnlyDictionary<string, string> NoItems = new Dictionary<string, string>();
    internal static readonly IReadOnlyDictionary<string, OverlayImage> NoImages = new Dictionary<string, OverlayImage>();

    /// <summary>
    /// The stored preset when Granary has none of that name, written back until the viewer picks a style; the badges are drawn
    /// as <see cref="Preset"/> meanwhile.
    /// </summary>
    public string? StoredPreset { get; init; }

    /// <summary>The profile's changes on top of <see cref="Preset"/>; null for none.</summary>
    public OverlayStyle? Style { get; init; }

    /// <summary>
    /// The images the server lists, by reference, for the cards to draw (<see cref="CardOverlaySettings.Shown"/>); no part of
    /// the stored document.
    /// </summary>
    public IReadOnlyDictionary<string, OverlayImage> Images { get; init; } = NoImages;

    /// <summary>The badges administrators made that cards draw, as <see cref="Images"/> no part of the stored document.</summary>
    public IReadOnlyList<CustomBadge> Custom { get; init; } = [];

    /// <summary>
    /// The document's other members, and its <c>style</c> as it was stored: a JSON object as text, written back as it came.
    /// </summary>
    public string? Kept { get; init; }

    /// <summary>The entries of badges Granary does not know, as JSON text by id, written back as they came.</summary>
    public IReadOnlyDictionary<string, string> KeptItems { get; init; } = NoItems;

    /// <summary>Every badge as it starts, in the classic style: what a profile without a choice and a server without defaults shows.</summary>
    public static CardOverlayPrefs Default { get; } = new(OverlayPresetId.Classic, [], BuildItems(null));

    private static readonly OverlayItemConfig PassthroughBase = new(false, OverlayPosition.RightEdge);

    public OverlayItemConfig ItemOf(string id) => Items.TryGetValue(id, out var item) ? item
        : OverlayRegistry.Find(id) is { } def ? new(def.DefaultEnabled, def.DefaultPosition) : PassthroughBase;

    public CardOverlayPrefs With(string id, OverlayItemConfig item)
    {
        var items = new Dictionary<string, OverlayItemConfig>(Items, StringComparer.Ordinal) { [id] = item };
        return this with { Items = items };
    }

    /// <summary>
    /// The badges with the profile's own changes to their style as <paramref name="change"/> leaves them; none left is no style.
    /// What the stored style holds besides them, or in a field Granary could not read, stays.
    /// </summary>
    public CardOverlayPrefs WithStyle(Func<OverlayStyle, OverlayStyle> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var before = Style ?? OverlayStyle.None;
        var next = change(before);
        return next == before ? this : this with
        {
            Style = next == OverlayStyle.None ? null : next,
            Kept = KeptMembers.WithObject(Kept, "style", next.Stored(KeptMembers.ObjectOf(Kept, "style"), before)),
        };
    }

    /// <summary>A style is stored on top of <see cref="Preset"/>, be it only in fields Granary does not draw.</summary>
    public bool HasStyle => Style is not null || KeptMembers.Has(Kept, "style");

    /// <summary>The badges in <see cref="Preset"/> as it is.</summary>
    public CardOverlayPrefs WithoutStyle() => this with { Style = null, Kept = KeptMembers.With(Kept, "style", null) };

    /// <summary>
    /// The combined badge that already says what <paramref name="id"/> would and stands in for it, the widest first; null when
    /// the badge shows. The separate ones come back when the combined one goes.
    /// </summary>
    public string? SuppressedBy(string id) =>
        id is "resolution" or "hdr" or "audio" or "resolution_hdr" && ItemOf("resolution_hdr_audio").Enabled ? "resolution_hdr_audio"
        : id is "resolution" or "hdr" && ItemOf("resolution_hdr").Enabled ? "resolution_hdr"
        : null;

    /// <summary>The shown badges of a place, in the profile's order, unranked ones after in the registry's.</summary>
    public IReadOnlyList<OverlayDef> OrderedFor(OverlayPosition position)
    {
        var shown = OverlayRegistry.All.Where(def => ItemOf(def.Id) is { Enabled: true } item && item.Position == position && SuppressedBy(def.Id) is null);
        if (Order.Count == 0)
        {
            return [.. shown];
        }
        var rank = Order.Select((id, index) => (id, index)).GroupBy(p => p.id).ToDictionary(g => g.Key, g => g.First().index, StringComparer.Ordinal);
        return [.. shown.OrderBy(def => rank.GetValueOrDefault(def.Id, 999))];
    }

    /// <summary>
    /// What a server can store: it refuses the whole document over one id it does not know, so ids newer than its settings
    /// manifest go (or, while its revision is unknown, every id it has not stored itself). A server from before the edges and
    /// styles gets the document without them, a side as the corner over it, as the web's <c>overlayPrefsForServer</c>.
    /// </summary>
    /// <param name="storedStyles">The server's own document has an edge or a style (<see cref="StoresStyles"/>), so it takes them.</param>
    public CardOverlayPrefs ForServer(int? manifestRevision, IReadOnlySet<string> storedIds, bool storedStyles = false)
    {
        bool Supported(string id) => IsSupportedBy(id, manifestRevision, storedIds);
        var items = Items.Where(pair => Supported(pair.Key));
        if (manifestRevision is null ? storedStyles : SupportsStyles(manifestRevision))
        {
            return this with
            {
                Order = [.. Order.Where(Supported)],
                Items = items.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
            };
        }
        return this with
        {
            Preset = Preset is OverlayPresetId.Plate or OverlayPresetId.Band ? OverlayPresetId.Classic : Preset,
            StoredPreset = null,
            Style = null,
            Kept = null,
            KeptItems = NoItems,
            Order = [.. Order.Where(id => OverlayRegistry.IsKnown(id) && Supported(id))],
            Items = items.ToDictionary(pair => pair.Key, pair => ForOlderServer(pair.Value), StringComparer.Ordinal),
        };
    }

    private static OverlayItemConfig ForOlderServer(OverlayItemConfig item) => item with
    {
        StoredPosition = item.Position switch
        {
            OverlayPosition.LeftEdge => "top-left",
            OverlayPosition.RightEdge => "top-right",
            _ => null,
        },
        Image = null,
        ValueImages = null,
        Kept = null,
    };

    /// <summary>The same choices, whatever holds them: the record itself compares its lists and items by reference.</summary>
    public bool SameAs(CardOverlayPrefs other) =>
        other is not null && (ReferenceEquals(this, other) || ToJson().GetRawText() == other.ToJson().GetRawText());

    /// <summary>The server's settings manifest is known to have the edges, the presets plate and band, the style and images.</summary>
    public static bool SupportsStyles(int? manifestRevision) => manifestRevision >= StylesManifest;

    /// <summary>The server can store the id: its settings manifest has it, or, while that is unknown, it stored it before.</summary>
    public static bool IsSupportedBy(string id, int? manifestRevision, IReadOnlySet<string> storedIds) =>
        OverlayRegistry.Find(id)?.IntroducedInManifest is not { } since
        || (manifestRevision is { } revision ? revision >= since : storedIds.Contains(id));

    public static CardOverlayPrefs Parse(JsonElement? raw)
    {
        if (raw is not { } value || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return Default;
        }
        if (value.ValueKind == JsonValueKind.String)
        {
            try
            {
                using var document = JsonDocument.Parse(value.GetString() ?? "");
                return Parse(document.RootElement.Clone());
            }
            catch (JsonException)
            {
                return Default;
            }
        }
        if (value.ValueKind != JsonValueKind.Object)
        {
            return Default;
        }
        if (!LooksLikeVersion2(value))
        {
            // Version 1: a flat map of id to { enabled, position }.
            return new(OverlayPresetId.Classic, [], BuildItems(value));
        }
        string? stored = value.TryGetProperty("preset", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        var preset = PresetOf(stored);
        var items = value.TryGetProperty("items", out var i) && i.ValueKind == JsonValueKind.Object ? i : (JsonElement?)null;
        IReadOnlyDictionary<string, string> kept = items?.EnumerateObject()
            .Where(entry => entry.Value.ValueKind == JsonValueKind.Object && !OverlayRegistry.IsKnown(entry.Name))
            .GroupBy(entry => entry.Name, StringComparer.Ordinal)
            .ToDictionary(entries => entries.Key, entries => entries.Last().Value.GetRawText(), StringComparer.Ordinal) ?? NoItems;
        // A newer web ranks its badges too; a name without an entry is no badge.
        IReadOnlyList<string> order = value.TryGetProperty("order", out var o) && o.ValueKind == JsonValueKind.Array
            ? [.. o.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)
                .Where(id => OverlayRegistry.IsKnown(id) || kept.ContainsKey(id))]
            : [];
        return new(preset ?? OverlayPresetId.Classic, order, BuildItems(items))
        {
            StoredPreset = preset is null ? stored : null,
            Style = value.TryGetProperty("style", out var style) ? OverlayStyle.Parse(style) : null,
            Kept = KeptMembers.Of(value, DocumentMembers),
            KeptItems = kept,
        };
    }

    /// <summary>A document as JSON text, as the server's defaults come; <see cref="Default"/> for none or anything malformed.</summary>
    public static CardOverlayPrefs ParseText(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Default;
        }
        try
        {
            using var document = JsonDocument.Parse(json);
            return Parse(document.RootElement.Clone());
        }
        catch (JsonException)
        {
            return Default;
        }
    }

    /// <summary>The ids a stored value holds, before reading fills in the rest; the server accepted every one of them.</summary>
    public static IReadOnlySet<string> StoredIds(JsonElement? raw) =>
        StoredObject(raw) is { } value && ItemsOf(value) is { } items
            ? items.EnumerateObject().Select(prop => prop.Name).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>();

    /// <summary>
    /// A stored value has an edge, a newer preset, a style or an image: the server accepted it, so it takes them even while its
    /// settings revision is unknown.
    /// </summary>
    public static bool StoresStyles(JsonElement? raw)
    {
        if (StoredObject(raw) is not { } value || !LooksLikeVersion2(value))
        {
            return false;
        }
        return value.TryGetProperty("style", out _)
            || (value.TryGetProperty("preset", out var preset) && preset.ValueKind == JsonValueKind.String
                && preset.GetString() is not ("minimal" or "classic" or "vibrant" or "pill" or "square"))
            || (ItemsOf(value)?.EnumerateObject().Any(entry => entry.Value.ValueKind == JsonValueKind.Object
                && (entry.Value.TryGetProperty("image", out _) || entry.Value.TryGetProperty("valueImages", out _)
                    || (entry.Value.TryGetProperty("position", out var place) && place.ValueKind == JsonValueKind.String
                        && place.GetString() is "left-edge" or "right-edge"))) == true);
    }

    // The stored value as an object, also from the legacy string; null for anything else.
    internal static JsonElement? StoredObject(JsonElement? raw)
    {
        if (raw is not { ValueKind: JsonValueKind.String } text)
        {
            return raw is { ValueKind: JsonValueKind.Object } value ? value : null;
        }
        try
        {
            using var document = JsonDocument.Parse(text.GetString() ?? "");
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? ItemsOf(JsonElement value)
    {
        if (!LooksLikeVersion2(value))
        {
            return value;
        }
        return value.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Object ? items : null;
    }

    /// <summary>The document as the web writes it: <c>{ "version": 2, "preset", "order", "items" }</c>, with everything kept of the one read.</summary>
    public JsonElement ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", 2);
            writer.WriteString("preset", StoredPreset ?? PresetName(Preset));
            KeptMembers.Write(writer, Kept);
            writer.WriteStartArray("order");
            foreach (string id in Order)
            {
                writer.WriteStringValue(id);
            }
            writer.WriteEndArray();
            writer.WriteStartObject("items");
            foreach (var (id, item) in Items)
            {
                writer.WriteStartObject(id);
                writer.WriteBoolean("enabled", item.Enabled);
                writer.WriteString("position", item.StoredPosition ?? PositionName(item.Position));
                if (item.AccentColor is { } accent)
                {
                    writer.WriteString("accentColor", accent);
                }
                if (item.ShowIcon is { } showIcon)
                {
                    writer.WriteBoolean("showIcon", showIcon);
                }
                KeptMembers.Write(writer, item.Kept);
                writer.WriteEndObject();
            }
            foreach (var (id, entry) in KeptItems)
            {
                writer.WritePropertyName(id);
                writer.WriteRawValue(entry);
            }
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    // The members this type reads itself.
    private static readonly string[] DocumentMembers = ["version", "preset", "order", "items"];
    private static readonly string[] ItemMembers = ["enabled", "position", "accentColor", "showIcon"];

    public static string PresetName(OverlayPresetId preset) => preset.ToString().ToLowerInvariant();

    public static string PositionName(OverlayPosition position) => position switch
    {
        OverlayPosition.TopLeft => "top-left",
        OverlayPosition.LeftEdge => "left-edge",
        OverlayPosition.RightEdge => "right-edge",
        OverlayPosition.BottomLeft => "bottom-left",
        _ => "bottom-right",
    };

    private static OverlayPresetId? PresetOf(string? name) => name switch
    {
        "minimal" => OverlayPresetId.Minimal,
        "classic" => OverlayPresetId.Classic,
        "vibrant" => OverlayPresetId.Vibrant,
        "pill" => OverlayPresetId.Pill,
        "square" => OverlayPresetId.Square,
        "plate" => OverlayPresetId.Plate,
        "band" => OverlayPresetId.Band,
        _ => null,
    };

    // A badge stored top right, from before that corner showed the watch status, moves to the edge on the same side.
    internal static OverlayPosition? PositionOf(string? name) => name switch
    {
        "top-left" => OverlayPosition.TopLeft,
        "left-edge" => OverlayPosition.LeftEdge,
        "right-edge" or "top-right" => OverlayPosition.RightEdge,
        "bottom-left" => OverlayPosition.BottomLeft,
        "bottom-right" => OverlayPosition.BottomRight,
        _ => null,
    };

    private static bool LooksLikeVersion2(JsonElement value) =>
        (value.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out int v) && v == 2)
        || (value.TryGetProperty("preset", out var preset) && preset.ValueKind == JsonValueKind.String
            && value.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Object);

    // Every registry badge, from the stored entry when there is one; the passthrough ids only when stored.
    private static IReadOnlyDictionary<string, OverlayItemConfig> BuildItems(JsonElement? source)
    {
        var items = new Dictionary<string, OverlayItemConfig>(StringComparer.Ordinal);
        foreach (var def in OverlayRegistry.All)
        {
            var item = new OverlayItemConfig(def.DefaultEnabled, def.DefaultPosition);
            items[def.Id] = source is { } s && s.TryGetProperty(def.Id, out var entry) && entry.ValueKind == JsonValueKind.Object ? Patch(item, entry) : item;
        }
        foreach (string id in OverlayRegistry.PassthroughIds)
        {
            if (source is { } s && s.TryGetProperty(id, out var entry) && entry.ValueKind == JsonValueKind.Object)
            {
                items[id] = Patch(PassthroughBase, entry);
            }
        }
        return items;
    }

    /// <summary>A badge's stored entry over what the badge is without it; colour, icon and images are the entry's alone.</summary>
    internal static OverlayItemConfig Patch(OverlayItemConfig item, JsonElement entry)
    {
        string? stored = entry.TryGetProperty("position", out var place) && place.ValueKind == JsonValueKind.String ? place.GetString() : null;
        var position = PositionOf(stored);
        return new(
            entry.TryGetProperty("enabled", out var enabled) && enabled.ValueKind is JsonValueKind.True or JsonValueKind.False ? enabled.GetBoolean() : item.Enabled,
            position ?? item.Position,
            entry.TryGetProperty("accentColor", out var accent) && accent.ValueKind == JsonValueKind.String && IsHex(accent.GetString()) ? accent.GetString() : null,
            entry.TryGetProperty("showIcon", out var icon) && icon.ValueKind is JsonValueKind.True or JsonValueKind.False ? icon.GetBoolean() : null)
        {
            StoredPosition = position is null ? stored : null,
            Image = entry.TryGetProperty("image", out var image) && image.ValueKind == JsonValueKind.String && OverlayImage.IsRef(image.GetString())
                ? image.GetString()
                : null,
            ValueImages = ValueImagesOf(entry),
            Kept = KeptMembers.Of(entry, ItemMembers),
        };
    }

    private static Dictionary<string, string>? ValueImagesOf(JsonElement entry)
    {
        if (!entry.TryGetProperty("valueImages", out var images) || images.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        var valid = images.EnumerateObject()
            .Where(image => image.Name.EnumerateRunes().Count() is > 0 and <= LongestValue
                && image.Value.ValueKind == JsonValueKind.String && OverlayImage.IsRef(image.Value.GetString()))
            .Take(MostValueImages)
            .GroupBy(image => image.Name, StringComparer.Ordinal)
            .ToDictionary(same => same.Key, same => same.Last().Value.GetString()!, StringComparer.Ordinal);
        return valid.Count > 0 ? valid : null;
    }

    internal static bool IsHex(string? value) => value is ['#', .. var digits] && digits.Length == 6 && digits.All(char.IsAsciiHexDigit);
}
