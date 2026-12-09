using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Granary.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Tmdb;

/// <summary>
/// The user's own TMDB key for this installation: TMDB's "API Read Access Token", which goes in a header, never in an
/// address. It lives only in the <see cref="ISecretStore"/>, which encrypts it for the Windows user, and in memory. Nothing
/// here logs it or gives it back to a page: Settings learns only whether one is saved.
/// </summary>
public sealed partial class TmdbKey
{
    /// <summary>Where the token is kept in the secret store.</summary>
    public const string SecretName = "tmdb/read-access-token";

    /// <summary>Longer than any token TMDB gives; what is pasted beyond it is not one.</summary>
    public const int MaxLength = 1024;

    private readonly ISecretStore _secrets;
    private readonly ILogger<TmdbKey> _logger;
    // One read of the store, then memory: a person's page asks every time it opens.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _isRead;
    private string? _token;

    public TmdbKey(ISecretStore secrets, ILogger<TmdbKey> logger)
    {
        _secrets = secrets;
        _logger = logger;
    }

    /// <summary>
    /// Whether <paramref name="value"/> has a read access token's form: three runs of letters, digits, <c>-</c> and
    /// <c>_</c> joined by dots. Nothing else reaches the store or a request header.
    /// </summary>
    public static bool IsWellFormed(string? value) => value is { Length: > 0 and <= MaxLength } && TokenForm().IsMatch(value);

    /// <summary>TMDB's shorter "API Key", 32 hex digits, which belongs in an address and which Granary does not take.</summary>
    public static bool IsApiKey(string? value) => value is not null && ApiKeyForm().IsMatch(value);

    /// <summary>
    /// The saved token, or null without one. A store that holds something that is no token counts as none. So does a store
    /// that cannot be read, for this call only: the next one reads it again, so a file held for a moment by another program
    /// does not hide a saved token until the app starts again.
    /// </summary>
    public async ValueTask<string?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _isRead))
        {
            return Volatile.Read(ref _token);
        }
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_isRead)
            {
                string? stored;
                try
                {
                    stored = await _secrets.GetAsync(SecretName, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
                {
                    _logger.LogWarning("The TMDB token could not be read from the secret store ({Error})", ex.GetType().Name);
                    return null;
                }
                Volatile.Write(ref _token, IsWellFormed(stored) ? stored : null);
                Volatile.Write(ref _isRead, true);
            }
            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Saves <paramref name="token"/> in place of any other.</summary>
    /// <exception cref="ArgumentException">It does not have a token's form (<see cref="IsWellFormed"/>).</exception>
    /// <exception cref="IOException">The secret store's file failed.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows refused the secret store's file.</exception>
    /// <exception cref="CryptographicException">Windows could not encrypt the token.</exception>
    public async Task SetAsync(string token, CancellationToken cancellationToken = default)
    {
        if (!IsWellFormed(token))
        {
            // Never the value: it may be most of a real token.
            throw new ArgumentException("That is not a TMDB read access token.", nameof(token));
        }
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _secrets.SetAsync(SecretName, token, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _token, token);
            Volatile.Write(ref _isRead, true);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Forgets the token, in the store and in memory.</summary>
    /// <exception cref="IOException">The secret store's file failed.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows refused the secret store's file.</exception>
    public async Task RemoveAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _secrets.RemoveAsync(SecretName, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _token, null);
            Volatile.Write(ref _isRead, true);
        }
        finally
        {
            _gate.Release();
        }
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex TokenForm();

    [GeneratedRegex(@"\A[0-9a-fA-F]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ApiKeyForm();
}
