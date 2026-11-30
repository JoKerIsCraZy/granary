using Granary.Core.Api;
using Granary.Core.Texts;

namespace Granary.Core.Auth.External;

/// <summary>
/// Why a browser sign-in did not finish: one of the server's <c>error=</c> reasons (docs/auth-api.md, "OAuth sign-in flows")
/// or one of Granary's own checks (<see cref="ExternalSignInReasons"/>). <see cref="Message"/> is what the sign-in screen shows.
/// </summary>
public sealed class ExternalSignInException(string reason) : Exception(ExternalSignInReasons.Text(reason))
{
    public string Reason { get; } = reason;
}

/// <summary>The reasons a browser sign-in ends without a session, and their texts.</summary>
public static class ExternalSignInReasons
{
    public const string NotPermitted = "not_permitted";
    public const string AccountRequired = "account_required";
    public const string EmailInUse = "email_in_use";
    public const string IdentityLinkedElsewhere = "identity_linked_elsewhere";
    public const string AccountDisabled = "account_disabled";
    public const string ProviderUnavailable = "provider_unavailable";
    public const string StateInvalid = "state_invalid";
    public const string SessionExpired = "session_expired";
    public const string AlreadyLinked = "already_linked";
    public const string PasswordExpired = "password_expired";
    public const string LoginFailed = "login_failed";

    /// <summary>The redirect's <c>iss</c> or <c>server</c> is not the saved server's: the start reached another server.</summary>
    public const string DifferentServer = "different_server";

    /// <summary>The browser could not be opened.</summary>
    public const string BrowserUnavailable = "browser_unavailable";

    /// <summary>The server lists no native start of the expected shape, or the saved address cannot carry one.</summary>
    public const string InvalidStartUrl = "invalid_start_url";

    /// <summary>Which server answers at the saved address could not be confirmed, so its redirect could not be checked.</summary>
    public const string ServerIdentityUnavailable = "server_identity_unavailable";

    /// <summary>Another program on this PC handles the app redirect, so it would never come back to Granary.</summary>
    public const string SchemeTaken = "scheme_taken";

    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        NotPermitted, AccountRequired, EmailInUse, IdentityLinkedElsewhere, AccountDisabled, ProviderUnavailable, StateInvalid,
        SessionExpired, AlreadyLinked, PasswordExpired, LoginFailed,
    };

    /// <summary>Whether <paramref name="reason"/> is one of the server's documented <c>error=</c> reasons.</summary>
    public static bool IsKnown(string reason) => Known.Contains(reason);

    /// <summary>
    /// The text for <paramref name="reason"/>: the web login page's for the reasons it words (<c>lib/externalSignIn.ts</c>), the
    /// apps' for what only an app meets. An unknown reason gets the web's general line; the code itself is never shown.
    /// </summary>
    public static string Text(string reason) => reason switch
    {
        NotPermitted => AppText.Get("web.auth.oauthFailure.notPermitted"),
        AccountRequired => AppText.Get("web.auth.oauthFailure.accountRequired"),
        EmailInUse => AppText.Get("web.auth.oauthFailure.emailInUse"),
        IdentityLinkedElsewhere => AppText.Get("web.auth.oauthFailure.identityLinkedElsewhere"),
        AccountDisabled => AppText.Get("web.auth.oauthFailure.accountDisabled"),
        ProviderUnavailable => AppText.Get("web.auth.oauthFailure.providerUnavailable"),
        AlreadyLinked => AppText.Get("web.auth.oauthFailure.alreadyLinked"),
        PasswordExpired => AppText.Get("web.auth.login.passwordExpired"),
        // The web's words for these two send the person back to "this page" of the browser; the apps' fit an app.
        StateInvalid => AppText.Get("granary.signIn.provider.stateInvalid"),
        SessionExpired => AppText.Get("granary.signIn.provider.sessionExpired"),
        DifferentServer => AppText.Get("granary.signIn.provider.differentServer"),
        BrowserUnavailable => AppText.Get("granary.signIn.provider.browserUnavailable"),
        InvalidStartUrl => AppText.Get("granary.signIn.provider.invalidStartUrl"),
        ServerIdentityUnavailable => AppText.Get("granary.signIn.provider.serverIdentityUnavailable"),
        SchemeTaken => AppText.Get("granary.signIn.provider.schemeTaken"),
        _ => AppText.Get("web.auth.oauthFailure.fallback"),
    };

    /// <summary>
    /// The reason a refused redemption of the code stands for, as Apple's <c>completionError</c> and Android's
    /// <c>completionReason</c> map it; null for a refusal the sign-in screen words itself (rate limits, a busy server).
    /// </summary>
    public static string? OfCompletion(SiloApiException error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Code switch
        {
            // A verifier that does not fit: the browser flow did not finish as Granary started it.
            "invalid_grant" => StateInvalid,
            // An unknown, used or expired code: it took too long.
            ProblemCodes.InvalidToken or ProblemCodes.SessionExpired => SessionExpired,
            NotPermitted or IdentityLinkedElsewhere or EmailInUse or ProviderUnavailable or AccountDisabled or AlreadyLinked
                or PasswordExpired or AccountRequired => error.Code,
            // As the web words permission_denied before a session: the account is disabled.
            ProblemCodes.PermissionDenied => AccountDisabled,
            _ when error.Status == 401 => SessionExpired,
            _ when error.Status is 429 or 503 => null,
            _ when error.Status == 403 => NotPermitted,
            _ => LoginFailed,
        };
    }
}
