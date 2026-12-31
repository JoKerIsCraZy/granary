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

    private static readonly string[] Members =
        ["size", "shape", "fontWeight", "uppercase", "borderWidth", "shadow", "background", "textColor", "borderColor"];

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

    // The style as the document holds it, with what the stored one has besides.
    internal void Write(Utf8JsonWriter writer, JsonElement? stored)
    {
        writer.WriteStartObject();
        if (Size is { } size)
        {
            writer.WriteNumber("size", size);
        }
        if (Shape is { } shape)
        {
            writer.WriteString("shape", shape.ToString().ToLowerInvariant());
        }
        if (FontWeight is { } weight)
        {
            writer.WriteString("fontWeight", weight.ToString().ToLowerInvariant());
        }
        if (Uppercase is { } uppercase)
        {
            writer.WriteBoolean("uppercase", uppercase);
        }
        if (BorderWidth is { } width)
        {
            writer.WriteNumber("borderWidth", width);
        }
        if (Shadow is { } shadow)
        {
            writer.WriteBoolean("shadow", shadow);
        }
        if (Background is { } background)
        {
            writer.WriteString("background", background);
        }
        if (TextColor is { } text)
        {
            writer.WriteString("textColor", text);
        }
        if (BorderColor is { } border)
        {
            writer.WriteString("borderColor", border);
        }
        if (stored is { ValueKind: JsonValueKind.Object } before)
        {
            KeptMembers.Write(writer, KeptMembers.Of(before, Members));
        }
        writer.WriteEndObject();
    }

    private static double? Number(JsonElement value, string name) =>
        value.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.Number && member.TryGetDouble(out double number) ? number : null;

    private static string? Text(JsonElement value, string name) =>
        value.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.String ? member.GetString() : null;

    private static bool? Flag(JsonElement value, string name) =>
        value.TryGetProperty(name, out var member) && member.ValueKind is JsonValueKind.True or JsonValueKind.False ? member.GetBoolean() : null;
}
