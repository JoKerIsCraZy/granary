using System.Globalization;
using System.Text.Json;
using Granary.Core.Api.Settings;

namespace Granary.Core.Overlays;

/// <summary>A badge an administrator made on the server, for the titles picked for it ("Top 250").</summary>
/// <param name="Id">Its id on the cards and in the profile's changes, <c>custom:&lt;slug&gt;</c>.</param>
/// <param name="Name">Its name in the settings.</param>
/// <param name="Label">What it says on a title without a value or rank of its own; null for only its image.</param>
/// <param name="ShowsRank">It says the title's place in the list ("Top 250 #14").</param>
/// <param name="Item">Whether it shows, its place, colour and images, until the profile changes them.</param>
public sealed record CustomOverlayDef(string Id, string Name, string? Description, string? Label, bool ShowsRank, int SortOrder, OverlayItemConfig Item)
{
    internal static CustomOverlayDef? Of(OverlayConfigCustom? listed) =>
        listed is not { Id: { } id } || !CustomOverlays.IsId(id) ? null : new(id,
            string.IsNullOrWhiteSpace(listed.Name) ? id : listed.Name, Blank(listed.Description), Blank(listed.Label), listed.LabelMode == "rank", listed.SortOrder,
            new OverlayItemConfig(listed.DefaultEnabled, CardOverlayPrefs.PositionOf(listed.DefaultPosition) ?? OverlayPosition.TopLeft,
                CardOverlayPrefs.IsHex(listed.DefaultAccent) ? listed.DefaultAccent : null)
            {
                Image = OverlayImage.IsRef(listed.Image) ? listed.Image : null,
                ValueImages = listed.ValueImages?.Where(image => OverlayImage.IsRef(image.Value)).ToDictionary(StringComparer.Ordinal) is { Count: > 0 } images
                    ? images
                    : null,
            });

    internal bool SameAs(CustomOverlayDef other) =>
        this with { Item = Item with { ValueImages = null } } == other with { Item = other.Item with { ValueImages = null } }
        && SameImages(Item.ValueImages, other.Item.ValueImages);

    private static bool SameImages(IReadOnlyDictionary<string, string>? one, IReadOnlyDictionary<string, string>? other) =>
        one is null || other is null ? one == other : one.Count == other.Count && one.All(image => other.GetValueOrDefault(image.Key) == image.Value);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>
/// The profile's changes to those badges, as the web stores them in <c>ui.custom_card_overlays</c> (version 1): only what the
/// profile changed, so the rest follows the server. In an entry a null colour or image, or no images for values, takes the
/// server's away.
/// </summary>
/// <param name="Items">The entries by badge id, each a JSON object as text, so what a newer client wrote stays.</param>
/// <param name="Order">The badges the profile put first.</param>
/// <param name="Kept">The document's other members, a JSON object as text.</param>
public sealed record CustomOverlayPrefs(IReadOnlyDictionary<string, string> Items, IReadOnlyList<string> Order, string? Kept)
{
    private static readonly string[] Members = ["version", "items", "order"];

    public static CustomOverlayPrefs None { get; } = new(new Dictionary<string, string>(), [], null);

    public static CustomOverlayPrefs Parse(JsonElement? raw)
    {
        if (CardOverlayPrefs.StoredObject(raw) is not { } value)
        {
            return None;
        }
        var items = value.TryGetProperty("items", out var entries) && entries.ValueKind == JsonValueKind.Object
            ? entries.EnumerateObject().Where(entry => CustomOverlays.IsId(entry.Name) && entry.Value.ValueKind == JsonValueKind.Object)
                .GroupBy(entry => entry.Name, StringComparer.Ordinal)
                .ToDictionary(same => same.Key, same => same.Last().Value.GetRawText(), StringComparer.Ordinal)
            : [];
        IReadOnlyList<string> order = value.TryGetProperty("order", out var ids) && ids.ValueKind == JsonValueKind.Array
            ? [.. ids.EnumerateArray().Where(id => id.ValueKind == JsonValueKind.String).Select(id => id.GetString()!).Where(CustomOverlays.IsId).Distinct()]
            : [];
        return new(items, order, KeptMembers.Of(value, Members));
    }

