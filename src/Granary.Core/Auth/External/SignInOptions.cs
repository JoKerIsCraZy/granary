using System.Net;
using Granary.Core.Api;
using Granary.Core.Api.Auth;

namespace Granary.Core.Auth.External;

/// <summary>
/// What the sign-in screen offers on one server, from provider discovery and the OAuth handshake document, by the rule of
/// Silo's Apple app (<c>SignInOptions</c> in <c>APIv2ExternalSignInModels.swift</c>): passwords unless discovery says no listed
/// provider takes one; a browser provider needs a native start of the expected shape and a server that serves apps
/// (<c>native</c>). A server that does not serve either document (404) offers what servers before external sign-in did: the
/// password form only, whatever its provider list says, so a missing document never hides every way in.
/// </summary>
public sealed record SignInOptions(IReadOnlyList<AuthProvider> BrowserProviders, bool AcceptsPasswords)
{
    // Only the native start's shape is judged here; the saved address is put under it when the sign-in starts.
    private static readonly Uri ShapeBase = new("https://silo.invalid");

    public static SignInOptions PasswordOnly { get; } = new([], true);

    /// <summary>Password sign-in is off and no provider can run here: only the code from a phone is left.</summary>
    public bool OffersNoSignIn => !AcceptsPasswords && BrowserProviders.Count == 0;

    /// <summary>
    /// The options from the two documents; null for one the server does not serve. The providers stay in the server's order,
    /// with the default one first.
    /// </summary>
    public static SignInOptions From(AuthProviderCollection? providers, OAuthCapabilities? oauth)
    {
        if (providers is null || oauth is null)
        {
            return PasswordOnly;
        }
        IReadOnlyList<AuthProvider> browser = oauth.SupportsNative
            ?
            [
                .. providers.Items
                    .Where(p => p.Mode == AuthProvider.OAuthMode && NativeSignIn.StartTarget(p.NativeStartPath, ShapeBase) is not null)
                    .OrderBy(p => p.Default ? 0 : 1),
            ]
            : [];
        return new SignInOptions(browser, providers.AcceptsPasswords);
    }

    /// <summary>Reads both documents from <paramref name="server"/>. A 404 is a document the server does not serve; other failures throw.</summary>
    public static async Task<SignInOptions> LoadAsync(AuthApi auth, Uri server, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auth);
        var providers = ServedAsync(auth.GetProvidersAsync(server, cancellationToken));
        var oauth = ServedAsync(auth.GetOAuthCapabilitiesAsync(server, cancellationToken));
        // Both are awaited together, so a failure of one never leaves the other unobserved.
        await Task.WhenAll(providers, oauth).ConfigureAwait(false);
        return From(await providers.ConfigureAwait(false), await oauth.ConfigureAwait(false));
    }

    private static async Task<T?> ServedAsync<T>(Task<T> read)
        where T : class
    {
        try
        {
            return await read.ConfigureAwait(false);
        }
        catch (SiloApiException ex) when (ex.Status == (int)HttpStatusCode.NotFound)
        {
            return null;
        }
    }
}
