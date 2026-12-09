using System.Text.Json.Serialization;

namespace Granary.Core.Tmdb;

/// <summary>
/// <c>GET /3/person/{id}/combined_credits</c> of TMDB's API, as far as Granary reads it (docs/api-contract.md, 16).
/// Everything is optional: the answer is someone else's, and a member it lacks only leaves a credit out.
/// </summary>
public sealed record TmdbCombinedCredits
{
    /// <summary>The parts the person played.</summary>
    public IReadOnlyList<TmdbCredit?>? Cast { get; init; }

    /// <summary>What the person did behind the camera.</summary>
    public IReadOnlyList<TmdbCredit?>? Crew { get; init; }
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
[JsonSerializable(typeof(TmdbCombinedCredits))]
internal sealed partial class TmdbJsonContext : JsonSerializerContext;
