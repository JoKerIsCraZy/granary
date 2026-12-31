using System.Text.Json;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Settings;

/// <summary>One setting as it applies to the acting profile on this device, and where its value comes from.</summary>
/// <param name="Value">Any JSON value: a string, number, boolean, object, or null.</param>
public sealed record EffectiveSetting(string Key, JsonElement Value, string? Source);

public sealed record EffectiveSettings(IReadOnlyList<EffectiveSetting> Items, long Revision)
{
    public JsonElement? Find(string key) => Items.FirstOrDefault(i => i.Key == key)?.Value;
}

/// <summary>The body of <c>PUT /api/v2/settings/values/{key}</c>.</summary>
public sealed record SettingValueRequest(JsonElement Value);

/// <summary>Where a setting's explicit value is kept (docs/api-contract.md, 6.6).</summary>
public static class SettingScopes
{
    /// <summary>The acting profile, on every device.</summary>
    public const string Profile = "profile";

    /// <summary>
    /// The acting profile in the apps of this client family (<c>X-Silo-Client-Family</c>, <c>desktop</c> for Granary); it
    /// outranks the profile's value, and this device's outranks it.
    /// </summary>
    public const string ProfileClient = "profile_client";

    /// <summary>The acting profile on this device only (<c>X-Silo-Device-Id</c>); it outranks the profile's value.</summary>
    public const string ProfileDevice = "profile_device";
}

/// <summary><c>GET /api/v2/settings/overlay-config</c>: the server's card badge defaults, which a profile without a choice follows.</summary>
/// <param name="Defaults">The administrator's badge document, as a JSON string; null when none is set.</param>
/// <param name="Images">The images administrators uploaded for badges; null from a server before them.</param>
/// <param name="CustomOverlays">The badges administrators made, in display order; null from a server before them.</param>
public sealed record OverlayConfig(string? Defaults, bool Enabled, IReadOnlyList<OverlayConfigImage>? Images = null,
    IReadOnlyList<OverlayConfigCustom>? CustomOverlays = null);

/// <param name="Ref">What a badge document names the image by; its <paramref name="Url"/> never changes what it shows.</param>
public sealed record OverlayConfigImage(string? Ref, string? Name, string? Url, int Width, int Height);

/// <summary>A badge an administrator made: what it says and how it looks unless a profile changes it.</summary>
/// <param name="LabelMode"><c>static</c>, or <c>rank</c> for a title's place in the list.</param>
/// <param name="Image">An uploaded image's <c>ref</c>, beside the label.</param>
/// <param name="ValueImages">Uploaded images' <c>ref</c> by the value they stand for in place of the badge.</param>
public sealed record OverlayConfigCustom(string? Id, string? Name, string? Description, string? Label, string? LabelMode, bool DefaultEnabled,
    string? DefaultPosition, string? DefaultAccent, string? Image, IReadOnlyDictionary<string, string>? ValueImages, int SortOrder);

/// <summary><c>GET /api/v2/settings/contract/capabilities</c>: which settings the server knows.</summary>
/// <param name="SupportsDeviceRename">A device can be given a name of the profile's own (<c>PATCH /api/v2/devices/{device_id}</c>).</param>
/// <param name="SupportsCustomOverlays">Administrators can make badges of their own, and a profile can change them.</param>
public sealed record SettingsContractCapabilities(int ApiVersion, int ManifestRevision, IReadOnlyList<string>? ClientFamilies,
    bool SupportsDeviceRename = false, bool SupportsCustomOverlays = false);

/// <summary>The profile and device settings stored on the server (docs/api-contract.md, 6.6).</summary>
public sealed class SettingsApi(SiloHttp http)
{
    /// <summary>The settings contract version this client speaks; a server on another reports its revision only for its own.</summary>
    public const int ApiVersion = 1;

    /// <summary>The server's card badge defaults, which a profile without a choice follows.</summary>
    public Task<OverlayConfig> GetOverlayConfigAsync(Uri server, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, "api/v2/settings/overlay-config", SiloAuth.Profile, SiloJsonContext.Default.OverlayConfig, cancellationToken);

