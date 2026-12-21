using System.Text.RegularExpressions;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player;

/// <summary>One source in the web's subtitleTranslateRequest.ts. A filtered row keeps its original ordinal.</summary>
public sealed partial record SubtitleAiSource(int Index, string Language, string Label)
{
    public override string ToString() => Label;

    internal static IReadOnlyList<SubtitleAiSource> Subtitles(IReadOnlyList<SubtitleInventoryItem> inventory)
    {
        var sources = inventory.Where(CanTranslate).Select(Subtitle).ToArray();
        return DistinctLabels(sources);
    }

    // ffmpeg can extract embedded text. The server itself parses only SRT and WebVTT from sidecars.
    private static bool CanTranslate(SubtitleInventoryItem track)
    {
        string codec = track.Codec?.Trim().ToLowerInvariant() ?? "";
        return track.CombinedIndex >= 0 && track.Source switch
        {
            SubtitleSources.Embedded => !SubtitleAutoSelection.IsBitmap(codec) && codec is not ("dvdsub" or "dvb_teletext" or "sup"),
            SubtitleSources.External or SubtitleSources.Downloaded => codec is "srt" or "subrip" or "vtt" or "webvtt",
            _ => false,
        };
    }

    private static SubtitleAiSource Subtitle(SubtitleInventoryItem track)
    {
        string language = TrackText.SubtitleLanguage(track.Language);
        string title = TrackText.SubtitleDetail(track.Label, track.Language, language, track.Codec);
        var parts = new List<string> { language };
        if (title.Length > 0)
        {
            parts.Add(title);
        }
        if (track.Forced && (!Forced().IsMatch(title) || NotForced().IsMatch(title)))
        {
            parts.Add(AppText.Get("web.subtitles.translate.forced"));
        }
        if (track.HearingImpaired && (!HearingImpaired().IsMatch(title) || NotHearingImpaired().IsMatch(title)))
        {
            parts.Add(AppText.Get("web.subtitles.translate.sdh"));
        }
        parts.Add(track.Source switch
        {
            SubtitleSources.External => AppText.Get("web.subtitles.translate.source.external"),
            SubtitleSources.Downloaded => AppText.Get("web.subtitles.translate.source.downloaded"),
            _ => AppText.Get("web.subtitles.translate.source.embedded"),
        });
        return new SubtitleAiSource(track.CombinedIndex, LanguageCode(track.Language), string.Join(" · ", parts));
    }

    internal static IReadOnlyList<SubtitleAiSource> Audio(IReadOnlyList<WatchAudioTrack> tracks) =>
        DistinctLabels(tracks.Select((track, index) =>
        {
            string language = TrackText.LanguageName(track.Language);
            string label = language.Length > 0 ? language : AppText.Get("web.subtitles.translate.audioTrackNumber", ("number", index + 1));
            if (!string.IsNullOrWhiteSpace(track.Layout))
            {
                label += " · " + track.Layout;
            }
            if (track.Default)
            {
                label += " · " + AppText.Get("web.subtitles.translate.audioDefault");
            }
            return new SubtitleAiSource(index, LanguageCode(track.Language), label);
        }).ToArray());

    private static string LanguageCode(string? language) =>
        TrackLanguages.Key(language) is { Length: 2 or 3 } key && key.All(char.IsAsciiLetter) ? key : "";

    private static SubtitleAiSource[] DistinctLabels(SubtitleAiSource[] sources)
    {
        var counts = sources.CountBy(s => s.Label).ToDictionary();
        var used = sources.Where(s => counts[s.Label] == 1).Select(s => s.Label).ToHashSet();
        for (int i = 0; i < sources.Length; i++)
        {
            var source = sources[i];
            if (counts[source.Label] > 1)
            {
                string numbered = AppText.Get("web.subtitles.translate.trackNumbered", ("label", source.Label), ("number", source.Index + 1));
                string label = numbered;
                for (int n = 2; !used.Add(label); n++)
                {
                    label = AppText.Get("web.subtitles.translate.duplicate", ("label", numbered), ("count", n));
                }
                sources[i] = source with { Label = label };
            }
        }
        return sources;
    }

    [GeneratedRegex(@"\bforced\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Forced();

    [GeneratedRegex(@"\b(?:non|not)[\s-]*forced\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotForced();

    [GeneratedRegex(@"\b(?:sdh|cc|hearing)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HearingImpaired();

    [GeneratedRegex(@"\b(?:non|not)[\s-]*(?:sdh|cc|hearing)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotHearingImpaired();
}
