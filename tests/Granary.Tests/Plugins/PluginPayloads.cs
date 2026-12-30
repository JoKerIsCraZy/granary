using System.Net;
using Granary.Tests.Profiles;

namespace Granary.Tests.Plugins;

/// <summary>What the server answers about its plugins and to a plugin page's launch.</summary>
internal static class PluginPayloads
{
    public const string ListPath = "api/v2/settings/plugins";

    public const string LaunchPath = "api/v2/auth/plugin-launch";

    /// <summary>The launch cookie's value: it opens plugin pages as the profile, so it belongs in no log.</summary>
    public const string CookieValue = "eyJhbGciOiJIUzI1NiJ9.eyJwdXJwb3NlIjoicGx1Z2luIn0.c2lnbmF0dXJl";

    /// <summary>Movie Night with one page for viewers, one for administrators and a call that is no page.</summary>
    public const string MovieNight = """
        { "items": [{
            "id": "3", "plugin_id": "movie-night", "version": "1.2.0", "user_config_schema": [], "assets": [],
            "routes": [
                { "id": "home", "method": "GET", "path": "/app/*", "access": "authenticated", "navigable": true,
                  "navigation_label": "Movie Night", "navigation_kind": "user", "static_asset": "" },
                { "id": "admin", "method": "GET", "path": "/admin", "access": "admin", "navigable": true,
                  "navigation_label": "Movie Night admin", "navigation_kind": "admin", "static_asset": "" },
                { "id": "vote", "method": "POST", "path": "/api/vote", "access": "authenticated", "navigable": false,
                  "navigation_label": "", "navigation_kind": "user", "static_asset": "" }
            ] }] }
        """;

    public const string None = """{ "items": [] }""";

    /// <summary>One plugin with one page, named by the plugin's id when <paramref name="label"/> is empty.</summary>
    public static string Plugin(string id, string pluginId, string label, string? category = null, string path = "/") => $$"""
        { "id": "{{id}}", "plugin_id": "{{pluginId}}", "version": "1", "user_config_schema": [], "assets": []{{(category is null ? "" : $", \"category\": \"{category}\"")}},
          "routes": [{ "id": "home", "method": "GET", "path": "{{path}}", "access": "authenticated", "navigable": true,
                       "navigation_label": "{{label}}", "navigation_kind": "user", "static_asset": "" }] }
        """;

    public static string List(params string[] plugins) => $$"""{ "items": [{{string.Join(",", plugins)}}] }""";

    /// <summary>A launch the server grants, with <paramref name="cookies"/> as its <c>Set-Cookie</c> headers.</summary>
    public static Func<Task<HttpResponseMessage>> Launch(params string[] cookies) => async () =>
    {
        var response = await ScriptedSilo.Json(HttpStatusCode.OK, """{ "expires_in": 300 }""")();
        foreach (string cookie in cookies)
        {
            response.Headers.TryAddWithoutValidation("Set-Cookie", cookie);
        }
        return response;
    };

    public static Func<Task<HttpResponseMessage>> Launch() => Launch(Cookie());

    public static string Cookie(string value = CookieValue, bool secure = true) =>
        $"silo_plugin_access={value}; Path=/api/v2/plugin-content; Max-Age=300; HttpOnly{(secure ? "; Secure" : "")}; SameSite=Lax";
}
