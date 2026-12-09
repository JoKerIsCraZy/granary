using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Requests;
using Granary.Core.People;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Tmdb;

/// <summary>
/// A person's movies and series as TMDB lists them, read with the user's own key (<see cref="TmdbKey"/>): without a key
/// nothing is asked. Cast and crew credits of one title become one entry, best known first by TMDB's popularity. Talk
/// and news shows, appearances as themselves, thanks and adult titles are left out: by popularity alone they would stand before
/// the films an actor is known for. A failure (a key TMDB no longer takes, too many requests, no connection, an answer
/// that is not the credits) is logged by its status or kind and gives no titles.
/// </summary>
public sealed partial class TmdbPersonTitles(TmdbKey key, TmdbApi api, ILogger<TmdbPersonTitles> logger) : IPersonTitleSource
{
    /// <summary>The credits read of each list (cast, crew); a list longer than this is cut.</summary>
    internal const int MaxCredits = TmdbCombinedCredits.MaxCredits;

    /// <summary>The titles given at most.</summary>
    internal const int MaxTitles = 500;

    internal const int MaxTitleLength = 200;

    internal const int MaxRoleLength = 120;

    // TMDB's TV genres (GET /3/genre/tv/list): News and Talk.
    private const int NewsGenre = 10763;
    private const int TalkGenre = 10767;

    // The crew "job" of someone a title only thanks.
    private const string ThanksJob = "Thanks";

    public async ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default) =>
        await key.GetAsync(cancellationToken).ConfigureAwait(false) is not null;

    public async Task<IReadOnlyList<PersonTitle>> ListAsync(Person person, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (PersonId(person.TmdbId) is not { } id || await key.GetAsync(cancellationToken).ConfigureAwait(false) is not { } token)
        {
            return [];
        }
        try
        {
            var credits = await api.GetCombinedCreditsAsync(token, id, Language(AppText.Language.Tag), cancellationToken).ConfigureAwait(false);
            return Merge(credits);
        }
        catch (TmdbException ex)
        {
            logger.LogWarning("TMDB answered {Status} for a person's credits", ex.Status);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("TMDB could not be asked for a person's credits (network {Error})", ex.HttpRequestError);
        }
        catch (JsonException)
        {
            logger.LogWarning("TMDB's answer for a person's credits could not be read");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("TMDB did not answer in time for a person's credits");
        }
        return [];
    }

    /// <summary>TMDB's id of a person as the server names it: digits, a positive number; null for anything else.</summary>
    internal static long? PersonId(string? tmdbId) =>
        long.TryParse(tmdbId, NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0 ? id : null;

    /// <summary>
    /// The app's language as TMDB's <c>language</c> takes it: "de", "pt-BR", "zh-CN" for Simplified Chinese; null (TMDB's
    /// own choice) for a tag that has no such form.
    /// </summary>
    internal static string? Language(string tag) => tag switch
    {
        "en" => "en-US",
        "zh-Hans" => "zh-CN",
        _ => LanguageForm().IsMatch(tag) ? tag : null,
    };

    /// <summary>The credits as titles: each movie or series once, a part played before a job, best known first.</summary>
    internal static IReadOnlyList<PersonTitle> Merge(TmdbCombinedCredits credits)
    {
        ArgumentNullException.ThrowIfNull(credits);
        var titles = new Dictionary<(string MediaType, long Id), Entry>();
        foreach (var credit in (credits.Cast ?? []).Take(MaxCredits))
        {
            Add(titles, credit, isCast: true);
        }
        foreach (var credit in (credits.Crew ?? []).Take(MaxCredits))
        {
            Add(titles, credit, isCast: false);
        }
        return [.. titles.Values
            // Someone who only ever appears as themselves in a title did not work on it.
            .Where(entry => !entry.OnlyAsSelf)
            .OrderByDescending(entry => entry.Popularity)
            .ThenByDescending(entry => entry.VoteCount)
            .ThenByDescending(entry => entry.Title.Year ?? 0)
            .ThenBy(entry => entry.Title.TmdbId)
            .Take(MaxTitles)
            .Select(entry => entry.Title)];
    }

    private static void Add(Dictionary<(string MediaType, long Id), Entry> titles, TmdbCredit? credit, bool isCast)
    {
        if (credit is not { Id: > 0, Adult: not true } || MediaTypeOf(credit.MediaType) is not { } mediaType)
        {
            return;
        }
        bool isSeries = mediaType == "series";
        if (isSeries && credit.GenreIds is { } genres && (genres.Contains(TalkGenre) || genres.Contains(NewsGenre)))
        {
            return;
        }
        if (Text(isSeries ? credit.Name : credit.Title, MaxTitleLength) is not { } title)
        {
            return;
        }
        string? character = isCast ? Text(credit.Character, MaxRoleLength) : null;
        bool asSelf = isCast && character is not null && AsSelf().IsMatch(character);
        string? job = isCast ? null : Text(credit.Job, MaxRoleLength);
        if (!isCast && job == ThanksJob)
        {
            return;
        }
        var id = (mediaType, credit.Id);
        if (!titles.TryGetValue(id, out var entry))
        {
            // NaN or a number beyond sense would upset the order: such a title is the least known.
            double popularity = credit.Popularity is { } p && double.IsFinite(p) && p > 0 ? p : 0;
            titles[id] = new Entry(
                new PersonTitle(mediaType, credit.Id, title)
                {
                    OriginalTitle = Text(isSeries ? credit.OriginalName : credit.OriginalTitle, MaxTitleLength),
                    Year = Year(isSeries ? credit.FirstAirDate : credit.ReleaseDate),
                    // Only a TMDB image file's name is kept; the card's address is made from it (TmdbImages.Poster).
                    PosterPath = TmdbImages.Poster(credit.PosterPath) is null ? null : credit.PosterPath,
                    Character = asSelf ? null : character,
                    Job = job,
                },
                popularity, Math.Max(credit.VoteCount ?? 0, 0), OnlyAsSelf: asSelf);
            return;
        }
        // The same title again: another part, or a job beside the part. The first part and the first job stay.
        titles[id] = entry with
        {
            Title = entry.Title with
            {
                Character = entry.Title.Character ?? (asSelf ? null : character),
                Job = entry.Title.Job ?? job,
            },
            OnlyAsSelf = entry.OnlyAsSelf && asSelf,
        };
    }

    // TMDB says tv; Silo's request routes say series.
    private static string? MediaTypeOf(string? mediaType) => mediaType switch
    {
        "movie" => "movie",
        "tv" => "series",
        _ => null,
    };

    // A text of the answer, trimmed and cut to a length a card can hold; null for none.
    private static string? Text(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        string text = value.Trim();
        if (text.Length > maxLength)
        {
            // Not through the middle of a surrogate pair.
            int cut = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
            text = text[..cut].TrimEnd();
        }
        return text.Any(char.IsControl) ? null : text;
    }

    // "1995-12-15" gives 1995; anything that does not start with a year of the film age gives none.
    private static int? Year(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int year)
            && year is >= 1870 and <= 2200
            ? year
            : null;

    private sealed record Entry(PersonTitle Title, double Popularity, long VoteCount, bool OnlyAsSelf);

    // "Self", "Self - Host", "Himself", "Herself (archive footage)", "Themselves".
    [GeneratedRegex(@"\A(self|himself|herself|themselves)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AsSelf();

    [GeneratedRegex(@"\A[a-z]{2}(-[A-Z]{2})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex LanguageForm();
}
