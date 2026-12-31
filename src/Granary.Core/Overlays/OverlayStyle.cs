using System.Text.Json;

namespace Granary.Core.Overlays;

/// <summary>The corners a style gives every badge.</summary>
public enum OverlayShape
{
    Pill,
    Rounded,
    Square,
}

/// <summary>How heavy a style writes the badges; 200 apart, since closer weights look alike at their size.</summary>
public enum OverlayFontWeight
{
    Regular,
    Semibold,
    Extrabold,
}

/// <summary>
/// The profile's own changes on top of a badge style, as the web's <c>OverlayStyle</c>: each one null keeps the style's.
/// <see cref="OverlayPreset.With"/> applies them.
/// </summary>
/// <param name="Size">0.75 to 2: scales text, padding, icons and gaps.</param>
/// <param name="BorderWidth">0 to 3 at the web's 185 px poster.</param>
/// <param name="Background">"#RRGGBBAA".</param>
/// <param name="TextColor">"#RRGGBB".</param>
/// <param name="BorderColor">"#RRGGBBAA".</param>
public sealed record OverlayStyle(double? Size = null, OverlayShape? Shape = null, OverlayFontWeight? FontWeight = null, bool? Uppercase = null,
    int? BorderWidth = null, bool? Shadow = null, string? Background = null, string? TextColor = null, string? BorderColor = null)
{
    public const double LeastSize = 0.75;
    public const double MostSize = 2;

    private const int MostBorderWidth = 3;

    /// <summary>Nothing changed: the style as it is designed.</summary>
    public static readonly OverlayStyle None = new();

    /// <summary>The fields the settings contract accepts, as the web's <c>parseOverlayStyle</c>: any other is left out, and nothing left is no style.</summary>
    public static OverlayStyle? Parse(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        var style = new OverlayStyle(
            Number(value, "size") is { } size and >= LeastSize and <= MostSize ? size : null,
            Text(value, "shape") switch
            {
                "pill" => OverlayShape.Pill,
                "rounded" => OverlayShape.Rounded,
                "square" => OverlayShape.Square,
                _ => null,
            },
            Text(value, "fontWeight") switch
            {
                "regular" => OverlayFontWeight.Regular,
                "semibold" => OverlayFontWeight.Semibold,
                "extrabold" => OverlayFontWeight.Extrabold,
                _ => null,
            },
            Flag(value, "uppercase"),
            Number(value, "borderWidth") is { } width and >= 0 and <= MostBorderWidth && width == Math.Floor(width) ? (int)width : null,
            Flag(value, "shadow"),
            Text(value, "background") is { } background && BadgeColor.FromHexWithAlpha(background) is not null ? background : null,
            Text(value, "textColor") is { } text && BadgeColor.FromHex(text) is not null ? text : null,
            Text(value, "borderColor") is { } border && BadgeColor.FromHexWithAlpha(border) is not null ? border : null);
        return style == None ? null : style;
    }

    /// <summary>
    /// The style as the document holds it, from the <paramref name="stored"/> one: only the fields that differ from
    /// <paramref name="before"/> are written, so what Granary could not read stays with the rest. Null when nothing is left.
    /// </summary>
    internal string? Stored(string? stored, OverlayStyle before)
    {
        if (Size != before.Size)
        {
            stored = KeptMembers.With(stored, "size", Size is { } size ? writer => writer.WriteNumberValue(size) : null);
        }
        if (Shape != before.Shape)
        {
            stored = WithText(stored, "shape", Shape?.ToString().ToLowerInvariant());
        }
        if (FontWeight != before.FontWeight)
        {
            stored = WithText(stored, "fontWeight", FontWeight?.ToString().ToLowerInvariant());
        }
        if (Uppercase != before.Uppercase)
        {
            stored = WithFlag(stored, "uppercase", Uppercase);
        }
        if (BorderWidth != before.BorderWidth)
        {
            stored = KeptMembers.With(stored, "borderWidth", BorderWidth is { } width ? writer => writer.WriteNumberValue(width) : null);
        }
        if (Shadow != before.Shadow)
        {
            stored = WithFlag(stored, "shadow", Shadow);
        }
        if (Background != before.Background)
        {
            stored = WithText(stored, "background", Background);
        }
        if (TextColor != before.TextColor)
        {
            stored = WithText(stored, "textColor", TextColor);
        }
        return BorderColor != before.BorderColor ? WithText(stored, "borderColor", BorderColor) : stored;
    }

    private static string? WithText(string? stored, string name, string? value) =>
        KeptMembers.With(stored, name, value is null ? null : writer => writer.WriteStringValue(value));

    private static string? WithFlag(string? stored, string name, bool? value) =>
        KeptMembers.With(stored, name, value is { } flag ? writer => writer.WriteBooleanValue(flag) : null);

    private static double? Number(JsonElement value, string name) =>
        value.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.Number && member.TryGetDouble(out double number) ? number : null;

    private static string? Text(JsonElement value, string name) =>
        value.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.String ? member.GetString() : null;

    private static bool? Flag(JsonElement value, string name) =>
        value.TryGetProperty(name, out var member) && member.ValueKind is JsonValueKind.True or JsonValueKind.False ? member.GetBoolean() : null;
}
