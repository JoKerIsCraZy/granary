using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Granary.Core.Tmdb;

/// <summary>
/// The two calls Granary makes to TMDB itself, with the user's own key (docs/api-contract.md, 16): a person's credits, and
/// whether TMDB takes the key. The client is its own (<see cref="HttpClientName"/>): nothing of a Silo server's sign-in
/// or of this device goes along, only the key and the person's TMDB id, to TMDB's one address over HTTPS. No redirect is
/// followed, so the key never reaches another host.
/// </summary>
public sealed class TmdbApi
{
    private readonly HttpClient _http;

    /// <param name="http">A client of this class's own: it is given the bounds below, whoever made it.</param>
    public TmdbApi(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);
        // The answer is buffered, so both bounds hold for the body too.
        http.Timeout = Timeout;
        http.MaxResponseContentBufferSize = MaxResponseBytes;
        _http = http;
    }

    /// <summary>The client's name, for its registration and for tests that swap its network.</summary>
    public const string HttpClientName = "Tmdb";

    /// <summary>TMDB's API, the only address asked.</summary>
    public const string Host = "api.themoviedb.org";

    /// <summary>How long a call may take, its body included.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>The largest answer read: a person with thousands of credits stays well under it.</summary>
    public const int MaxResponseBytes = 8 * 1024 * 1024;

    /// <summary>A person's movie and series credits, titles in <paramref name="language"/> where TMDB has them.</summary>
    /// <param name="token">The read access token (<see cref="TmdbKey"/>).</param>
    /// <param name="language">"de", "pt-BR"; null for TMDB's own choice.</param>
    /// <exception cref="TmdbException">TMDB answered anything but 200: 401 for a key it does not take, 429 when asked too often.</exception>
    /// <exception cref="HttpRequestException">TMDB was not reached, or its answer is larger than <see cref="MaxResponseBytes"/>.</exception>
    /// <exception cref="JsonException">The answer is not the credits.</exception>
    public async Task<TmdbCombinedCredits> GetCombinedCreditsAsync(string token, long personId, string? language,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        string path = $"person/{personId.ToString(CultureInfo.InvariantCulture)}/combined_credits";
        if (language is not null)
        {
            path += "?language=" + Uri.EscapeDataString(language);
        }
        using var response = await SendAsync(token, path, cancellationToken).ConfigureAwait(false);
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync(body, TmdbJsonContext.Default.TmdbCombinedCredits, cancellationToken).ConfigureAwait(false)
            ?? throw new JsonException("TMDB answered null.");
    }

    /// <summary>Asks TMDB whether it takes <paramref name="token"/> (<c>GET /3/authentication</c>); returns when it does.</summary>
    /// <exception cref="TmdbException">TMDB answered anything but 200: 401 for a key it does not take.</exception>
    /// <exception cref="HttpRequestException">TMDB was not reached.</exception>
    public async Task ValidateAsync(string token, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(token, "authentication", cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(string token, string path, CancellationToken cancellationToken)
    {
        if (!TmdbKey.IsWellFormed(token))
        {
            // Never the value: it may be most of a real token.
            throw new ArgumentException("That is not a TMDB read access token.", nameof(token));
        }
        var uri = new Uri($"https://{Host}/3/{path}", UriKind.Absolute);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        // Per request, not on the client: the key is in no default another request could inherit.
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            // A redirect too: following it would carry the key to wherever it points.
            int status = (int)response.StatusCode;
            response.Dispose();
            throw new TmdbException(status);
        }
        return response;
    }
}

/// <summary>TMDB answered with a status that is not 200. Only the status is kept: nothing of the request or the answer's text.</summary>
public sealed class TmdbException(int status) : Exception($"TMDB answered {status.ToString(CultureInfo.InvariantCulture)}.")
{
    public int Status { get; } = status;
}
