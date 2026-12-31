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

    /// <summary>"S03E01 · Chapter 1", or the code alone for an episode without a title.</summary>
    public static string EpisodeTitle(int season, int episode, string? title)
    {
        string code = EpisodeCode(season, episode);
        return string.IsNullOrWhiteSpace(title) ? code : $"{code} · {title.Trim()}";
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
            ? AppText.Get("web.detail.episodeRangeCode", ("season", TwoDigits(episode.SeasonNumber)), ("start", TwoDigits(episode.EpisodeNumber)),
                ("end", TwoDigits(end)))
            : EpisodeCode(episode.SeasonNumber, episode.EpisodeNumber);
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

    /// <summary>A season's own name when it says more than its number ("Staffel 3"), else <see cref="SeasonLabel"/> (web: getSeasonDisplayTitle).</summary>
    public static string SeasonDisplayTitle(int seasonNumber, string? title, bool isSpecials = false)
    {
        if (isSpecials || seasonNumber == 0)
        {
            return AppText.Get("web.detail.seasons.specials");
        }
        return IsOwnSeasonName(seasonNumber, title) ? title!.Trim() : SeasonLabel(seasonNumber);
    }

    /// <summary>
    /// Whether a season's title from the server is a name of its own ("Staffel 3", "The Return"): not empty, and not the
    /// English "Season 3" or "Specials" the server gives a season without one, which shows in the language on screen
    /// instead. The web's getSeasonDisplayTitle compares with the English the same way.
    /// </summary>
    public static bool IsOwnSeasonName(int seasonNumber, string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return false;
        }
        string unnamed = seasonNumber == 0 ? "Specials" : string.Create(CultureInfo.InvariantCulture, $"Season {seasonNumber}");
        return !string.Equals(title.Trim(), unnamed, StringComparison.Ordinal);
    }
}
