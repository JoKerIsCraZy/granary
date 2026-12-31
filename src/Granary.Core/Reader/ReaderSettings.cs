using System.Text.Json.Nodes;

namespace Granary.Core.Reader;

/// <summary>Web ReaderSettings live under config.settings with camel-case keys. Unrelated client settings survive edits.</summary>
public sealed record ReaderSettings
{
    public const string Serif = "ui-serif, Georgia, Cambria, \"Times New Roman\", Times, serif";
    public const string Sans = "ui-sans-serif, system-ui, -apple-system, BlinkMacSystemFont, \"Segoe UI\", sans-serif";
    public const string Mono = "ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, \"Liberation Mono\", monospace";

    public string Theme { get; init; } = "light";
    public string FontFamily { get; init; } = "inherit";
    public int FontSize { get; init; } = 112;
    public int FontWeight { get; init; } = 400;
    public bool Hyphenation { get; init; } = true;
    public double LineHeight { get; init; } = 1.65;
    public int Margin { get; init; } = 24;
    public int MaxWidth { get; init; } = 74;
    public string Spread { get; init; } = "auto";
    public string Flow { get; init; } = "paginated";
    public int FontBrightness { get; init; } = 100;
    public bool Rtl { get; init; }
    public string WritingMode { get; init; } = "auto";
    public bool ReadingRuler { get; init; }
    public double ReadingRulerTop { get; init; } = 50;

    internal static ReaderSettings Read(JsonObject config)
    {
        if (config["settings"] is not JsonObject values)
        {
            return new();
        }

        string? Text(string key) => values[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        bool Flag(string key, bool fallback = false) => values[key] is JsonValue v && v.TryGetValue<bool>(out bool b) ? b : fallback;
        double Number(string key, double fallback, double min, double max)
        {
            if (values[key] is JsonValue value)
            {
                if (value.TryGetValue<double>(out double n) && double.IsFinite(n))
                {
                    return Math.Clamp(n, min, max);
                }
                if (value.TryGetValue<int>(out int i))
                {
                    return Math.Clamp(i, min, max);
                }
            }
            return fallback;
        }

        return new()
        {
            Theme = Text("theme") is ("dark" or "sepia") and var theme ? theme : "light",
            FontFamily = Text("fontFamily") switch
            {
                "Georgia, serif" or "Merriweather, Georgia, serif" or "ui-serif, Georgia, Cambria, serif" => Serif,
                "Inter, ui-sans-serif, system-ui, sans-serif" => Sans,
                { Length: > 0 and <= 256 } font => font,
                _ => "inherit",
            },
            FontSize = (int)Number("fontSize", 112, 80, 180),
            FontWeight = (int)Number("fontWeight", 400, 300, 800),
            Hyphenation = Flag("hyphenation", true),
            LineHeight = Number("lineHeight", 1.65, 1.1, 2.4),
            Margin = (int)Number("margin", 24, 0, 64),
            MaxWidth = (int)Number("maxWidth", 74, 42, 96),
            Spread = Text("spread") == "none" ? "none" : "auto",
            Flow = Text("flow") == "scrolled" ? "scrolled" : "paginated",
            FontBrightness = (int)Number("fontBrightness", 100, 70, 125),
            Rtl = Flag("rtl"),
            WritingMode = Text("writingMode") is ("horizontal-tb" or "vertical-rl") and var mode ? mode : "auto",
            ReadingRuler = Flag("readingRuler"),
            ReadingRulerTop = Number("readingRulerTop", 50, 0, 100),
        };
    }

    internal JsonObject Merge(JsonObject original)
    {
        var copy = original.DeepClone().AsObject();
        if (copy["settings"] is not JsonObject values)
        {
            values = new JsonObject();
            copy["settings"] = values;
        }
        values["theme"] = Theme;
        values["fontFamily"] = FontFamily;
        values["fontSize"] = FontSize;
        values["fontWeight"] = FontWeight;
        values["hyphenation"] = Hyphenation;
        values["lineHeight"] = LineHeight;
        values["margin"] = Margin;
        values["maxWidth"] = MaxWidth;
        values["spread"] = Spread;
        values["flow"] = Flow;
        values["fontBrightness"] = FontBrightness;
        values["rtl"] = Rtl;
        values["writingMode"] = WritingMode;
        values["readingRuler"] = ReadingRuler;
        values["readingRulerTop"] = ReadingRulerTop;
        return copy;
    }

    public string ForDisplay() => Merge(new JsonObject())["settings"]!.ToJsonString();
}
