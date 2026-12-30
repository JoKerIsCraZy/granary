namespace Granary.Core.Api.Plugins;

/// <summary>The server's plugins and the launch of their pages (docs/api-contract.md, 7.21).</summary>
public sealed class PluginsApi(SiloHttp http)
{
    /// <summary>The cookie a launch sets, which opens the plugins' pages as the profile.</summary>
    private const string LaunchCookieName = "silo_plugin_access";

    /// <summary>The enabled plugins with their pages.</summary>
    public async Task<IReadOnlyList<PluginSettings>> ListAsync(Uri server, CancellationToken cancellationToken = default)
    {
        var plugins = await http.GetAsync(server, "api/v2/settings/plugins", SiloAuth.Profile, PluginsJsonContext.Default.PluginSettingsCollection,
            cancellationToken).ConfigureAwait(false);
        return plugins.Items ?? [];
    }

    /// <summary>
    /// Lets profile <paramref name="profileId"/> into the plugins' pages for five minutes, which the server prolongs while
    /// they are used. Only while the server still acts as that profile, else it throws <see cref="ProfileChangedException"/>.
    /// </summary>
    public async Task<PluginLaunch> LaunchAsync(Uri server, string profileId, CancellationToken cancellationToken = default)
    {
        var cookies = await http.SendForCookiesAsProfileAsync(HttpMethod.Post, server, "api/v2/auth/plugin-launch", profileId, cancellationToken)
            .ConfigureAwait(false);
        return cookies.Select(cookie => PluginLaunch.Parse(cookie, LaunchCookieName)).FirstOrDefault(launch => launch is not null)
            ?? throw new HttpRequestException(HttpRequestError.InvalidResponse, "The server answered a plugin's launch without its cookie.");
    }
}

/// <summary>
/// A granted launch: the cookie that opens the plugins' pages as the profile. A credential, so it prints as its name alone.
/// </summary>
public sealed class PluginLaunch
{
    private PluginLaunch(string name, string value, bool isSecure) => (Name, Value, IsSecure) = (name, value, isSecure);

    public string Name { get; }

    public string Value { get; }

    /// <summary>The server knows itself reached over https, and the cookie goes over nothing else.</summary>
    public bool IsSecure { get; }

    /// <summary>The launch in a <c>Set-Cookie</c> header; null when it sets another cookie or an empty one.</summary>
    internal static PluginLaunch? Parse(string setCookie, string name)
    {
        string[] parts = setCookie.Split(';', StringSplitOptions.TrimEntries);
        int equals = parts[0].IndexOf('=', StringComparison.Ordinal);
        return equals > 0 && parts[0][..equals] == name && parts[0][(equals + 1)..] is { Length: > 0 } value
            ? new PluginLaunch(name, value, parts.Skip(1).Contains("Secure", StringComparer.OrdinalIgnoreCase))
            : null;
    }

    public override string ToString() => Name;
}
