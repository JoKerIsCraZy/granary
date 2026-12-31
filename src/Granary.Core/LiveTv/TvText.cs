using System.Globalization;
using System.Text.RegularExpressions;
using Granary.Core.Api.LiveTv;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.LiveTv;

/// <summary>
/// What Live TV writes about channels and programs, the same wherever they are drawn (the web's
/// <c>components/tv/programText.ts</c>, <c>onNowText.ts</c> and <c>lib/tv/onNow.ts</c>).
/// </summary>
public static partial class TvText
{
    /// <summary>Between two facts on one line.</summary>
    public const string Separator = " · ";

    // The server cuts a summary's overview to this many characters, and may give up a few more (docs/tv-api.md).
    private const int OverviewCut = 280;
    private const int OverviewCutBackoff = 16;

    private static readonly TimeSpan ShortSpan = TimeSpan.FromMinutes(2);

    /// <summary>A channel as one phrase, "12 Daily News": its number, when it has one, and its name.</summary>
    public static string ChannelName(TvChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return string.IsNullOrEmpty(channel.Number) ? channel.Name : $"{channel.Number} {channel.Name}";
    }

    /// <summary>
    /// The title a program is known by: its series for an episode, else its own, with its year. The library's, in the
    /// profile's language, before the guide's.
    /// </summary>
    public static string Heading(TvSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var (program, summary) = slot;
        string title = FirstOf(summary?.SeriesTitle, summary?.Title) ?? program.Title;
        return TitleWithYear(title, summary?.Year ?? program.Year);
    }