    public Task<SettingsContractCapabilities> GetCapabilitiesAsync(Uri server, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, "api/v2/settings/contract/capabilities", SiloAuth.Profile, SiloJsonContext.Default.SettingsContractCapabilities,
            cancellationToken);

    /// <summary>
    /// The effective values of <paramref name="keys"/> for the acting profile and this device. A key the
    /// server's contract does not know fails the whole call with 422.
    /// </summary>
    public Task<EffectiveSettings> GetEffectiveAsync(Uri server, IReadOnlyList<string> keys, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);
        string query = new QueryBuilder().AddEach("keys", keys).ToString();
        return http.GetAsync(server, "api/v2/settings/values/effective" + query, SiloAuth.Profile, SiloJsonContext.Default.EffectiveSettings, cancellationToken);
    }

    /// <summary>Replaces the explicit value of <paramref name="key"/> at <paramref name="scope"/> (<see cref="SettingScopes"/>).</summary>
    public Task SetValueAsync(Uri server, string key, JsonElement value, string scope, CancellationToken cancellationToken = default) =>
        http.SendAsync(HttpMethod.Put, server, ValuePath(key, scope), SiloAuth.Profile, new SettingValueRequest(value),
            SiloJsonContext.Default.SettingValueRequest, cancellationToken);

    /// <summary>
    /// As <see cref="SetValueAsync"/>, for a value that belongs to profile <paramref name="profileId"/>: it goes out only
    /// while the server acts as that profile, else it throws <see cref="ProfileChangedException"/> unsent.
    /// </summary>
    public Task SetValueAsProfileAsync(Uri server, string key, JsonElement value, string scope, string profileId,
        CancellationToken cancellationToken = default) =>
        http.SendAsProfileAsync(HttpMethod.Put, server, ValuePath(key, scope), profileId, new SettingValueRequest(value),
            SiloJsonContext.Default.SettingValueRequest, cancellationToken);

    /// <summary>
    /// As <see cref="SetValueAsProfileAsync"/>, bound to account <paramref name="accountId"/> as well, for a value a download's
    /// play sets: it never goes out under another account signed in on the same server, whatever its profile's id.
    /// </summary>
    public Task SetValueAsAccountProfileAsync(Uri server, string key, JsonElement value, string scope, string accountId, string profileId,
        CancellationToken cancellationToken = default) =>
        http.SendAsAccountProfileAsync(HttpMethod.Put, server, ValuePath(key, scope), accountId, profileId, new SettingValueRequest(value),
            SiloJsonContext.Default.SettingValueRequest, cancellationToken);

    /// <summary>Removes the explicit value of <paramref name="key"/> at <paramref name="scope"/>, so it inherits again; 404 when there is none.</summary>
    public Task ClearValueAsync(Uri server, string key, string scope, CancellationToken cancellationToken = default) =>
        http.SendAsync(HttpMethod.Delete, server, ValuePath(key, scope), SiloAuth.Profile, cancellationToken);

    /// <summary>
    /// As <see cref="ClearValueAsync"/>, for a value that belongs to profile <paramref name="profileId"/>: it goes out only
    /// while the server acts as that profile, else it throws <see cref="ProfileChangedException"/> unsent.
    /// </summary>
    public Task ClearValueAsProfileAsync(Uri server, string key, string scope, string profileId, CancellationToken cancellationToken = default) =>
        http.SendAsProfileAsync(HttpMethod.Delete, server, ValuePath(key, scope), profileId, cancellationToken);

    /// <summary>As <see cref="ClearValueAsProfileAsync"/>, bound to account <paramref name="accountId"/> as well.</summary>
    public Task ClearValueAsAccountProfileAsync(Uri server, string key, string scope, string accountId, string profileId,
        CancellationToken cancellationToken = default) =>
        http.SendAsAccountProfileAsync(HttpMethod.Delete, server, ValuePath(key, scope), accountId, profileId, cancellationToken);

    private static string ValuePath(string key, string scope) =>
        "api/v2/settings/values/" + SiloHttp.PathSegment(key, nameof(key)) + new QueryBuilder().Add("scope", scope);
}
