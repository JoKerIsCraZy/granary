using Granary.Core.Api.Catalog;

namespace Granary.Core.People;

/// <summary>
/// A person's movies and series from outside the library, for the person page's "More with …" row. Today TMDB answers,
/// with the user's own key (<see cref="Tmdb.TmdbPersonTitles"/>); a Silo Server that lists a person's whole filmography
/// can take its place here without the row changing.
/// </summary>
public interface IPersonTitleSource
{
    /// <summary>
    /// Whether the source can be asked at all, found out without a request to anyone: false keeps the row away and
    /// everything it would read unread.
    /// </summary>
    ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The person's movies and series, best known first, each once. Empty for a person the source does not know and when
    /// the source failed: a failure is the source's to log, and only leaves the row out.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<IReadOnlyList<PersonTitle>> ListAsync(Person person, CancellationToken cancellationToken = default);
}

/// <summary>A movie or series a person worked on, by its TMDB id.</summary>
/// <param name="MediaType"><c>movie</c> or <c>series</c>, as Silo's request routes name them.</param>
public sealed record PersonTitle(string MediaType, long TmdbId, string Title)
{
    /// <summary>The title in its own language, to tell it from the library's titles where ids are missing.</summary>
    public string? OriginalTitle { get; init; }

    public int? Year { get; init; }

    /// <summary>TMDB's poster file, "/abc.jpg" (<see cref="Api.Requests.TmdbImages.Poster"/>).</summary>
    public string? PosterPath { get; init; }

    /// <summary>Who the person plays; null for crew, and where it is not known.</summary>
    public string? Character { get; init; }

    /// <summary>What the person did behind the camera, as the source names it ("Director"); null for a part played.</summary>
    public string? Job { get; init; }
}
