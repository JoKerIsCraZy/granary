namespace Granary.Core.LiveTv;

/// <summary>
/// A channel's color as Silo's dark theme draws it (the web's <c>app.css</c>, "TV channel colors"), as <c>#RRGGBB</c>.
/// </summary>
/// <param name="Tile">The ground of the channel's tile, under white initials or its logo.</param>
/// <param name="Accent">The bar of a program's progress, lighter than the tile so it is not lost on the dark page.</param>
/// <param name="HasEdge">The tile is close to the page's own dark: it takes a line around it, in the accent.</param>
public sealed record TvChannelColor(string Name, string Tile, string Accent, bool HasEdge = false);

/// <summary>The colors an administrator can give a channel, in the web's order (its <c>lib/tv/channelColor.ts</c>).</summary>
public static class TvChannelColors
{
    public static IReadOnlyList<TvChannelColor> All { get; } =
    [
        new("red", "#DC2626", "#F87171"),
        new("orange", "#C2410C", "#FB923C"),
        new("amber", "#B45309", "#FBBF24"),
        new("green", "#15803D", "#4ADE80"),
        new("teal", "#0F766E", "#2DD4BF"),
        new("cyan", "#0E7490", "#22D3EE"),
        new("blue", "#2563EB", "#60A5FA"),
        new("indigo", "#4F46E5", "#818CF8", HasEdge: true),
        new("purple", "#7E22CE", "#C084FC", HasEdge: true),
        new("pink", "#BE185D", "#F472B6"),
        new("slate", "#475569", "#94A3B8", HasEdge: true),
    ];

    /// <summary>The color of that name; null for none, and for one a newer server added.</summary>
    public static TvChannelColor? Known(string? name) => All.FirstOrDefault(color => color.Name == name);

    /// <summary>
    /// A color for a channel that was given none and has no logo to take one from: always the same one for a name, so a wall
    /// of such channels is not one grey. Slate, the last, is the grey this avoids.
    /// </summary>
    public static TvChannelColor ByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        uint hash = 0;
        foreach (var rune in name.EnumerateRunes())
        {
            hash = unchecked((hash * 31) + (uint)rune.Value);
        }
        return All[(int)(hash % (uint)(All.Count - 1))];
    }

    /// <summary>The color a kind of program is told by, in the type filter and in a program's facts.</summary>
    public static TvChannelColor ForKind(string? kind) => Known(kind switch
    {
        "movie" => "purple",
        "series" => "blue",
        "sports" => "green",
        "news" => "amber",
        "kids" => "pink",
        "music" => "red",
        "documentary" => "teal",
        _ => "slate",
    })!;
}
