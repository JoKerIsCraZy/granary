using System.Text.Json.Serialization;

namespace Granary.Core.Api.Plugins;

/// <summary>The server's enabled plugins (<c>GET /api/v2/settings/plugins</c>), the same for every account.</summary>
public sealed record PluginSettingsCollection
{
    public IReadOnlyList<PluginSettings>? Items { get; init; }
}

/// <summary>One installed plugin, with the pages and calls it serves; what Granary does not use is left out.</summary>
public sealed record PluginSettings
{
    /// <summary>The installation's id, which its addresses carry.</summary>
    public string Id { get; init; } = "";

    /// <summary>The plugin's own id, such as <c>movie-night</c>.</summary>
    public string PluginId { get; init; } = "";

    /// <summary>Where it belongs, a path such as <c>Tools/Utilities</c>; null when it names none.</summary>
    public string? Category { get; init; }

    public IReadOnlyList<PluginRoute>? Routes { get; init; }
}

/// <summary>One address a plugin serves.</summary>
public sealed record PluginRoute
{
    /// <summary>The <see cref="NavigationKind"/> of a page for viewers; <c>admin</c> is one for administrators.</summary>
    public const string UserNavigation = "user";

    public string? Id { get; init; }

    /// <summary>The path under the installation; a trailing <c>/*</c> takes everything beneath it.</summary>
    public string Path { get; init; } = "";

    /// <summary>A page to open, not a call of one.</summary>
    public bool Navigable { get; init; }

    public string? NavigationLabel { get; init; }

    public string? NavigationKind { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(PluginSettingsCollection))]
internal sealed partial class PluginsJsonContext : JsonSerializerContext;
