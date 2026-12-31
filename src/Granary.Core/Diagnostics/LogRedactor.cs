using System.Text.RegularExpressions;

namespace Granary.Core.Diagnostics;

/// <summary>
/// Masks credentials in text before it is logged: bearer tokens, token fields in JSON or query
/// strings, the credential headers Granary sends, and the secret of the media proxy's URLs.
/// Logs must never contain tokens.
/// </summary>
public static partial class LogRedactor
{
    private const string Mask = "<redacted>";

    [GeneratedRegex(@"(?i)(bearer\s+)[^\s,""']+")]
    private static partial Regex BearerValue();

    // JSON and query names (access_token) and record printouts (AccessToken = ...).
    [GeneratedRegex(@"(?i)((?:access_?token|refresh_?token|profile_?token|device_?code|x-profile-token|password|\bpin|\bst|\btoken)""?\s*[:=]\s*""?)[^\s,""&'}]+")]
    private static partial Regex SecretField();

    // A provider sign-in's one-time code, state, verifier and link ticket, in its redirect, start address or body, as they are
    // written on the wire. The plain words code and state count only as a query member or a quoted JSON name, so an "exit
    // code: 1" or a record's "Code = invalid_token" still reads.
    [GeneratedRegex(@"((?:(?<![\w-])(?:code_verifier|app_state|link_ticket)""?\s*[:=]\s*""?)|(?:[?&](?:code|state)=)|(?:""(?:code|state)""\s*:\s*""))[^\s,""&'}]+")]
    private static partial Regex SignInSecret();

    // A JWT anywhere, even without a field name next to it.
    [GeneratedRegex(@"eyJ[A-Za-z0-9_-]{4,}\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]*")]
    private static partial Regex Jwt();

    // MediaProxy URLs, http://127.0.0.1:{port}/{secret}/{route}/..., reach the server as the viewer while the route
    // lives; also cut off after the secret.
    [GeneratedRegex(@"(127\.0\.0\.1:\d+/)[0-9a-f]{64}(?:/[0-9a-f]{32})?")]
    private static partial Regex ProxySecret();

    // A live channel's stream: whoever has its address may watch it.
    [GeneratedRegex(@"(/tv/live/s/)[^/\s""']+")]
    private static partial Regex LiveStream();

    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }
        string masked = BearerValue().Replace(text, "$1" + Mask);
        masked = SecretField().Replace(masked, "$1" + Mask);
        masked = SignInSecret().Replace(masked, "$1" + Mask);
        masked = ProxySecret().Replace(masked, "$1" + Mask);
        masked = LiveStream().Replace(masked, "$1" + Mask);
        return Jwt().Replace(masked, Mask);
    }
}
