using System.Security.Cryptography;
using System.Text;

namespace Granary.Core.Auth.External;

/// <summary>PKCE (RFC 7636) and the opaque <c>app_state</c>, as both Silo apps make them (Apple's <c>NativeSignInPKCE</c>).</summary>
public static class NativeSignInPkce
{
    /// <summary>32 random bytes as unpadded base64url: 43 unreserved characters, the shortest verifier RFC 7636 allows.</summary>
    public static string RandomToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary><c>code_challenge</c> for <paramref name="verifier"/>: unpadded base64url of its SHA-256 (S256).</summary>
    public static string Challenge(string verifier)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        return Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}
