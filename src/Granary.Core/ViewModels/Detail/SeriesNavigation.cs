using System.Globalization;
using System.Text.RegularExpressions;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Detail;

/// <summary>An episode the series page's search found: its own code and title, and the row whose card plays it.</summary>
/// <param name="RowId">The listed row that plays it: the episode itself, or the first of a file that holds several.</param>
public sealed record EpisodeMatch(string Id, string RowId, int EpisodeNumber, string Code, string Title)
{
    public string AccessibleName => Title.Length > 0 ? $"{Code}, {Title}" : Code;
}

/// <summary>
/// Which season a series' page opens on, its episodes in ranges of 50 and the search among them, as the web's
/// <c>pages/ItemDetail/seriesNavigation.ts</c>.
/// </summary>
public static partial class SeriesNavigation
{
    /// <summary>How many cards a range holds, episodes and the places of missing ones alike.</summary>
    public const int EpisodesPerRange = 50;

    /// <summary>
    /// The season <paramref name="wanted"/> by number, null when the series has none of it. Without one: the season of the
    /// episode Play starts, else one in progress, one partly watched, the first regular one, the specials.
    /// </summary>
    public static Season? SelectSeason(IReadOnlyList<Season> seasons, int? wanted, int? playSeason, string? playId)
    {
        ArgumentNullException.ThrowIfNull(seasons);
        if (wanted is not null)
        {
            return seasons.FirstOrDefault(s => s.SeasonNumber == wanted);
        }
        return seasons.FirstOrDefault(s => s.SeasonNumber == playSeason)
            ?? (string.IsNullOrEmpty(playId) ? null : seasons.FirstOrDefault(s => s.PlayContentId == playId))
            ?? seasons.FirstOrDefault(s => s.UserData is { InProgressCount: > 0 })
            ?? seasons.FirstOrDefault(s => s.UserData is { WatchedCount: > 0, Played: false })
            ?? seasons.FirstOrDefault(s => !DetailFacts.IsSpecials(s))
            ?? seasons.FirstOrDefault();
    }

    /// <summary>The listed row that plays the episode: its own, or the one whose file holds it among others.</summary>
    public static Episode? RowOf(IReadOnlyList<Episode> rows, string? id)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return string.IsNullOrEmpty(id) ? null : rows.FirstOrDefault(r => r.ContentId == id || r.SpannedEpisodes.Any(part => part.ContentId == id));
    }

    /// <summary>"S01E05" for the episode a row plays: the row's own code, or that of the later episode <paramref name="id"/> names.</summary>
    public static string CodeOf(Episode row, string? id)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DetailText.EpisodeCode(row.SeasonNumber, row.SpannedEpisodes.FirstOrDefault(part => part.ContentId == id)?.EpisodeNumber ?? row.EpisodeNumber);
    }

    /// <summary>The last range's number, from 0.</summary>
    public static int LastRange(int entries) => Math.Max(0, (entries - 1) / EpisodesPerRange);

    /// <summary>"1–50", by the numbers of the range's first and last entry: numbering may have gaps, or start at 700.</summary>
    public static string RangeLabel(IReadOnlyList<DetailEpisodeEntry> entries, int range)
    {
        ArgumentNullException.ThrowIfNull(entries);
        int start = range * EpisodesPerRange;
        if (range < 0 || start >= entries.Count)
        {
            return "";
        }
        int first = entries[start].FirstNumber;
        int last = entries[Math.Min(start + EpisodesPerRange, entries.Count) - 1].LastNumber;
        string from = first.ToString(CultureInfo.InvariantCulture);
        return first == last ? from
            : AppText.Get("web.detail.episodes.numberRange", ("start", from), ("end", last.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// The episodes <paramref name="query"/> means: a number ("12", "E12", "S02E12", "episode 12"), or part of a title or air
    /// date. Those with the number come first, so Enter opens episode 12 before a title that contains it. A file that holds
    /// several episodes is found by each of them.
    /// </summary>
    public static IReadOnlyList<EpisodeMatch> Find(IReadOnlyList<Episode> rows, string? query)
    {
        ArgumentNullException.ThrowIfNull(rows);
        string term = query?.Trim().ToLowerInvariant() ?? "";
        if (term.Length == 0)
        {
            return [];
        }
        var code = NumberQuery().Match(term);
        int? season = code.Success ? Number(code.Groups[1]) : null;
        int? number = code.Success ? Number(code.Groups[2]) : null;
        // A bare number may also be in a title ("1984") or a date; "E12" may not.
        bool searchesText = !code.Success || term.All(char.IsAsciiDigit);
        List<EpisodeMatch> exact = [];
        List<EpisodeMatch> others = [];
        foreach (var row in rows)
        {
            if (season is not null && season != row.SeasonNumber)
            {
                continue;
            }
            bool onDate = searchesText && row.AirDate?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
            Add(row.ContentId, row.EpisodeNumber, row.Title);
            foreach (var part in row.SpannedEpisodes)
            {
                Add(part.ContentId, part.EpisodeNumber, part.Title);
            }

            void Add(string id, int episode, string title)
            {
                bool byNumber = number is not null && episode == number;
                if (id.Length > 0 && (byNumber || onDate || (searchesText && title.Contains(term, StringComparison.OrdinalIgnoreCase))))
                {
                    (byNumber ? exact : others).Add(new EpisodeMatch(id, row.ContentId, episode, DetailText.EpisodeCode(row.SeasonNumber, episode),
                        DetailText.OwnTitle(episode, title) ?? ""));
                }
            }
        }
        return [.. exact, .. others];
    }

    // Null for a number no episode can have.
    private static int? Number(Group digits) =>
        digits.Success ? int.TryParse(digits.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1 : null;

    [GeneratedRegex(@"^(?:s([0-9]+)\s*)?(?:e(?:p(?:isode)?)?\.?|#)?\s*([0-9]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberQuery();
}
