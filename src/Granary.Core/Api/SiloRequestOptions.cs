namespace Granary.Core.Api;

/// <summary>Which credentials a request carries. The authentication handler reads it from the request options.</summary>
public enum SiloAuth
{
    /// <summary>No credentials (discovery, login, refresh, device sign-in).</summary>
    Anonymous,

    /// <summary>Bearer token only, no profile headers (account operations, profile list, verify-pin).</summary>
    Account,

    /// <summary>Bearer token plus the selected profile's <c>X-Profile-Id</c> / <c>X-Profile-Token</c>.</summary>
    Profile,
}

public static class SiloRequestOptions
{
    public static readonly HttpRequestOptionsKey<SiloAuth> Auth = new("granary.auth");

    /// <summary>The server base URL the request was built under. Handlers send credentials only beneath it.</summary>
    public static readonly HttpRequestOptionsKey<Uri> Server = new("granary.server");

    /// <summary>A request with side effects that must only be attempted once. Neither a refresh on 401 nor a failed local route may replay it.</summary>
    public static readonly HttpRequestOptionsKey<bool> SingleAttempt = new("granary.single-attempt");

    internal static bool IsSingleAttempt(this HttpRequestMessage request) =>
        request.Options.TryGetValue(SingleAttempt, out bool once) && once;

    /// <summary>The request must go to the saved address itself, never over a local route (the key it vouches for).</summary>
    public static readonly HttpRequestOptionsKey<bool> SavedAddressOnly = new("granary.saved-address-only");

    /// <summary>
    /// The one profile a <see cref="SiloAuth.Profile"/> request may be sent as: a write made for that profile. The
    /// authentication handler refuses to send it under another (<see cref="ProfileChangedException"/>).
    /// </summary>
    public static readonly HttpRequestOptionsKey<string> Profile = new("granary.profile");

    /// <summary>
    /// The one account a <see cref="Profile"/>-bound request may be sent as: what it carries belongs to that account's profile.
    /// Profile ids are the server's and need not differ between accounts, so the authentication handler refuses to send it
    /// under another account as it refuses another profile (<see cref="ProfileChangedException"/>).
    /// </summary>
    public static readonly HttpRequestOptionsKey<string> Account = new("granary.account");

    /// <summary>
    /// A profile a <see cref="SiloAuth.Account"/> request goes out as without acting (<see cref="ManagingProfile.Lent"/>): the
    /// authentication handler sends its id and proof, never the session's, and leaves the session's profile alone when the
    /// server refuses it.
    /// </summary>
    public static readonly HttpRequestOptionsKey<ManagingProfile> Lent = new("granary.lent-profile");

    /// <summary>The profile lent to the request (<see cref="Lent"/>), or null.</summary>
    public static ManagingProfile? GetLent(this HttpRequestMessage request) =>
        request.Options.TryGetValue(Lent, out var lent) ? lent : null;

    public static void SetLent(this HttpRequestMessage request, ManagingProfile lent)
    {
        ArgumentNullException.ThrowIfNull(lent);
        if (!lent.IsLent)
        {
            throw new ArgumentException("Only a profile that does not act is lent to a request.", nameof(lent));
        }
        request.Options.Set(Lent, lent);
    }

    /// <summary>The account the request is bound to (<see cref="Account"/>), or null when it is bound to a profile alone, or to none.</summary>
    public static string? GetAccount(this HttpRequestMessage request) =>
        request.Options.TryGetValue(Account, out var account) ? account : null;

    public static void SetAccount(this HttpRequestMessage request, string accountId) => request.Options.Set(Account, accountId);

    /// <summary>The profile the request is bound to (<see cref="Profile"/>), or null when it goes as whichever acts.</summary>
    public static string? GetProfile(this HttpRequestMessage request) =>
        request.Options.TryGetValue(Profile, out var profile) ? profile : null;

    public static void SetProfile(this HttpRequestMessage request, string profileId) => request.Options.Set(Profile, profileId);

    public static SiloAuth GetAuth(this HttpRequestMessage request) =>
        request.Options.TryGetValue(Auth, out var auth) ? auth : SiloAuth.Anonymous;

    public static void SetAuth(this HttpRequestMessage request, SiloAuth auth) => request.Options.Set(Auth, auth);

    /// <summary>
    /// The server the request is addressed to, or null when it was not built by <see cref="SiloHttp"/> or
    /// its URL is not beneath that server's base URL.
    /// </summary>
    public static Uri? GetServer(this HttpRequestMessage request) =>
        request.Options.TryGetValue(Server, out var server) && request.RequestUri is { } uri && IsBeneath(uri, server)
            ? server
            : null;

    public static void SetServer(this HttpRequestMessage request, Uri server) => request.Options.Set(Server, server);

    internal static bool IsBeneath(Uri uri, Uri server) =>
        uri.IsAbsoluteUri
        && Uri.Compare(uri, server, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0
        && uri.AbsolutePath.StartsWith(server.AbsolutePath.TrimEnd('/') + "/", StringComparison.Ordinal);
}
