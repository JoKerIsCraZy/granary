namespace Granary.Core.Api.Auth;

/// <summary><c>POST /api/v2/auth/login</c> body. <see cref="Provider"/> stays null (omitted) for password sign-in.</summary>
public sealed record LoginRequest(string Username, string Password, string? Provider = null)
{
    public override string ToString() => "LoginRequest { Password = <redacted> }";
}

/// <summary>Credentials of a new login session (<c>TokenPair</c>).</summary>
public sealed record TokenPair(string AccessToken, string RefreshToken, long ExpiresIn, Account User)
{
    public override string ToString() => $"TokenPair {{ ExpiresIn = {ExpiresIn}, User = {User.Id} }}";
}

/// <summary>The signed-in login account (<c>Account</c>), not a household profile.</summary>
public sealed record Account(
    string Id,
    string Username,
    string Email,
    string Role,
    IReadOnlyList<string> Permissions,
    bool DownloadAllowed,
    bool PasswordChangeRequired,
    Impersonation? Impersonation)
{
    public bool IsAdmin => Role == "admin";
}

public sealed record Impersonation(bool Active, string ImpersonatorUserId, string ImpersonatorUsername);

/// <summary><c>POST /api/v2/auth/refresh</c> body.</summary>
public sealed record RefreshRequest(string RefreshToken)
{
    public override string ToString() => "RefreshRequest { RefreshToken = <redacted> }";
}

/// <summary><c>POST /api/v2/auth/refresh</c> answer. Old tokens stay valid until their own expiry.</summary>
public sealed record RefreshedTokens(string AccessToken, string RefreshToken, long ExpiresIn)
{
    public override string ToString() => $"RefreshedTokens {{ ExpiresIn = {ExpiresIn} }}";
}

/// <summary>
/// <c>GET /api/v2/auth/providers</c>. <see cref="PasswordLogin"/> is absent from servers that predate external sign-in, which
/// always took a password: <see cref="AcceptsPasswords"/> reads that as yes, as Silo's Apple app does.
/// </summary>
public sealed record AuthProviderCollection(IReadOnlyList<AuthProvider> Items, bool? PasswordLogin)
{
    public bool AcceptsPasswords => PasswordLogin ?? true;
}

/// <summary>
/// One sign-in provider. <see cref="Mode"/> is <c>credentials</c> (the password form), <c>oauth</c> (the browser) or
/// <c>network</c>; other modes are ignored. <see cref="NativeStartPath"/> is an <c>oauth</c> provider's native start below the
/// server base, absent while the server serves no app sign-in.
/// </summary>
public sealed record AuthProvider(string Id, string DisplayName, string Mode, bool Default, string? IconUrl)
{
    public const string OAuthMode = "oauth";

    public string? InstallationId { get; init; }

    public string? NativeStartPath { get; init; }
}

/// <summary>
/// <c>GET /api/v2/auth/oauth/capabilities</c>, the members an app reads. <see cref="Native"/> is absent from servers that
/// predate the native handoff.
/// </summary>
public sealed record OAuthCapabilities(string State, bool? Native)
{
    public bool SupportsNative => State == "available" && Native == true;
}

/// <summary><c>POST /api/v2/auth/oauth/complete</c> body for a native code: the code and the flow's PKCE verifier.</summary>
public sealed record CompleteOAuthLoginRequest(string Code, string CodeVerifier)
{
    public override string ToString() => "CompleteOAuthLoginRequest { Code = <redacted>, CodeVerifier = <redacted> }";
}
