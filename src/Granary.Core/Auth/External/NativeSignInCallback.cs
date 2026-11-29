namespace Granary.Core.Auth.External;

/// <summary>
/// What the app redirect <c>org.siloserver.silo:/auth/callback?…</c> carried, as Android's <c>NativeSignInCallback</c> reads it.
/// Nothing here is believed yet: <see cref="ExternalSignInFlow"/> checks it against the flow it started.
/// </summary>
public sealed record NativeSignInCallback(string? Code, string? State, string? Server, string? Error, bool Link, string? Issuer)
{
    // The code and the state are secrets of the flow; neither is ever printed.
    public override string ToString() =>
        $"NativeSignInCallback {{ Code = {(Code is null ? "none" : "<redacted>")}, State = {(State is null ? "none" : "<redacted>")}, " +
        $"Server = {Server}, Issuer = {Issuer}, Error = {Error}, Link = {Link} }}";

    /// <summary>
    /// Null unless <paramref name="uri"/> is exactly the app redirect with a query: another scheme or path, an authority
    /// (<c>org.siloserver.silo://…</c>) or a relative path is not one. A repeated member counts once, the first, as on the server.
    /// </summary>
    public static NativeSignInCallback? Parse(string? uri)
    {
        string value = uri?.Trim() ?? "";
        int colon = value.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || !string.Equals(value[..colon], NativeSignIn.CallbackScheme, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        string rest = value[(colon + 1)..];
        int hash = rest.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0)
        {
            rest = rest[..hash];
        }
        int question = rest.IndexOf('?', StringComparison.Ordinal);
        if (question < 0 || !string.Equals(rest[..question], NativeSignIn.CallbackPath, StringComparison.Ordinal))
        {
            return null;
        }
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string pair in rest[(question + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=', StringComparison.Ordinal);
            string name = Decode(equals < 0 ? pair : pair[..equals]);
            values.TryAdd(name, equals < 0 ? "" : Decode(pair[(equals + 1)..]));
        }
        return new NativeSignInCallback(
            Present(values, "code"),
            Present(values, "state"),
            Present(values, "server"),
            Present(values, "error"),
            values.TryGetValue("link", out string? link) && link == "1",
            Present(values, "iss"));
    }

    /// <summary>The first <c>state</c> member of <paramref name="uri"/> when it is the app redirect; null otherwise.</summary>
    public static string? StateOf(string? uri) => Parse(uri)?.State;

    private static string? Present(Dictionary<string, string> values, string name) =>
        values.TryGetValue(name, out string? value) && value.Length > 0 ? value : null;

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
}
