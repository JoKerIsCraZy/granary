using Granary.Core.Api.Images;

namespace Granary.Core.Theme;

/// <summary>
/// The server's own branding pictures (its wordmark and mark), read from <c>GET /api/v2/theme/branding</c>. The server names
/// them relative to itself (silo-server internal/branding/render.go); a picture from anywhere else is not its own, and
/// fetching it would tell that host about this PC.
/// </summary>
public static class ServerAssets
{
    /// <summary>The server's answer, resolved against it; null when it names none or one on another host.</summary>
    public static Uri? Resolve(Uri server, string? url) => OnTheServer(server, ArtworkUrl.Resolve(server, url));

    /// <summary>An address kept from an earlier answer (<see cref="Servers.SavedBranding"/>), if it is still on the server.</summary>
    public static Uri? Saved(Uri server, string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? OnTheServer(server, uri) : null;

    private static Uri? OnTheServer(Uri server, Uri? url) =>
        url is not null && Uri.Compare(url, server, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0
            ? url
            : null;
}
