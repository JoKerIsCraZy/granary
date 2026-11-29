using System.Security.Cryptography;
using System.Text;
using Granary.Core.Api;
using Granary.Core.Api.Auth;
using Granary.Core.Api.Discovery;
using Granary.Core.Servers;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Auth.External;

/// <summary>A browser sign-in whose redirect came back and was checked: the one-time code and the verifier to redeem it with.</summary>
public sealed class BrowserSignIn
{
    internal BrowserSignIn(ServerEntry server, string code, string verifier)
    {
        Server = server;
        Code = code;
        Verifier = verifier;
    }

    public ServerEntry Server { get; }

    internal string Code { get; }

    internal string Verifier { get; }

    public override string ToString() => $"BrowserSignIn {{ Server = {Server.Id}, <secrets redacted> }}";
}

/// <summary>
/// Sign-in with an external (OIDC) provider in the system browser, the native handshake of silo-server's
/// <c>docs/architecture/external-sign-in.md</c> ("Native apps") as Silo's apps run it (Apple's <c>ExternalSignInService</c>,
/// Android's <c>NativeSignInCoordinator</c>):
/// <list type="number">
/// <item>The saved server's identity is confirmed and a random <c>app_state</c> and PKCE verifier are made; both stay in memory.</item>
/// <item>The provider's native start opens on the saved address with the S256 challenge.</item>
/// <item>A redirect counts only with this flow's state (compared in fixed time); any other leaves the flow waiting.</item>
/// <item>Once the state fits, the flow is spent: <c>iss</c> must be the saved address's origin and <c>server</c> its id, or the
/// code is dropped unredeemed; only then is an <c>error</c> or a code believed.</item>
/// <item>The code is redeemed with the verifier at the saved address, and the session is stored as a password sign-in's.</item>
/// </list>
/// The flow waits <see cref="NativeSignIn.Lifetime"/> at most. Nothing of the code, the state, the verifier or the tokens is
/// logged, and the saved server never changes because of a sign-in.
/// </summary>
public sealed class ExternalSignInFlow(
    AuthApi auth,
    SystemApi system,
    ISessionManager session,
    ISignInBrowser browser,
    ISignInCallbacks callbacks,
    TimeProvider time,
    ILogger<ExternalSignInFlow> logger)
{
    /// <summary>
    /// Opens <paramref name="provider"/>'s sign-in in the browser and waits for its redirect. Cancelling stops the wait (the
    /// sign-in screen's Cancel, or leaving it).
    /// </summary>
    /// <exception cref="ExternalSignInException">The sign-in cannot start, or its redirect says it failed or does not fit.</exception>
    public async Task<BrowserSignIn> WaitForBrowserAsync(ServerEntry server, AuthProvider provider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(provider);
        var target = NativeSignIn.StartTarget(provider.NativeStartPath, server.BaseUri) ?? throw new ExternalSignInException(ExternalSignInReasons.InvalidStartUrl);
        string serverId = await VerifiedServerIdAsync(server, cancellationToken).ConfigureAwait(false);
        string state = NativeSignInPkce.RandomToken();
        string verifier = NativeSignInPkce.RandomToken();
        var start = NativeSignIn.StartUri(target, NativeSignInPkce.Challenge(verifier), state);

        using var listener = Listen(state);
        switch (browser.Open(start))
        {
            case SignInBrowserOpening.Opened:
                break;
            case SignInBrowserOpening.SchemeTaken:
                logger.LogWarning("Another program handles Silo's sign-in redirect on this PC; the provider sign-in did not start");
                throw new ExternalSignInException(ExternalSignInReasons.SchemeTaken);
            default:
                throw new ExternalSignInException(ExternalSignInReasons.BrowserUnavailable);
        }
        logger.LogInformation("Provider sign-in to server {ServerEntryId} opened in the browser", server.Id);
        var callback = await NextOfThisFlowAsync(listener, state, cancellationToken).ConfigureAwait(false);
        browser.ReturnToApp();
        return Check(callback, server, serverId, target.Issuer, verifier);
    }

    /// <summary>Redeems the code at the saved address and stores the session as a password sign-in does.</summary>
    /// <exception cref="ExternalSignInException">The server refused the code for a reason the screen words as a sign-in failure.</exception>
    /// <exception cref="SiloApiException">Any other refusal, such as too many attempts.</exception>
    public async Task CompleteAsync(BrowserSignIn signIn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signIn);
        TokenPair tokens;
        try
        {
            tokens = await auth.CompleteOAuthLoginAsync(signIn.Server.BaseUri, signIn.Code, signIn.Verifier, cancellationToken).ConfigureAwait(false);
        }
        catch (SiloApiException ex) when (ExternalSignInReasons.OfCompletion(ex) is { } reason)
        {
            logger.LogInformation("Server {ServerEntryId} refused the provider sign-in's code with {Status} {Code}", signIn.Server.Id, ex.Status, ex.Code);
            throw new ExternalSignInException(reason);
        }
        await session.SignInWithTokensAsync(signIn.Server, tokens, cancellationToken).ConfigureAwait(false);
    }

    private ISignInCallbackListener Listen(string state)
    {
        try
        {
            return callbacks.Listen(state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Granary could not wait for the sign-in redirect ({Failure})", ex.GetType().Name);
            throw new ExternalSignInException(ExternalSignInReasons.LoginFailed);
        }
    }

    // A redirect for another flow, or a stray one, leaves this flow waiting for its own (Android's finish).
    private async Task<NativeSignInCallback> NextOfThisFlowAsync(ISignInCallbackListener listener, string state, CancellationToken cancellationToken)
    {
        using var lifetime = new CancellationTokenSource(NativeSignIn.Lifetime, time);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        while (true)
        {
            string raw;
            try
            {
                raw = await listener.NextAsync(wait.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation("A provider sign-in's redirect did not come within {Minutes} minutes", NativeSignIn.Lifetime.TotalMinutes);
                throw new ExternalSignInException(ExternalSignInReasons.SessionExpired);
            }
            if (NativeSignInCallback.Parse(raw) is { } callback && FixedTimeEquals(callback.State, state))
            {
                return callback;
            }
            logger.LogInformation("A sign-in redirect that is not this flow's was ignored");
        }
    }

    // The order of Silo's apps: where the start arrived, then which server, and only then what the redirect says.
    private BrowserSignIn Check(NativeSignInCallback callback, ServerEntry server, string serverId, string issuer, string verifier)
    {
        if (NativeSignIn.IssuerOrigin(callback.Issuer) is not { } named || !FixedTimeEquals(named, issuer))
        {
            logger.LogWarning("A provider sign-in for server {ServerEntryId} came back from another origin ({Issuer}); its code was dropped", server.Id,
                callback.Issuer ?? "none");
            throw new ExternalSignInException(ExternalSignInReasons.DifferentServer);
        }
        if (!FixedTimeEquals(callback.Server, serverId))
        {
            logger.LogWarning("A provider sign-in for server {ServerEntryId} came back naming another server; its code was dropped", server.Id);
            throw new ExternalSignInException(ExternalSignInReasons.DifferentServer);
        }
        if (callback.Error is { } error)
        {
            logger.LogInformation("Provider sign-in to server {ServerEntryId} failed: {Reason}", server.Id, error);
            throw new ExternalSignInException(error);
        }
        if (callback.Code is not { } code || callback.Link)
        {
            throw new ExternalSignInException(ExternalSignInReasons.LoginFailed);
        }
        return new BrowserSignIn(server, code, verifier);
    }

    // The id the saved address answers with now, as both apps confirm before a flow: the redirect's server must be it. A saved
    // id the address no longer answers with, or no id at all, stops the sign-in. The entry itself is not changed.
    private async Task<string> VerifiedServerIdAsync(ServerEntry server, CancellationToken cancellationToken)
    {
        string? saved = string.IsNullOrEmpty(server.ServerId) ? null : server.ServerId;
        string? answered = null;
        try
        {
            var identity = await system.GetIdentityFromSavedAddressAsync(server.BaseUri, cancellationToken).ConfigureAwait(false);
            answered = string.IsNullOrEmpty(identity.ServerId) ? null : identity.ServerId;
        }
        catch (Exception ex) when (ex is HttpRequestException or SiloApiException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogInformation("Server {ServerEntryId} did not say who it is before a provider sign-in ({Failure})", server.Id, ex.GetType().Name);
        }
        if (saved is not null && answered is not null && !string.Equals(saved, answered, StringComparison.Ordinal))
        {
            logger.LogWarning("Saved server {ServerEntryId} answers as another server; no provider sign-in starts", server.Id);
            throw new ExternalSignInException(ExternalSignInReasons.ServerIdentityUnavailable);
        }
        return answered ?? saved ?? throw new ExternalSignInException(ExternalSignInReasons.ServerIdentityUnavailable);
    }

    private static bool FixedTimeEquals(string? a, string? b) =>
        a is not null && b is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
