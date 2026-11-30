using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Granary.Core.Auth.External;

/// <summary>
/// The app side of the server's native OAuth handshake (silo-server <c>docs/architecture/external-sign-in.md</c>, "Native
/// apps"), as Silo's Apple app (<c>Screens/Auth/ExternalSignIn.swift</c>) and Android app (<c>auth/NativeSignIn.kt</c>) do
/// it: the provider's native start opens in the browser on the saved server's own base URL, never another origin; the
/// server sends the browser back to the fixed app redirect with <c>iss</c>, the origin the start arrived on, which must be
/// the saved base's origin written the same way. A sign-in never moves, re-keys or duplicates a saved server.
/// </summary>
public static partial class NativeSignIn
{
    /// <summary>RFC 8252 private-use scheme of every Silo app, distinct from <c>silo://</c> deep links.</summary>
    public const string CallbackScheme = "org.siloserver.silo";

    public const string CallbackPath = "/auth/callback";

    /// <summary>A flow's lifetime, as the server's: a redirect for an older one is not waited for (Android's FLOW_LIFETIME_MS).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    // The native start's API path at the end of native_start_path (Apple's ServerAuthPath.nativeStart), its installation id
    // narrowed to unreserved characters, so no dot segment or escape can move the path elsewhere on the server.
    [GeneratedRegex(@"/api/v2/auth/oauth/(?<id>[A-Za-z0-9._~-]+)/native/start/?$", RegexOptions.CultureInvariant)]
    private static partial Regex NativeStartSuffix();

    /// <summary>
    /// <c>scheme://host[:port]</c> of an http(s) URL as a browser sends it in <c>Host</c>, which the server names in <c>iss</c>:
    /// scheme and host in lower case, an IDN name in punycode, an IPv6 literal bracketed in RFC 5952 form, the default port left
    /// out. Null for anything else, a URL with user info included.
    /// </summary>
    public static string? Origin(string? url)
    {
        string trimmed = url?.Trim() ?? "";
        if (!trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ? Origin(uri) : null;
    }

    /// <inheritdoc cref="Origin(string?)"/>
    public static string? Origin(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || uri.UserInfo.Length > 0 || string.IsNullOrEmpty(uri.Host))
        {
            return null;
        }
        string? host = BrowserHost(uri);
        if (host is null)
        {
            return null;
        }
        string scheme = uri.Scheme.ToLowerInvariant();
        return uri.IsDefaultPort ? $"{scheme}://{host}" : $"{scheme}://{host}:{uri.Port.ToString(CultureInfo.InvariantCulture)}";
    }

