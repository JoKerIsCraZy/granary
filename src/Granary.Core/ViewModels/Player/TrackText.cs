using System.Globalization;
using System.Text.RegularExpressions;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player;

/// <summary>
/// Track wording as Silo's web player has it (web/src/lib/mediaFormat.ts, web/src/lib/languageNames.ts,
/// web/src/pages/ItemDetail/components/versionFormatUtils.ts). Chips are upper-cased where they are shown, not here.
/// </summary>
public static partial class TrackText
{
    // Codec families that cannot carry Atmos: a compatibility track of one of them is often titled after its source
    // ("AC3 5.1 (from TrueHD Atmos)"), so its titles say nothing. E-AC-3 contains "ac-3" and is checked first.
    private static readonly string[] NonAtmosCodecs = ["aac", "ac3", "ac-3", "dts", "flac", "mp3", "opus", "vorbis", "pcm", "alac"];

    // Words that only restate an audio format: codec short names, the long names FFprobe reports ("ATSC A/52B (AC-3,
    // E-AC-3)") and layouts. The server's scanner stores FFprobe's long name as the title of a stream without one.
    private static readonly HashSet<string> FormatWords = new(
        ("atsc a/52 a/52a a/52b dca dts dts-hd ma coherent acoustics truehd atmos "
        + "ac3 ac-3 eac3 e-ac3 eac-3 e-ac-3 aac advanced audio coding codec interactive "
        + "flac free lossless alac apple opus vorbis mp2 mp3 mpeg layer pcm signed unsigned "
        + "floating point little-endian big-endian dolby digital plus surround stereo mono "
        + "1.0 2.0 2.1 5.0 5.1 7.0 7.1").Split(' '), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The row title of an audio track, as the web's AudioTrackMenu: the title the stream carries, unless it only names the
    /// format, else its language, else "Track 2" by its place <paramref name="number"/>, from 1.
    /// </summary>
    public static string AudioTitle(WatchAudioTrack track, int number)
    {
        ArgumentNullException.ThrowIfNull(track);
        string? title = NonBlank(track.Title) ?? NonBlank(track.EmbeddedTitle);
        string? language = NonBlank(LanguageName(track.Language));
        return (title is not null && !(language is not null && OnlyNamesAudioFormat(title)) ? title : language)
            ?? AppText.Get("web.player.audioMenu.trackFallback", ("number", number));
    }

    /// <summary>
    /// "DD+ Atmos · 5.1 · German": what tells two tracks in the same language apart; the language only when the title does
    /// not say it already. Bitrate and sample rate are in the playback info.
    /// </summary>
    public static string AudioMeta(WatchAudioTrack track, string title)
    {
        ArgumentNullException.ThrowIfNull(track);
        string language = LanguageName(track.Language);
        return Join(" · ", AudioCodec(track), Channels(track.Channels),
            string.Equals(language, title, StringComparison.OrdinalIgnoreCase) ? null : language);
    }

    /// <summary>
    /// Whether a title only names the audio format, as one filled in from FFprobe does (web: titleOnlyNamesAudioFormat).
    /// Numbers count next to a format word ("MPEG audio layer 3"); a title of numbers alone is a real one.
    /// </summary>
    public static bool OnlyNamesAudioFormat(string? title)
    {
        bool namesFormat = false;
        foreach (string word in TitleSeparators().Split(title ?? "").Where(word => word.Length > 0))
        {
            if (FormatWords.Contains(word))
            {
                namesFormat = true;
            }
            else if (!FormatNumber().IsMatch(word))
            {
                return false;
            }
        }
        return namesFormat;
    }

    /// <summary>
    /// "5.1(side) · 640 kbps · 48,000 Hz · 24-bit"; empty when the file says none of it (web: compactAudioMeta, its rate
    /// and sample rate as formatBitrate and formatSampleRate write them).
    /// </summary>
    public static string CompactAudioMeta(WatchAudioTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return Join(" · ",
            track.Layout?.Trim(),
            MediaText.Bitrate(track.Bitrate),
            MediaText.SampleRate(track.SampleRate),
            track.BitDepth > 0 ? string.Create(CultureInfo.InvariantCulture, $"{track.BitDepth}-bit") : null);
    }

    /// <summary>The audio family: "DD+ Atmos", "TrueHD", "EAC3", "AC3"; empty without a codec (web: audioTrackLabel).</summary>
    public static string AudioCodec(WatchAudioTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (string.IsNullOrWhiteSpace(track.Codec))
        {
            return "";
        }
        string codec = track.Codec.Trim();
        string lower = codec.ToLowerInvariant();
        bool eac3 = lower.Contains("eac3", StringComparison.Ordinal) || lower.Contains("e-ac-3", StringComparison.Ordinal);
        if (lower.Contains("atmos", StringComparison.Ordinal) || (MentionsAtmos(track) && CanCarryAtmos(lower)))
        {
            return lower.Contains("truehd", StringComparison.Ordinal) ? "TrueHD Atmos" : eac3 ? "DD+ Atmos" : "Atmos";
        }
        if (lower.Contains("truehd", StringComparison.Ordinal))
        {
            return "TrueHD";
        }
        if (lower.Contains("dts-hd", StringComparison.Ordinal) || lower.Contains("dts:x", StringComparison.Ordinal))
        {
            return "DTS-HD";
        }
        if (lower.Contains("dts", StringComparison.Ordinal))
        {
            return "DTS";
        }
        return eac3 ? "EAC3"
            : lower.Contains("aac", StringComparison.Ordinal) ? "AAC"
            : lower.Contains("flac", StringComparison.Ordinal) ? "FLAC"
            : codec.ToUpperInvariant();
    }

    /// <summary>A subtitle row's title: its language's name, "Unknown" without one (web: getLanguageName).</summary>
    public static string SubtitleLanguage(string? language) =>
        string.IsNullOrWhiteSpace(language) ? AppText.Get("web.languageName.unknown") : LanguageName(language);

    /// <summary>"ASS", "SRT", "VTT", "PGS", "DVD", "DVB"; empty for any other codec (web: getSubtitleFormatLabel).</summary>
    public static string SubtitleFormat(string? codec) => codec?.Trim().ToLowerInvariant() switch
    {
        "ass" or "ssa" => "ASS",
        "srt" or "subrip" => "SRT",
        "vtt" or "webvtt" => "VTT",
        "pgs" or "hdmv_pgs_subtitle" => "PGS",
        "dvd_subtitle" => "DVD",
        "dvb_subtitle" => "DVB",
        _ => "",
    };

    /// <summary>
    /// The name of a track's file without its folders, whichever separator the server's paths use, so a menu never shows
    /// where the server keeps its media (as the server names its inventory's tracks: filepath.Base); null without one.
    /// </summary>
    public static string? FileLabel(string? fileName)
    {
        string name = fileName?.Trim() ?? "";
        name = name[(name.LastIndexOfAny(['/', '\\']) + 1)..].Trim();
        return name.Length > 0 ? name : null;
    }

    /// <summary>"External", "Downloaded", else "Embedded".</summary>
    public static string SubtitleSource(string? source) => source switch
    {
        SubtitleSources.External => AppText.Get("web.subtitles.menu.source.external"),
        SubtitleSources.Downloaded => AppText.Get("web.subtitles.menu.source.downloaded"),
        _ => AppText.Get("web.subtitles.menu.source.embedded"),
    };

    /// <summary>A track's own label under its row, unless it only repeats the language or the format; empty then.</summary>
    public static string SubtitleDetail(string? label, string? language, string languageName, string? codec)
    {
        string text = label?.Trim() ?? "";
        if (text.Length == 0 || text == language || text == languageName)
        {
            return "";
        }
        string plain = FormatName(text);
        return plain.Length > 0 && (plain == FormatName(codec) || plain == FormatName(SubtitleFormat(codec))) ? "" : text;
    }

    private static string FormatName(string? value) =>
        new((value ?? "").ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());

    /// <summary>"7.1", "5.1", "stereo", "3 ch"; empty when unknown (web: formatChannels).</summary>
    public static string Channels(int channels) => MediaText.Channels(channels);

    /// <summary>
    /// The English name of a track language: "German" for <c>de</c>, <c>ger</c> or <c>deu</c>, "Portuguese (Brazil)" for
    /// <c>pt-BR</c>; a name older files carry as it is; "Unknown language (xx)" for a code nobody knows.
    /// </summary>
    public static string LanguageName(string? language)
    {
        string tag = language?.Trim().Replace('_', '-') ?? "";
        if (tag.Length == 0)
        {
            return "";
        }
        if (EnglishName(tag) is { } name)
        {
            return name;
        }
        if (tag.Length > 3)
        {
            // "english", "Brazilian Portuguese": a name, not a code.
            return string.Join(' ', tag.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries)
                .Select(word => char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant()));
        }
        return AppText.Get("web.languageName.unknownTag", ("tag", tag));
    }