    /// <summary>"The Glass Horizon (2024)"; the title alone without a year, or when it already ends with it.</summary>
    public static string TitleWithYear(string title, int? year)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (year is not > 0)
        {
            return title;
        }
        string text = year.Value.ToString(CultureInfo.InvariantCulture);
        string end = title.TrimEnd();
        if (end.EndsWith(')') && end[..^1].TrimEnd() is var inside && inside.EndsWith(text, StringComparison.Ordinal)
            && inside[..^text.Length].TrimEnd().EndsWith('('))
        {
            return title;
        }
        return AppText.Get("web.tv.program.titleYear", ("title", title), ("year", text));
    }

    /// <summary>
    /// An episode's line under its series, "S2:E6 · The Lighthouse"; empty for a movie. Without a season there is no code, so
    /// an untitled episode is named by its number.
    /// </summary>
    public static string EpisodeLine(TvSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var (code, name) = EpisodeParts(slot.Program, slot.Summary);
        return code.Length > 0 && name.Length > 0 ? code + Separator + name : code + name;
    }

    /// <summary>The same in its two parts, "S2:E6" and "The Lighthouse", either of them empty.</summary>
    public static (string Code, string Name) EpisodeParts(TvProgram program, TvProgramSummary? summary = null)
    {
        ArgumentNullException.ThrowIfNull(program);
        int? season = summary?.SeasonNumber ?? program.SeasonNumber;
        int? episode = summary?.EpisodeNumber ?? program.EpisodeNumber;
        string? title = FirstOf(summary?.Type == "episode" ? summary.Title : null, program.Subtitle)?.Trim();
        // The English default the server stores for an untitled episode is no title.
        string? own = title is { Length: > 0 } && !(episode is int n && title == string.Create(CultureInfo.InvariantCulture, $"Episode {n}")) ? title : null;
        if (season is int s && episode is int e)
        {
            string code = AppText.Get("web.player.episode.code", ("season", s.ToString(CultureInfo.InvariantCulture)),
                ("episode", e.ToString(CultureInfo.InvariantCulture)));
            return (code, own ?? "");
        }
        return ("", own ?? (episode is int number ? AppText.Get("web.detail.episodes.numbered", ("episode", number)) : ""));
    }

    /// <summary>The line under a program's title: the episode, else its first two genres and its rating.</summary>
    public static string SecondLine(TvSlot slot)
    {
        string episode = EpisodeLine(slot);
        if (episode.Length > 0)
        {
            return episode;
        }
        var (program, summary) = slot;
        IEnumerable<string?> facts = [.. (summary?.Genres ?? []).Take(2), FirstOf(summary?.ContentRating, program.Rating)];
        return string.Join(Separator, facts.Where(fact => !string.IsNullOrWhiteSpace(fact)));
    }

    /// <summary>"8:00 PM – 9:30 PM" on the zone's clock; to the second for a clip that minutes would misread.</summary>
    public static string TimeRange(DateTimeOffset start, DateTimeOffset end, TvZone zone)
    {
        var times = Times(start, end, zone);
        return AppText.Get("web.tv.cell.timeRange", ("start", times.Start), ("end", times.End));
    }

    /// <summary>The two times of <see cref="TimeRange"/>, for a text that has them apart.</summary>
    public static (string Start, string End) Times(DateTimeOffset start, DateTimeOffset end, TvZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        bool seconds = IsShortSpan(start, end) || zone.Time(start) == zone.Time(end);
        return (zone.Time(start, seconds), zone.Time(end, seconds));
    }

    /// <summary>When a program of about now starts: "9:00 PM", "Tomorrow 1:00 AM", or with its day on any other.</summary>
    public static string UpcomingTime(DateTimeOffset start, DateTimeOffset now, TvZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        string time = zone.Time(start);
        int days = (zone.At(start).Date - zone.At(now).Date).Days;
        return days switch
        {
            0 => time,
            1 => $"{AppText.Get("web.tv.guide.tomorrow")} {time}",
            _ => $"{zone.Day(start, isShort: true)} {time}",
        };
    }

    /// <summary>How long is left, "37m": rounded up, so it never says zero while the program is on.</summary>
    public static string TimeLeft(DateTimeOffset end, DateTimeOffset now) =>
        Minutes(Math.Max(1, (int)Math.Ceiling((end - now).TotalMinutes)));

    /// <summary>As <see cref="TimeLeft"/>, counted in seconds under a minute: "12s".</summary>
    public static string TimeLeftExact(DateTimeOffset end, DateTimeOffset now) =>
        end - now >= TimeSpan.FromMinutes(1) ? TimeLeft(end, now) : Seconds(Math.Max(1, (int)Math.Ceiling((end - now).TotalSeconds)));

    /// <summary>"37m left".</summary>
    public static string LeftLabel(string time) => AppText.Get("web.tv.progress.timeLeft", ("time", time));

    /// <summary>How long a program runs, "1h 20m"; at least a minute.</summary>
    public static string SlotLength(DateTimeOffset start, DateTimeOffset end) =>
        Minutes(Math.Max(1, (int)Math.Round((end - start).TotalMinutes, MidpointRounding.AwayFromZero)));

    /// <summary>"18 short programs": a run of them the guide shows as one entry, which has no title.</summary>
    public static string ShortPrograms(int count) => AppText.Get("web.tv.block.count", ("count", count));

    /// <summary>How long each of <paramref name="count"/> programs in a span runs on average: "3m", and "12s" under a minute.</summary>
    public static string AverageLength(TimeSpan span, int count)
    {
        var each = span / Math.Max(1, count);
        return each >= TimeSpan.FromMinutes(1) ? Minutes((int)Math.Round(each.TotalMinutes, MidpointRounding.AwayFromZero))
            : Seconds(Math.Max(1, (int)Math.Round(each.TotalSeconds, MidpointRounding.AwayFromZero)));
    }

    /// <summary>
    /// A summary's overview, to read. One the server cut stops inside a word: it goes back to the last whole one and ends in an
    /// ellipsis. The server does not say that it cut, so a text of that length which does not end a sentence counts as cut.
    /// </summary>
    public static string Overview(string? overview)
    {
        string text = (overview ?? "").Trim();
        if (text.EnumerateRunes().Count() < OverviewCut - OverviewCutBackoff || SentenceEnd().IsMatch(text))
        {
            return text;
        }
        int space = text.LastIndexOfAny([' ', '\n', '\t', '\u00A0']);
        // A text without spaces (many scripts have none) keeps every character.
        string kept = space > text.Length / 2 ? text[..space] : text;
        return kept.TrimEnd(' ', '\n', '\t', '\r', '\u00A0', ',', ';', ':', '\u2013', '\u2014', '-') + "\u2026";
    }

    /// <summary>What a program is, in a word: "Movie", "Sports"; null for a kind this build does not know.</summary>
    public static string? KindName(string? kind) => kind switch
    {
        "movie" => AppText.Get("web.tv.kind.movie"),
        "series" => AppText.Get("web.tv.kind.series"),
        "sports" => AppText.Get("web.tv.kind.sports"),
        "news" => AppText.Get("web.tv.kind.news"),
        "kids" => AppText.Get("web.tv.kind.kids"),
        "music" => AppText.Get("web.tv.kind.music"),
        "documentary" => AppText.Get("web.tv.kind.documentary"),
        "shopping" => AppText.Get("web.tv.kind.shopping"),
        _ => null,
    };

    /// <summary>What a person did for a program: "Director", "Cast"; null for a role this build does not know.</summary>
    public static string? RoleName(string role) => role switch
    {
        "director" => AppText.Get("web.tv.credit.director"),
        "actor" => AppText.Get("web.tv.credit.actor"),
        "writer" => AppText.Get("web.tv.credit.writer"),
        "adapter" => AppText.Get("web.tv.credit.adapter"),
        "producer" => AppText.Get("web.tv.credit.producer"),
        "composer" => AppText.Get("web.tv.credit.composer"),
        "editor" => AppText.Get("web.tv.credit.editor"),
        "presenter" => AppText.Get("web.tv.credit.presenter"),
        "commentator" => AppText.Get("web.tv.credit.commentator"),
        "guest" => AppText.Get("web.tv.credit.guest"),
        _ => null,
    };

    private static string Minutes(int minutes) => DetailText.Runtime(minutes) ?? "";

    private static string Seconds(int seconds) => AppText.Get("web.tv.block.seconds", ("count", seconds), ("count_text", AppText.Number(seconds)));

    // A clip from 10:06:43 to 10:07:03 shown as "10:06 – 10:07" reads as a minute long.
    private static bool IsShortSpan(DateTimeOffset start, DateTimeOffset end) =>
        end - start < ShortSpan && (start.UtcTicks % TimeSpan.TicksPerMinute != 0 || end.UtcTicks % TimeSpan.TicksPerMinute != 0);

    private static string? FirstOf(params ReadOnlySpan<string?> texts)
    {
        foreach (string? text in texts)
        {
            if (!string.IsNullOrEmpty(text))
            {
                return text;
            }
        }
        return null;
    }

    [GeneratedRegex("[.!?\u2026\u3002\uFF01\uFF1F][\"'\u201D\u2019)\\]]*$")]
    private static partial Regex SentenceEnd();
}