    public JsonElement ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", 1);
            writer.WriteStartObject("items");
            foreach (var (id, entry) in Items)
            {
                writer.WritePropertyName(id);
                writer.WriteRawValue(entry);
            }
            writer.WriteEndObject();
            if (Order.Count > 0)
            {
                writer.WriteStartArray("order");
                foreach (string id in Order)
                {
                    writer.WriteStringValue(id);
                }
                writer.WriteEndArray();
            }
            KeptMembers.Write(writer, Kept);
            writer.WriteEndObject();
        }
        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    internal bool SameAs(CustomOverlayPrefs other) => ReferenceEquals(this, other) || ToJson().GetRawText() == other.ToJson().GetRawText();
}

/// <summary>
/// The badges administrators made on the server and the profile's changes to them, as the web's <c>lib/overlays/custom.ts</c>.
/// They are kept apart from the built-in ones (<see cref="CardOverlayPrefs"/>), so a client that does not know them cannot
/// drop them.
/// </summary>
/// <param name="Definitions">The badges, as the server lists them for the settings.</param>
public sealed record CustomOverlays(IReadOnlyList<CustomOverlayDef> Definitions, CustomOverlayPrefs Prefs)
{
    private const string IdPrefix = "custom:";
    private const int LongestSlug = 48;

    private static readonly IReadOnlyDictionary<string, string> NoImages = new Dictionary<string, string>();

    public static CustomOverlays None { get; } = new([], CustomOverlayPrefs.None);

    internal static bool IsId(string? id)
    {
        if (id is null || !id.StartsWith(IdPrefix, StringComparison.Ordinal))
        {
            return false;
        }
        var slug = id.AsSpan(IdPrefix.Length);
        return slug.Length is > 0 and <= LongestSlug && slug[0] != '-' && slug.IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyz0123456789-") < 0;
    }

    /// <summary>The badge as the settings show it: the colour is the profile's own, null while it has the server's.</summary>
    public OverlayItemConfig ItemOf(CustomOverlayDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        var (item, ownAccent) = Changed(def, null);
        return item with { AccentColor = ownAccent };
    }

    /// <summary>The badges after a change to one of them; itself when nothing changes.</summary>
    public CustomOverlays With(string id, Func<OverlayItemConfig, OverlayItemConfig> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (Definitions.FirstOrDefault(known => known.Id == id) is not { } def)
        {
            return this;
        }
        var before = ItemOf(def);
        var after = change(before);
        string? entry = Prefs.Items.GetValueOrDefault(id);
        if (after.Enabled != before.Enabled)
        {
            entry = KeptMembers.With(entry, "enabled", writer => writer.WriteBooleanValue(after.Enabled));
        }
        if (after.Position != before.Position || after.StoredPosition != before.StoredPosition)
        {
            entry = KeptMembers.With(entry, "position", writer => writer.WriteStringValue(CardOverlayPrefs.PositionName(after.Position)));
        }
        // A stored null, no colour at all, reads as none of the profile's own too: what the change does to a colour tells picking
        // the default, which takes the null away, from a change of something else.
        bool picksUsualColor = KeptMembers.Has(entry, "accentColor") && change(before with { AccentColor = "#000000" }).AccentColor is null;
        if (after.AccentColor != before.AccentColor || picksUsualColor)
        {
            entry = KeptMembers.With(entry, "accentColor", after.AccentColor is null ? null : writer => writer.WriteStringValue(after.AccentColor));
        }
        if (after.Image != before.Image)
        {
            // Null hides the server's image; without one there is nothing to hide.
            entry = KeptMembers.With(entry, "image", after.Image is null && def.Item.Image is null ? null : writer => writer.WriteStringValue(after.Image));
        }
        if (!ReferenceEquals(after.ValueImages, before.ValueImages))
        {
            entry = KeptMembers.With(entry, "valueImages", after.ValueImages is null && def.Item.ValueImages is null ? null : writer =>
            {
                writer.WriteStartObject();
                foreach (var (value, image) in after.ValueImages ?? NoImages)
                {
                    writer.WriteString(value, image);
                }
                writer.WriteEndObject();
            });
        }
        if (entry == Prefs.Items.GetValueOrDefault(id))
        {
            return this;
        }
        // Changes to badges deleted on the server go too: the server stores a limited number.
        var live = Definitions.Select(known => known.Id).ToHashSet(StringComparer.Ordinal);
        var items = Prefs.Items.Where(item => item.Key != id && live.Contains(item.Key)).ToDictionary(StringComparer.Ordinal);
        if (entry is not null)
        {
            items[id] = entry;
        }
        return this with { Prefs = Prefs with { Items = items, Order = [.. Prefs.Order.Where(live.Contains)] } };
    }

