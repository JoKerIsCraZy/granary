using System.Globalization;
using Granary.Core.Texts;

namespace Granary.Core.Plugins;

/// <summary>A plugin's page for viewers, an entry of the sidebar's Apps.</summary>
/// <param name="Key">The installation and its page, as the web's link id: the parameter of <c>AppRoute.PluginApp</c>.</param>
/// <param name="Label">What the plugin calls the page, else its id.</param>
/// <param name="Path">The page's path under the installation, as the plugin declares it.</param>
/// <param name="Category">Where the plugin says it belongs, such as <c>Tools/Utilities</c>.</param>
public sealed record PluginApp(string Key, string Label, string PluginId, string InstallationId, string Path, string? Category = null);

/// <summary>Apps under one name; the only group of a flat list has none.</summary>
public sealed record PluginAppGroup(string Title, IReadOnlyList<PluginApp> Apps)
{
    // The web's key for plugins without a category, which it shares with a category of that name.
    private const string Uncategorized = "Other";

    /// <summary>
    /// The apps in the web's groups (<c>groupAppNavLinks</c>, components/AppSidebar.logic.ts): by the first part of their
    /// category once there are two or more, by name with Other last, else one flat list. Within a group they stay in the
    /// server's order.
    /// </summary>
    public static IReadOnlyList<PluginAppGroup> Of(IReadOnlyList<PluginApp> apps)
    {
        ArgumentNullException.ThrowIfNull(apps);
        if (apps.Count == 0)
        {
            return [];
        }
        var groups = apps.GroupBy(app => app.Category?.Split('/')[0].Trim() is { Length: > 0 } first ? first : Uncategorized, StringComparer.Ordinal).ToList();
        if (groups.Count < 2)
        {
            return [new PluginAppGroup("", apps)];
        }
        return [.. groups
            .OrderBy(group => group.Key == Uncategorized)
            .ThenBy(group => group.Key, StringComparer.Create(AppText.Language.Culture, CompareOptions.IgnoreCase))
            .Select(group => new PluginAppGroup(group.Key == Uncategorized ? AppText.Get("web.shell.sidebar.otherApps") : group.Key, [.. group]))];
    }
}
