using System.Text.Json;
using System.Text.Json.Serialization;

namespace Granary.Core.Tmdb;

/// <summary>
/// <c>GET /3/person/{id}/combined_credits</c> of TMDB's API, as far as Granary reads it (docs/api-contract.md, 16).
/// Everything is optional: the answer is someone else's, and a member it lacks only leaves a credit out.
/// </summary>
public sealed record TmdbCombinedCredits
{
    /// <summary>The credits read of each list; what a list names beyond them is passed over unread.</summary>
    public const int MaxCredits = 5000;

    /// <summary>The parts the person played.</summary>
    public IReadOnlyList<TmdbCredit?>? Cast { get; init; }

    /// <summary>What the person did behind the camera.</summary>
    public IReadOnlyList<TmdbCredit?>? Crew { get; init; }

    /// <summary>
    /// Reads the answer's <c>cast</c> and <c>crew</c>, at most <see cref="MaxCredits"/> of each: a small answer can name
    /// very many credits, so the rest are passed over as they come instead of being kept and then cut.
    /// </summary>
    /// <exception cref="JsonException">The answer is not an object, a list is not a list, or a credit is not a credit.</exception>
    public static TmdbCombinedCredits Read(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("TMDB's answer is not an object.");
        }
        IReadOnlyList<TmdbCredit?>? cast = null;
        IReadOnlyList<TmdbCredit?>? crew = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            bool isCast = reader.ValueTextEquals("cast"u8);
            bool isCrew = !isCast && reader.ValueTextEquals("crew"u8);
            reader.Read();
            if (!isCast && !isCrew)
            {
                reader.Skip();
            }
            else if (reader.TokenType != JsonTokenType.Null)
            {
                var credits = ReadCredits(ref reader);
                cast = isCast ? credits : cast;
                crew = isCrew ? credits : crew;
            }
        }
        // Nothing may follow the object.
        if (reader.TokenType != JsonTokenType.EndObject || reader.Read())
        {
            throw new JsonException("TMDB's answer does not end as an object does.");
        }
        return new TmdbCombinedCredits { Cast = cast, Crew = crew };
    }

    private static List<TmdbCredit?> ReadCredits(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("A list of TMDB's credits is not a list.");
        }
        var credits = new List<TmdbCredit?>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (credits.Count < MaxCredits)
            {
                credits.Add(JsonSerializer.Deserialize(ref reader, TmdbJsonContext.Default.TmdbCredit));
            }
            else
            {
                reader.Skip();
            }
        }
        return credits;
    }
}

/// <summary>One credit: a movie (<c>title</c>, <c>release_date</c>) or a series (<c>name</c>, <c>first_air_date</c>).</summary>
public sealed record TmdbCredit
{
    /// <summary>The movie's or series' TMDB id.</summary>
    public long Id { get; init; }

    /// <summary><c>movie</c> or <c>tv</c>.</summary>
    public string? MediaType { get; init; }

    public string? Title { get; init; }

    public string? Name { get; init; }

    public string? OriginalTitle { get; init; }

    public string? OriginalName { get; init; }

    public string? ReleaseDate { get; init; }

    public string? FirstAirDate { get; init; }

    public string? PosterPath { get; init; }

    public double? Popularity { get; init; }

    public long? VoteCount { get; init; }

    public bool? Adult { get; init; }

    /// <summary>A cast credit's part.</summary>
    public string? Character { get; init; }

    /// <summary>A crew credit's job, in English: "Director".</summary>
    public string? Job { get; init; }

    public IReadOnlyList<int>? GenreIds { get; init; }
}

/// <summary>TMDB's wire format: snake_case, unknown members ignored. Read only.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(TmdbCredit))]
internal sealed partial class TmdbJsonContext : JsonSerializerContext;