    private static string? EnglishName(string tag)
    {
        string[] parts = tag.Split('-');
        string primary = parts[0].ToLowerInvariant();
        if (primary == "und")
        {
            return "Unknown language";
        }
        if (TrackLanguages.Culture(primary) is not { } language)
        {
            return null;
        }
        if (parts.Length > 1)
        {
            try
            {
                // ICU names the variant as CLDR does: "Portuguese (Brazil)", "Serbian (Latin)".
                return CultureInfo.GetCultureInfo(language.TwoLetterISOLanguageName + "-" + string.Join('-', parts[1..]), predefinedOnly: true).EnglishName;
            }
            catch (CultureNotFoundException)
            {
                // An unknown region or script: the language alone.
            }
        }
        return language.EnglishName;
    }

    /// <summary>Whether <paramref name="text"/> names Atmos as a word; "Atmospheric" does not (web: mentionsAtmos).</summary>
    internal static bool MentionsAtmos(string? text) => !string.IsNullOrEmpty(text) && AtmosWord().IsMatch(text);

    // The profile and the titles can name Atmos too; some releases only say so in the title.
    private static bool MentionsAtmos(WatchAudioTrack track) =>
        MentionsAtmos(Join(" ", track.Profile, track.Title, track.EmbeddedTitle));

    private static bool CanCarryAtmos(string lowerCodec) =>
        lowerCodec.Contains("truehd", StringComparison.Ordinal) || lowerCodec.Contains("eac3", StringComparison.Ordinal)
        || lowerCodec.Contains("e-ac-3", StringComparison.Ordinal) || !NonAtmosCodecs.Any(family => lowerCodec.Contains(family, StringComparison.Ordinal));

    private static string Join(string separator, params string?[] parts) =>
        string.Join(separator, parts.Where(part => !string.IsNullOrEmpty(part)));

    private static string? NonBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex(@"[\s()·,]+")]
    private static partial Regex TitleSeparators();

    [GeneratedRegex(@"^[0-9]{1,3}(?:-bit)?$", RegexOptions.IgnoreCase)]
    private static partial Regex FormatNumber();

    [GeneratedRegex(@"\batmos\b", RegexOptions.IgnoreCase)]
    private static partial Regex AtmosWord();
}