    // The host as a browser's URL serializer writes it; .NET's own forms are not relied on for the comparison.
    private static string? BrowserHost(Uri uri)
    {
        if (uri.HostNameType == UriHostNameType.IPv6)
        {
            string literal = uri.Host.Trim('[', ']');
            return $"[{CompressIPv6(literal) ?? literal.ToLowerInvariant()}]";
        }
        try
        {
            return uri.IdnHost.ToLowerInvariant();
        }
        catch (Exception ex) when (ex is UriFormatException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// An IPv6 literal of hex groups in RFC 5952 form: lower case, no leading zeros, the first longest run of two or more zero
    /// groups as <c>::</c>. Null when it is not eight groups of one to four hex digits once expanded (an embedded IPv4 part or a
    /// zone stays as written), as in both apps.
    /// </summary>
    public static string? CompressIPv6(string literal)
    {
        ArgumentNullException.ThrowIfNull(literal);
        string[] halves = literal.Split("::");
        if (halves.Length > 2)
        {
            return null;
        }
        static string[] Groups(string part) => part.Length == 0 ? [] : part.Split(':');
        string[] left = Groups(halves[0]);
        string[] right = halves.Length == 2 ? Groups(halves[1]) : [];
        int missing = 8 - left.Length - right.Length;
        if (halves.Length == 2 ? missing < 1 : missing != 0)
        {
            return null;
        }
        var values = new List<int>(8);
        foreach (string group in left.Concat(Enumerable.Repeat("0", missing)).Concat(right))
        {
            if (group.Length is < 1 or > 4 || !int.TryParse(group, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value))
            {
                return null;
            }
            values.Add(value);
        }
        int bestStart = -1;
        int bestLength = 1;
        for (int index = 0; index < values.Count;)
        {
            if (values[index] != 0)
            {
                index++;
                continue;
            }
            int start = index;
            while (index < values.Count && values[index] == 0)
            {
                index++;
            }
            if (index - start > bestLength)
            {
                bestStart = start;
                bestLength = index - start;
            }
        }
        string[] hex = [.. values.Select(v => v.ToString("x", CultureInfo.InvariantCulture))];
        return bestStart < 0
            ? string.Join(':', hex)
            : string.Join(':', hex[..bestStart]) + "::" + string.Join(':', hex[(bestStart + bestLength)..]);
    }

    /// <summary>
    /// The provider's native start on the saved base, with the origin its redirect must name as <c>iss</c>. Only the
    /// <c>/api/v2/auth/oauth/&lt;id&gt;/native/start</c> path <paramref name="nativeStartPath"/> ends with, and its query, are
    /// used: anything before it (another address's path prefix) is dropped and the path goes under the saved base's own prefix.
    /// Null when the listed path is not server-relative (a scheme, a host, <c>//</c> or <c>\</c>, a fragment) or has another
    /// shape, or the saved base cannot carry it (Apple's <c>ServerAuthPath.relative</c> and <c>NativeSignIn.startURL</c>).
    /// </summary>
    public static NativeStartTarget? StartTarget(string? nativeStartPath, Uri savedBase)
    {
        ArgumentNullException.ThrowIfNull(savedBase);
        string path = nativeStartPath?.Trim() ?? "";
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.Contains('\\', StringComparison.Ordinal)
            || path.Contains('#', StringComparison.Ordinal) || path.Any(char.IsControl) || path.Any(char.IsWhiteSpace))
        {
            return null;
        }
        int queryAt = path.IndexOf('?', StringComparison.Ordinal);
        string pathPart = queryAt < 0 ? path : path[..queryAt];
        string query = queryAt < 0 ? "" : path[(queryAt + 1)..];
        var match = NativeStartSuffix().Match(pathPart);
        if (!match.Success || match.Groups["id"].Value is "." or "..")
        {
            return null;
        }
        string? issuer = Origin(savedBase);
        if (issuer is null || savedBase.Query.Length > 0 || savedBase.Fragment.Length > 0)
        {
            return null;
        }
        string prefix = savedBase.AbsolutePath.TrimEnd('/');
        var builder = new UriBuilder(savedBase) { Path = prefix + match.Value, Query = "", Fragment = "" };
        if (!Uri.TryCreate(builder.Uri.GetLeftPart(UriPartial.Path), UriKind.Absolute, out var start) || Origin(start) != issuer)
        {
            return null;
        }
        return new NativeStartTarget(start, QueryPairs(query), issuer);
    }

    /// <summary>
    /// The URL to open: the target with the server's own query members, each written again in plain escapes, then the S256
    /// challenge and the state. A server member of the same name as one of the client's is dropped, so the client's always
    /// counts. Null when no URL can be made of it.
    /// </summary>
    public static Uri? StartUri(NativeStartTarget target, string codeChallenge, string appState)
    {
        ArgumentNullException.ThrowIfNull(target);
        var own = new (string Name, string Value)[]
        {
            ("code_challenge", codeChallenge),
            ("code_challenge_method", "S256"),
            ("app_state", appState),
        };
        var query = new StringBuilder();
        foreach (var (name, raw) in target.ServerQuery)
        {
            if (own.Any(o => o.Name == name))
            {
                continue;
            }
            int equals = raw.IndexOf('=', StringComparison.Ordinal);
            string value = equals < 0 ? "" : Decode(raw[(equals + 1)..]);
            query.Append(query.Length == 0 ? "" : "&").Append(Uri.EscapeDataString(name));
            if (equals >= 0)
            {
                query.Append('=').Append(Uri.EscapeDataString(value));
            }
        }
        foreach (var (name, value) in own)
        {
            query.Append(query.Length == 0 ? "" : "&").Append(name).Append('=').Append(Uri.EscapeDataString(value));
        }
        return Uri.TryCreate(target.Start.AbsoluteUri + "?" + query, UriKind.Absolute, out var start) && Origin(start) == target.Issuer ? start : null;
    }

    /// <summary>The redirect's <c>iss</c> as an origin: an absolute http(s) URL without user info, path, query or fragment. Null otherwise.</summary>
    public static string? IssuerOrigin(string? raw)
    {
        string value = raw?.Trim() ?? "";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Query.Length > 0 || uri.Fragment.Length > 0
            || uri.AbsolutePath is not ("" or "/") || value.Contains('?', StringComparison.Ordinal) || value.Contains('#', StringComparison.Ordinal))
        {
            return null;
        }
        return Origin(value);
    }

    // The server's own query members, each kept as it was written, with its decoded name to compare by.
    private static IReadOnlyList<(string Name, string Raw)> QueryPairs(string query) =>
    [
        .. query.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => (Name: Decode(pair.Split('=')[0]), Raw: pair)),
    ];

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
}

/// <summary>
/// A provider's native start resolved onto the saved base: <see cref="Start"/> without a query, the members
/// <see cref="ServerQuery"/> the server listed with it, and <see cref="Issuer"/>, the saved base's origin its redirect must name.
/// </summary>
public sealed record NativeStartTarget(Uri Start, IReadOnlyList<(string Name, string Raw)> ServerQuery, string Issuer);
