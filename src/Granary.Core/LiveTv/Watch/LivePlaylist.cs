using System.Globalization;

namespace Granary.Core.LiveTv.Watch;

/// <summary>What a live channel's playlist holds: the lengths of its segments, oldest first, and how far from its end to play.</summary>
/// <param name="TargetSeconds">The longest segment (<c>EXT-X-TARGETDURATION</c>).</param>
/// <param name="HoldBackSeconds">How far before its end the playlist asks to be played, when it does.</param>
public sealed record LivePlaylist(IReadOnlyList<double> Segments, double TargetSeconds, double? HoldBackSeconds)
{
    /// <summary>The variant a master playlist names first; null when <paramref name="text"/> is no master playlist.</summary>
    public static string? Variant(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Contains("#EXT-X-STREAM-INF", StringComparison.Ordinal)
            ? Lines(text).FirstOrDefault(line => line.Length > 0 && line[0] != '#')
            : null;
    }

    /// <summary>Reads a media playlist; null when <paramref name="text"/> has no segment.</summary>
    public static LivePlaylist? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var segments = new List<double>();
        double target = 0;
        double? holdBack = null;
        double? length = null;
        foreach (string line in Lines(text))
        {
            if (line.Length > 0 && line[0] != '#')
            {
                if (length is { } seconds)
                {
                    segments.Add(seconds);
                }
                length = null;
            }
            else if (After(line, "#EXTINF:") is { } info)
            {
                length = Number(info.Split(',')[0]);
            }
            else if (After(line, "#EXT-X-TARGETDURATION:") is { } longest)
            {
                target = Number(longest) ?? 0;
            }
            else if (After(line, "#EXT-X-SERVER-CONTROL:") is { } control)
            {
                holdBack = control.Split(',').Select(part => After(part.Trim(), "HOLD-BACK=")).FirstOrDefault(value => value is not null) is { } asked
                    ? Number(asked)
                    : holdBack;
            }
        }
        return segments.Count == 0 ? null : new LivePlaylist(segments, target > 0 ? target : segments.Max(), holdBack);
    }

    /// <summary>
    /// Where to start so that <paramref name="behindEnd"/> seconds lie ahead, as a count of segments from the end, and how many
    /// seconds then do. Never the oldest segment, which is the next to go.
    /// </summary>
    public (int Segments, double Seconds) FromEnd(double behindEnd)
    {
        int count = 0;
        double seconds = 0;
        int most = Math.Max(1, Segments.Count - 1);
        while (count < most)
        {
            double next = seconds + Segments[Segments.Count - 1 - count];
            // The start nearest to the place asked for.
            if (count > 0 && next - behindEnd > behindEnd - seconds)
            {
                break;
            }
            seconds = next;
            count++;
        }
        return (count, seconds);
    }

    private static IEnumerable<string> Lines(string text) => text.Split('\n').Select(line => line.Trim());

    private static string? After(string line, string name) => line.StartsWith(name, StringComparison.Ordinal) ? line[name.Length..] : null;

    private static double? Number(string text) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) && number >= 0 ? number : null;
}
