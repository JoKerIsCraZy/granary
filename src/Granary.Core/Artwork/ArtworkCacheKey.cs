namespace Granary.Core.Artwork;

/// <summary>
/// An artwork URL without the query parameters that only authorize it: Silo's <c>exp</c> and <c>sig</c>, a
/// Cloudflare token's <c>verify</c> and S3's <c>X-Amz-*</c> (docs/api-contract.md, 7.10). The server renews them
/// while the image stays the same. Any other parameter may choose the image and stays, sorted.
/// </summary>
/// <remarks>
/// The key names the same bytes across renewals only for an immutable image; one that can be replaced in
/// place keeps its full URL as its identity (<see cref="ArtworkLoader"/>).
/// </remarks>
public static class ArtworkCacheKey
{
    private static readonly HashSet<string> SignatureParameters = new(StringComparer.OrdinalIgnoreCase) { "exp", "sig", "verify" };

    // The directories Silo keeps images in (silo-server internal/artworkkey/artworkkey.go).
    private static readonly HashSet<string> ImageTypes = new(StringComparer.Ordinal)
    {
        "poster", "backdrop", "still", "logo", "profile", "banner", "thumb", "clearart", "disc",
    };

    public static string From(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!url.IsAbsoluteUri)
        {
            throw new ArgumentException("Artwork is cached by its absolute URL.", nameof(url));
        }
        string path = url.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
        var kept = url.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(pair => !IsSignature(pair))
            .Order(StringComparer.Ordinal)
            .ToList();
        return kept.Count == 0 ? path : path + "?" + string.Join('&', kept);
    }

    /// <summary>
    /// Whether the address names bytes that never change: a size (<c>original</c>, <c>w500</c>) with a revision, in a directory
    /// named after an image type, as <c>…/poster/w500.ab12.webp</c>. Silo gives such a name to new bytes only, whoever serves
    /// them; the same rule as the Apple app's <c>ArtworkCacheKey.isRevisionedLadderVariant</c>.
    /// </summary>
    public static bool IsRevisioned(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!url.IsAbsoluteUri)
        {
            return false;
        }
        string[] segments = url.AbsolutePath.Split('/');
        if (segments.Length < 2 || !ImageTypes.Contains(segments[^2]))
        {
            return false;
        }
        // The size, the revision, which may hold dots of its own, and the extension.
        string[] parts = segments[^1].Split('.');
        return parts.Length > 2 && parts[1..^1].Any(part => part.Length > 0) && IsSize(parts[0]);
    }

    /// <summary>What an image is known by: its address without the signature when it can never change, else the whole address.</summary>
    public static string IdentityOf(Uri url) => IsRevisioned(url) ? From(url) : url.IsAbsoluteUri ? url.AbsoluteUri : url.OriginalString;

    private static bool IsSize(string variant) =>
        variant == "original" || (variant.Length > 1 && variant[0] == 'w' && variant.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0);

    private static bool IsSignature(string pair)
    {
        int equals = pair.IndexOf('=');
        string name = equals < 0 ? pair : pair[..equals];
        return SignatureParameters.Contains(name) || name.StartsWith("X-Amz-", StringComparison.OrdinalIgnoreCase);
    }
}
