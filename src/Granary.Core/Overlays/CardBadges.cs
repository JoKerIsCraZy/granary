using Granary.Core.Texts;

namespace Granary.Core.Overlays;

/// <summary>A badge on a card, as it draws where it has room: what it says, its place, icon, images and colour.</summary>
/// <param name="Text">In capitals where the style writes them; empty when the icon is the word itself ("ATMOS", "HDR10").</param>
public sealed record CardBadge(string Id, string Text, OverlayPosition Position, string? IconId, string? Accent)
{
    /// <summary>An uploaded image in the icon's place; a rating's then stands for its source, and the text is the score alone.</summary>
    public OverlayImage? Image { get; init; }

    /// <summary>An uploaded image that is the whole badge.</summary>
    public OverlayImage? ValueImage { get; init; }

    /// <summary>A rating's source as a chip ahead of its score ("IMDB"), in a style that has them.</summary>
    public string? Chip { get; init; }

    /// <summary>A rating's source and its score, for a badge that has to stack the two (<see cref="TopBadgeFit"/>).</summary>
    public string? Mark { get; init; }

    public string? Score { get; init; }

    /// <summary>A combined badge's parts, to stand each on a line of its own where the whole is too long.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];

    /// <summary>A bare score is never cut short: "6." would say another one.</summary>
    public bool IsScoreOnly => Score is not null && (Image is not null || Chip is not null);

    /// <summary>One part of a combined badge as a badge of its own; the first keeps the icon.</summary>
    public CardBadge Line(int index) => this with
    {
        Text = Lines[index],
        IconId = index == 0 ? IconId : null,
        Image = index == 0 ? Image : null,
        Chip = null,
        Mark = null,
        Score = null,
        Lines = [],
    };
}

/// <summary>Which badges a card shows, and where, as the web's <c>CardOverlays</c> resolves them.</summary>
public static class CardBadges
{
    /// <summary>A corner stacks at most this many; further ones in the order are left out rather than run into the next corner.</summary>
    public const int MaxPerCorner = 3;

    /// <summary>A side runs along the card's height and holds one more.</summary>
    public const int MaxPerRail = 4;

    // Icons that spell their own word: a label saying the same is left out, or the badge reads "HDR10 HDR10".
    private static readonly Dictionary<string, string> Wordmarks = new(StringComparer.Ordinal)
    {
        ["hdr"] = "HDR",
        ["hdr10"] = "HDR10",
        ["atmos"] = "ATMOS",
        ["av1"] = "AV1",
    };

    /// <summary>The word an icon spells ("HDR10" for hdr10), drawn as heavy text where no glyph exists; null for other icons.</summary>
    public static string? WordmarkOf(string iconId) => Wordmarks.GetValueOrDefault(iconId);

    /// <param name="failedImages">References of images that did not load: their badges show what they do without one.</param>
    public static IReadOnlyList<CardBadge> Resolve(OverlayData data, CardOverlayPrefs prefs, IReadOnlySet<string>? failedImages = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(prefs);
        var preset = OverlayPreset.Of(prefs);
        var badges = new List<CardBadge>();
        foreach (var position in Enum.GetValues<OverlayPosition>())
        {
            badges.AddRange(prefs.OrderedFor(position)
                .Select(def => Badge(def, data, prefs.ItemOf(def.Id), preset, position, Uploaded))
                .Concat(prefs.Custom.Where(custom => custom.Item.Position == position).Select(custom => Badge(custom, data, preset, Uploaded)))
                .OfType<CardBadge>()
                .Take(position is OverlayPosition.LeftEdge or OverlayPosition.RightEdge ? MaxPerRail : MaxPerCorner));
        }
        return badges;

        // One the server no longer lists is gone: no card asks for it.
        OverlayImage? Uploaded(string? reference) =>
            reference is not null && failedImages?.Contains(reference) != true ? prefs.Images.GetValueOrDefault(reference) : null;
    }

    private static CardBadge? Badge(OverlayDef def, OverlayData data, OverlayItemConfig item, OverlayPreset preset, OverlayPosition position,
        Func<string?, OverlayImage?> uploaded)
    {
        if (def.GetValue(data) is not { Length: > 0 } label)
        {
            return null;
        }
        string? icon = def.GetIcon?.Invoke(data) ?? def.IconId;
        string? shownIcon = def.IconCapable && icon is not null && (item.ShowIcon ?? preset.PreferIcon) ? icon : null;
        // The viewer's colour first; then one the data asks for (amber for a title that needs attention); then the badge's own.
        string? accent = item.AccentColor ?? def.GetAccent?.Invoke(data) ?? def.DefaultAccent;
        var image = uploaded(item.Image);
        string? score = def.GetScore?.Invoke(data);
        string? mark = score is null ? null : def.SourceMark?.Invoke() is { } source ? Written(source, preset) : null;
        string? chip = image is null && preset.HasSourceChips ? mark : null;
        string text = Written(label, preset);
        if (score is not null && (image is not null || chip is not null))
        {
            text = score;
        }
        else if (shownIcon is not null && Wordmarks.TryGetValue(shownIcon, out string? word) && word.Equals(label.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            text = "";
        }
        return new CardBadge(def.Id, text, position, image is null ? shownIcon : null, accent)
        {
            Image = image,
            ValueImage = def.GetValueKey?.Invoke(data) is { } key ? uploaded(item.ValueImages?.GetValueOrDefault(key)) : null,
            Chip = chip,
            Mark = mark,
            Score = score,
            Lines = def.GetLines?.Invoke(data) is { Count: > 1 } lines ? [.. lines.Select(line => Written(line, preset))] : [],
        };
    }

    // A badge an administrator made: after the built-in ones of its place, and with them within the place's limit.
    private static CardBadge? Badge(CustomBadge custom, OverlayData data, OverlayPreset preset, Func<string?, OverlayImage?> uploaded)
    {
        if (custom.Say(data) is not { } said)
        {
            return null;
        }
        var item = custom.Item;
        var image = uploaded(item.Image);
        return new CardBadge(custom.Def.Id, Written(said.Label, preset), item.Position, IconId: null, item.AccentColor)
        {
            Image = said.IsImageOnly ? null : image,
            ValueImage = said.IsImageOnly ? image : uploaded(item.ValueImages?.GetValueOrDefault(said.Key)),
        };
    }

    private static string Written(string value, OverlayPreset preset) => preset.IsUppercase ? AppText.Upper(value.Trim()) : value.Trim();
}
