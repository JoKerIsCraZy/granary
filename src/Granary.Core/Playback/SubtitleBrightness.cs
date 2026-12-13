using System.Text.Json;

namespace Granary.Core.Playback;

/// <summary>
/// The dynamic ranges <c>playback.subtitle_brightness</c> keeps a value for. HDR covers HDR10, HDR10+ and HLG.
/// </summary>
public enum SubtitleDynamicRange
{
    Sdr,

    Hdr,

    DolbyVision,
}

/// <summary>
/// How bright subtitles draw for each dynamic range, in percent of their normal brightness
/// (<c>playback.subtitle_brightness</c>, settings contract revision 32; docs/api-contract.md 6.6). Brightness scales colour,
/// not opacity, as Silo's clients dim: a dimmed subtitle's box and outline stay as opaque as before.
/// </summary>
public sealed record SubtitleBrightness(int Sdr, int Hdr, int DolbyVision)
{
    /// <summary>The contract's limits for each range.</summary>
    public const int Min = 10;

    public const int Max = 100;

    /// <summary>Every range at full brightness: nothing is dimmed.</summary>
    public static SubtitleBrightness Default { get; } = new(Max, Max, Max);

    /// <summary>
    /// The brightness in a setting's value, as the web's parseSubtitleBrightness: a stored value is a sparse override, so a
    /// range that is missing is full, and so is one that is no whole number from 10 to 100.
    /// </summary>
    public static SubtitleBrightness From(JsonElement? value)
    {
        if (value is { ValueKind: JsonValueKind.String } text)
        {
            try
            {
                using var parsed = JsonDocument.Parse(text.GetString() ?? "");
                value = parsed.RootElement.Clone();
            }
            catch (JsonException)
            {
                return Default;
            }
        }
        return value is { ValueKind: JsonValueKind.Object } ranges
            ? new SubtitleBrightness(Range(ranges, "sdr"), Range(ranges, "hdr"), Range(ranges, "dolbyVision"))
            : Default;
    }

    /// <summary>The percentage for <paramref name="range"/>, within the limits whatever this value was made with.</summary>
    public int For(SubtitleDynamicRange range) => Math.Clamp(range switch
    {
        SubtitleDynamicRange.Hdr => Hdr,
        SubtitleDynamicRange.DolbyVision => DolbyVision,
        _ => Sdr,
    }, Min, Max);

    /// <summary>This brightness with <paramref name="range"/> at <paramref name="percent"/>, kept within the limits.</summary>
    public SubtitleBrightness With(SubtitleDynamicRange range, int percent)
    {
        int clamped = Math.Clamp(percent, Min, Max);
        return range switch
        {
            SubtitleDynamicRange.Hdr => this with { Hdr = clamped },
            SubtitleDynamicRange.DolbyVision => this with { DolbyVision = clamped },
            _ => this with { Sdr = clamped },
        };
    }

    /// <summary>The brightness as the setting's value: every range, as the web and the apps write it.</summary>
    public JsonElement ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("sdr", For(SubtitleDynamicRange.Sdr));
            writer.WriteNumber("hdr", For(SubtitleDynamicRange.Hdr));
            writer.WriteNumber("dolbyVision", For(SubtitleDynamicRange.DolbyVision));
            writer.WriteEndObject();
        }
        using var document = JsonDocument.Parse(buffer.ToArray());
        return document.RootElement.Clone();
    }

    private static int Range(JsonElement ranges, string name) =>
        ranges.TryGetProperty(name, out var range) && range.ValueKind == JsonValueKind.Number && range.TryGetDouble(out double percent)
        && percent == Math.Floor(percent) && percent is >= Min and <= Max
            ? (int)percent
            : Max;
}