    /// <summary>The badges cards draw, in the profile's order, then the server's, without the images the server no longer lists.</summary>
    internal IReadOnlyList<CustomBadge> Drawn(IReadOnlyDictionary<string, OverlayImage> images)
    {
        var rank = Prefs.Order.Select((id, index) => (id, index)).ToDictionary(pair => pair.id, pair => pair.index, StringComparer.Ordinal);
        return
        [
            .. Definitions.OrderBy(def => rank.GetValueOrDefault(def.Id, int.MaxValue)).ThenBy(def => def.SortOrder)
                .Select(def => new CustomBadge(def, Changed(def, images).Item))
                .Where(badge => badge.Item.Enabled),
        ];
    }

    internal bool SameAs(CustomOverlays other) =>
        Prefs.SameAs(other.Prefs) && Same(Definitions, other.Definitions);

    internal static bool Same(IReadOnlyList<CustomOverlayDef> one, IReadOnlyList<CustomOverlayDef> other) =>
        one.Count == other.Count && one.Zip(other).All(pair => pair.First.SameAs(pair.Second));

    // The server's badge with the profile's changes on top, and the colour that is the profile's own. With the server's images,
    // only those.
    private (OverlayItemConfig Item, string? OwnAccent) Changed(CustomOverlayDef def, IReadOnlyDictionary<string, OverlayImage>? images)
    {
        var item = def.Item with
        {
            Image = Shown(def.Item.Image),
            ValueImages = Listed(def.Item.ValueImages) is { Count: > 0 } usual ? usual : null,
        };
        if (!Prefs.Items.TryGetValue(def.Id, out string? text))
        {
            return (item, null);
        }
        using var document = JsonDocument.Parse(text);
        var entry = document.RootElement;
        var changed = CardOverlayPrefs.Patch(item, entry);
        bool clearsAccent = entry.TryGetProperty("accentColor", out var accent) && accent.ValueKind == JsonValueKind.Null;
        bool clearsImage = entry.TryGetProperty("image", out var image) && image.ValueKind == JsonValueKind.Null;
        bool clearsValues = entry.TryGetProperty("valueImages", out var values) && values.ValueKind == JsonValueKind.Object && !values.EnumerateObject().Any();
        // An own image deleted on the server leaves the server's for the badge; images for values stay the profile's, even when none is left.
        var ownValues = clearsValues ? NoImages : Listed(changed.ValueImages);
        return (changed with
        {
            AccentColor = changed.AccentColor ?? (clearsAccent ? null : item.AccentColor),
            ShowIcon = null,
            Image = Shown(changed.Image) ?? (clearsImage ? null : item.Image),
            ValueImages = ownValues is null ? item.ValueImages : ownValues.Count > 0 ? ownValues : null,
            Kept = null,
        }, changed.AccentColor);

        string? Shown(string? reference) => reference is null || images?.ContainsKey(reference) == false ? null : reference;

        IReadOnlyDictionary<string, string>? Listed(IReadOnlyDictionary<string, string>? references) => references is null || images is null ? references
            : references.Where(pair => images.ContainsKey(pair.Value)).ToDictionary(StringComparer.Ordinal);
    }
}

/// <summary>A badge an administrator made, as cards draw it: the server's with the profile's changes.</summary>
public sealed record CustomBadge(CustomOverlayDef Def, OverlayItemConfig Item)
{
    /// <summary>What the badge says for a title it is on, and the value an image may stand for.</summary>
    /// <param name="IsImageOnly">Its image is all there is to say: it stands for the whole badge.</param>
    internal (string Label, string Key, bool IsImageOnly)? Say(OverlayData data)
    {
        if (data.CustomOverlays.FirstOrDefault(match => match.Id == Def.Id) is not { } match)
        {
            return null;
        }
        string? value = string.IsNullOrWhiteSpace(match.Value) ? null : match.Value;
        string? rank = Def.ShowsRank && match.Rank is int place and > 0 ? place.ToString(CultureInfo.InvariantCulture) : null;
        string key = value ?? rank ?? Def.Label ?? "match";
        bool hasValueImage = Item.ValueImages?.ContainsKey(key) == true;
        string? label = value
            ?? (rank is not null ? (Def.Label is { } name ? $"{name} #{rank}" : $"#{rank}")
                : Def.Label ?? (Item.Image is not null || hasValueImage ? Def.Name : null));
        return label is null ? null
            : (label, key, !Def.ShowsRank && Item.Image is not null && Def.Label is null && value is null && !hasValueImage);
    }
}
