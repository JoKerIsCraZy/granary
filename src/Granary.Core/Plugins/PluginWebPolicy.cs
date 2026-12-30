using System.Text.Json;
using Granary.Core.Api;

namespace Granary.Core.Plugins;

/// <summary>A key of the window's own, pressed while a plugin's page has the keyboard.</summary>
public enum PluginPageKey
{
    /// <summary>Back (Alt+Left, a Back key, the mouse's back button): the plugin's page before, else the page under it.</summary>
    Back,

    /// <summary>Esc the page made nothing of: out of the page, as Esc on any other.</summary>
    Leave,

    /// <summary>F11: the window's full screen.</summary>
    FullScreen,
}

/// <summary>
/// Where the WebView of a plugin's page may go (PluginAppPage asks before every navigation): the plugins' own pages on the
/// profile's server and nowhere else. A link the viewer clicks that leads elsewhere opens in the browser.
/// </summary>
public static class PluginWebPolicy
{
    /// <summary>Where the server keeps its plugins' pages, and what their launch cookie is for.</summary>
    public const string ContentPath = "api/v2/plugin-content";

    // The web's own theme (index.html, data-theme), which it hands every plugin page (lib/buildPluginHref.ts).
    private const string Theme = "theme=midnight-cinema";

    /// <summary>
    /// Runs in the plugin's pages before their own scripts: hands Granary the keys a page would otherwise keep from the
    /// window. It tells Granary nothing else. Esc counts only when the page has no use for it: not when the page handled it,
    /// nor while something of the page's fills the screen, a dialog of its own was open, or a field had the focus.
    /// </summary>
    public static readonly string KeysScript = """
        (() => {
          const host = window.chrome && window.chrome.webview;
          if (!host || window.top !== window) {
            return;
          }
          const say = (event, key) => {
            event.preventDefault();
            host.postMessage({ key });
          };
          const usesEscape = (target) => document.fullscreenElement
            || (target instanceof Element && target.closest("input, textarea, select, [contenteditable]"))
            || [...document.querySelectorAll('dialog[open], [role="dialog"], [aria-modal="true"]')].some((dialog) => dialog.getClientRects().length > 0);
          window.addEventListener("keydown", (event) => {
            if (event.repeat) {
              return;
            }
            if (event.key === "F11") {
              say(event, "fullscreen");
            } else if (event.key === "BrowserBack" || (event.altKey && event.key === "ArrowLeft")) {
              say(event, "back");
            } else if (event.key === "Escape" && !usesEscape(event.target)) {
              // Once the page's own scripts have seen it.
              setTimeout(() => event.defaultPrevented || host.postMessage({ key: "leave" }));
            }
          }, true);
          window.addEventListener("mouseup", (event) => {
            if (event.button === 3) {
              say(event, "back");
            }
          }, true);
        })();
        """.ReplaceLineEndings("\n");

    /// <summary>The page's address, as the web's (lib/pluginRoutes.ts, <c>pluginRouteHref</c>); null when its path leads out of the plugins' pages.</summary>
    public static Uri? PageOf(Uri server, PluginApp app)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(app);
        if (!app.Path.StartsWith('/'))
        {
            return null;
        }
        string path = app.Path.EndsWith("/*", StringComparison.Ordinal) ? app.Path[..^2] : app.Path;
        string plugin = $"{ContentPath}/plugins/{SiloHttp.Escape(app.InstallationId)}";
        var page = SiloHttp.BuildUri(server, $"{plugin}{path}{(path.Contains('?', StringComparison.Ordinal) ? '&' : '?')}{Theme}");
        return AllowsNavigation(server, page.AbsoluteUri) ? page : null;
    }

    /// <summary>The page goes only to the plugins' pages of its own server, on the same scheme, host and port.</summary>
    public static bool AllowsNavigation(Uri server, string? url)
    {
        ArgumentNullException.ThrowIfNull(server);
        return Parse(url) is { } uri
            && Uri.Compare(uri, server, UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) == 0
            // An escaped dot or slash could still climb out once the server unescapes it.
            && !uri.AbsolutePath.Contains("%2e", StringComparison.OrdinalIgnoreCase)
            && !uri.AbsolutePath.Contains("%2f", StringComparison.OrdinalIgnoreCase)
            && uri.AbsolutePath.StartsWith(ContentPathOf(server) + "/", StringComparison.Ordinal);
    }

    /// <summary>The path the launch cookie goes with: the plugins' pages, under the server's own path if it has one.</summary>
    public static string ContentPathOf(Uri server) => SiloHttp.BuildUri(server, ContentPath).AbsolutePath;

    /// <summary>The one host the launch cookie goes to, as the browser writes it: an IPv6 address keeps its brackets.</summary>
    public static string CookieDomainOf(Uri server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return server.HostNameType == UriHostNameType.IPv6 ? server.Host : server.IdnHost;
    }

    /// <summary>What a clicked link that leaves the plugin opens in the browser: a web page; null for anything else, which is dropped.</summary>
    public static Uri? BrowserTarget(string? url) => Parse(url);

    /// <summary>The key a page hands on (<see cref="KeysScript"/>); null from any other page or for anything else.</summary>
    public static PluginPageKey? KeyOf(Uri server, string? source, string? json)
    {
        if (string.IsNullOrEmpty(json) || !AllowsNavigation(server, source))
        {
            return null;
        }
        try
        {
            using var message = JsonDocument.Parse(json);
            return message.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("key", out var key)
                && key.ValueKind == JsonValueKind.String
                ? key.GetString() switch
                {
                    "back" => PluginPageKey.Back,
                    "leave" => PluginPageKey.Leave,
                    "fullscreen" => PluginPageKey.FullScreen,
                    _ => null,
                }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether a navigation that ended left nothing to show. The first page has to be one. After it, the plugin's own error
    /// pages stay, a download's navigation breaks off, and a launch that ran out (401, 403) needs a new one.
    /// </summary>
    /// <param name="isAborted">It broke off rather than failed to reach the server.</param>
    public static bool Fails(bool isFirst, bool isSuccess, int httpStatus, bool isAborted) => httpStatus switch
    {
        401 or 403 => true,
        >= 400 => isFirst,
        > 0 => false,
        _ => !isSuccess && (isFirst || !isAborted),
    };

    private static Uri? Parse(string? url) =>
        url is { Length: > 0 } && Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && uri.UserInfo.Length == 0
            ? uri
            : null;
}
