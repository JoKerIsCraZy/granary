using System.Net;
using System.Text;
using Granary.Tests.Fakes;

namespace Granary.Tests.Tmdb;

/// <summary>What the TMDB tests share: a token that is plainly not one, and scripted answers of TMDB's API.</summary>
internal static class TmdbFixtures
{
    /// <summary>Has a read access token's form and is no token: no test ever asks TMDB itself.</summary>
    public const string Token = "not-a-real.tmdb-token.for-tests";

    /// <summary>The form of TMDB's shorter "API Key", 32 hex digits, made here so that no key-shaped text stands in the code.</summary>
    public static string ApiKeyForm { get; } = string.Concat(Enumerable.Repeat("aB", 16));

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public static FakeHttpMessageHandler Answering(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(Json(body, status)));

    /// <summary>TMDB's error body, as its documentation shows it for a key it does not take.</summary>
    public const string InvalidKey = """{ "status_code": 7, "status_message": "Invalid API key: You must be granted a valid key.", "success": false }""";

    /// <summary>A person's combined credits, as TMDB's reference shows them: a film played in, a series played in, a film directed.</summary>
    public const string Credits = """
        {
          "id": 1158,
          "cast": [
            { "adult": false, "backdrop_path": "/b1.jpg", "genre_ids": [18, 80], "id": 949, "original_language": "en",
              "original_title": "Heat", "overview": "A crew of thieves.", "popularity": 62.225, "poster_path": "/heat.jpg",
              "release_date": "1995-12-15", "title": "Heat", "video": false, "vote_average": 7.9, "vote_count": 7000,
              "character": "Lt. Vincent Hanna", "credit_id": "52fe4292c3a36847f80291f5", "order": 0, "media_type": "movie" },
            { "adult": false, "backdrop_path": null, "genre_ids": [18], "id": 1399, "origin_country": ["US"], "original_language": "en",
              "original_name": "Hunters", "overview": "", "popularity": 80.5, "poster_path": "/hunters.jpg",
              "first_air_date": "2020-02-21", "name": "Hunters", "vote_average": 7.1, "vote_count": 600,
              "character": "Meyer Offerman", "credit_id": "5d1a", "episode_count": 18, "media_type": "tv" }
          ],
          "crew": [
            { "adult": false, "backdrop_path": null, "genre_ids": [99], "id": 25047, "original_language": "en",
              "original_title": "Looking for Richard", "overview": "", "popularity": 8.2, "poster_path": "/richard.jpg",
              "release_date": "1996-10-11", "title": "Looking for Richard", "video": false, "vote_average": 7.0, "vote_count": 150,
              "credit_id": "52fe", "department": "Directing", "job": "Director", "media_type": "movie" }
          ]
        }
        """;
}
