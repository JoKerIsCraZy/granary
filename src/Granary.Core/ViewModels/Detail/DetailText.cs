using System.Globalization;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Detail;

/// <summary>
/// Detail page wording as Silo's web client has it (web/src/lib/mediaFormat.ts, web/src/pages/ItemDetail).
/// Chip texts are upper-cased by <see cref="DetailFacts"/>, not here.
/// </summary>
public static class DetailText
{
    /// <summary>"1h 49m", "52m", in the web's words (lib/mediaFormat.ts, formatRuntimeMinutes); null without a runtime.</summary>
    public static string? Runtime(int? minutes) => minutes switch
    {
        null or <= 0 => null,
        >= 60 => AppText.Get("web.common.format.runtime.hoursMinutes", ("hours", minutes.Value / 60), ("minutes", minutes.Value % 60)),
        _ => AppText.Get("web.common.format.runtime.minutes", ("count", minutes.Value), ("count_text", AppText.Number(minutes.Value))),
    };

    /// <summary>
    /// An episode's own title; null when it has none or only the "Episode 4" the server stores for an untitled one, as the
    /// web's <c>episodeOwnTitle</c>.
    /// </summary>
    public static string? OwnEpisodeTitle(int? number, string? title) =>
        title?.Trim() is { Length: > 0 } own && !(number is { } episode && own == string.Create(CultureInfo.InvariantCulture, $"Episode {episode}"))
            ? own
            : null;

    /// <summary>The year of a <c>YYYY-MM-DD</c> date, or null when it has none.</summary>
    public static string? YearOf(string? isoDate) =>
        isoDate is { Length: >= 4 }
        && int.TryParse(isoDate.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int year)
        && year > 0
            ? year.ToString(CultureInfo.InvariantCulture)
            : null;

    public static string? Year(int? year) => year is > 0 ? year.Value.ToString(CultureInfo.InvariantCulture) : null;

    /// <summary>"2021–2026" from a series' first and last air dates; a single year when both match or the end is unknown.</summary>
    public static string? AirYears(string? firstAirDate, string? lastAirDate, int? year)
    {
        string? first = YearOf(firstAirDate) ?? Year(year);
        if (first is null)
        {
            return null;
        }
        string? last = YearOf(lastAirDate);
        return last is not null && last != first ? $"{first}–{last}" : first;
    }

    /// <summary>A server date (<c>2026-10-23</c>) as the web shows an air date: "Oct 23, 2026" (formatDate, "medium").</summary>
    public static string? Date(string? isoDate) =>
        DateOnly.TryParseExact(isoDate?.Length >= 10 ? isoDate[..10] : isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? DateText.MediumDate(date.ToDateTime(TimeOnly.MinValue))
            : null;

    /// <summary>"S03E01 · Chapter 1", or the code alone for an episode without a title of its own.</summary>
    public static string EpisodeTitle(int season, int episode, string? title) =>
        OwnTitle(episode, title) is { } own ? $"{EpisodeCode(season, episode)} · {own}" : EpisodeCode(season, episode);

    /// <summary>
    /// An episode's own title, null when it has none or only the English "Episode 5" the server gives one without a title:
    /// its code says as much (the web's episodeOwnTitle).
    /// </summary>
    public static string? OwnTitle(int episode, string? title)
    {
        string? own = title?.Trim();
        return string.IsNullOrEmpty(own) || own == string.Create(CultureInfo.InvariantCulture, $"Episode {episode}") ? null : own;
    }

    /// <summary>"S03E01", in the web's words (<c>web.detail.episodeCode</c>): two digits each, Latin in every language, as the cards write it.</summary>
    public static string EpisodeCode(int season, int episode) => AppText.Get("web.detail.episodeCode",
        ("season", season.ToString("00", CultureInfo.InvariantCulture)), ("episode", episode.ToString("00", CultureInfo.InvariantCulture)));

    /// <summary>
    /// "S12E15–E16", the code of a row whose video holds several episodes (<c>web.detail.episodeRangeCode</c>, the web's
    /// formatEpisodeRangeCode); "S12E15" for a single episode.
    /// </summary>
    public static string EpisodeCode(Episode episode)
    {
        ArgumentNullException.ThrowIfNull(episode);
        return episode.RangeEnd is { } end
            ? EpisodeRangeCode(episode.SeasonNumber, episode.EpisodeNumber, end)
            : EpisodeCode(episode.SeasonNumber, episode.EpisodeNumber);
    }

    /// <summary>"S01E04–E07" for the episodes from <paramref name="first"/> to <paramref name="last"/>.</summary>
    public static string EpisodeRangeCode(int season, int first, int last) => AppText.Get("web.detail.episodeRangeCode",
        ("season", TwoDigits(season)), ("start", TwoDigits(first)), ("end", TwoDigits(last)));

    /// <summary>"S12E15–E16 · Finale": a row's code and its first episode's own title, if it has one.</summary>
    public static string RowTitle(Episode episode)
    {
        ArgumentNullException.ThrowIfNull(episode);
        return OwnTitle(episode.EpisodeNumber, episode.Title) is { } own ? $"{EpisodeCode(episode)} · {own}" : EpisodeCode(episode);
    }

    /// <summary>"2 episodes" for a row whose video holds several (the web's EpisodeRangeBadge); null for a single episode.</summary>
    public static string? EpisodesPlayed(Episode episode)
    {
        ArgumentNullException.ThrowIfNull(episode);
        int count = 1 + episode.SpannedEpisodes.Count;
        return count > 1 ? AppText.Get("web.detail.episodes.rangeBadge", ("count", count), ("count_text", AppText.Number(count))) : null;
    }

    private static string TwoDigits(int number) => number.ToString("00", CultureInfo.InvariantCulture);

    /// <summary>"Season 3", or "Specials" for season 0, in the language on screen.</summary>
    public static string SeasonLabel(int seasonNumber) => seasonNumber == 0
        ? AppText.Get("web.detail.seasons.specials")
        : AppText.Get("web.detail.seasons.numbered", ("season", seasonNumber));

    /// <summary>
    /// A season's name on screen, always by its number: titles are metadata anyone may edit, and viewers know a season by its
    /// number (the web's getSeasonDisplayTitle).
    /// </summary>
    public static string SeasonDisplayTitle(Season season)
    {
        ArgumentNullException.ThrowIfNull(season);
        return SeasonLabel(season.IsSpecials == true ? 0 : season.SeasonNumber);
    }
}
