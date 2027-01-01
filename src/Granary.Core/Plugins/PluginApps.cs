using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Plugins;
using Granary.Core.Auth;
using Granary.Core.Servers;
using Granary.Core.ViewModels;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Plugins;

/// <summary>
/// The sidebar's Apps: the pages the server's plugins offer viewers (<c>GET /api/v2/settings/plugins</c>), as the web lists
/// them (components/AppSidebar.tsx). Read again on the way through the app once <see cref="StaleAfter"/> has passed. A read
/// that fails keeps the list shown; a server without the call (404) has none.
/// </summary>
public sealed partial class PluginApps(ISessionManager session, PluginsApi plugins, TimeProvider time, ILogger<PluginApps> logger) : ObservableObject
{
    /// <summary>How long a list, or a failed read, stands before the next look reads it again: the web's 30 seconds.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(30);

    private (string ServerId, string? ProfileId)? _shownFor;
    private (string ServerId, string? ProfileId)? _asking;
    // The read in flight, which a second caller for the same profile waits for.
    private Task? _reading;
    // Counts the reads: only the newest one's answer counts.
    private int _generation;
    private DateTimeOffset _readAt;
    private bool _hasNoCall;

    /// <summary>The pages in the server's order; empty until read.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PluginApp> Links { get; private set; } = [];

    /// <summary>Reads the list for a profile it has not read it for, and again once it is stale.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (session is not { State: SessionState.Ready, ActiveServer: { } server })
        {
            _shownFor = null;
            Show([]);
            return;
        }
        var key = (server.Id, session.ProfileId);
        if (_asking == key && _reading is { } reading)
        {
            await reading.WaitAsync(cancellationToken);
            return;
        }
        if (_shownFor == key && (_hasNoCall || time.GetUtcNow() - _readAt < StaleAfter))
        {
            return;
        }
        if (_shownFor != key)
        {
            // Another server or profile: nothing of the last one's applies.
            _shownFor = null;
            _hasNoCall = false;
            Show([]);
        }
        _asking = key;
        // The read is everyone's: a caller that gives up stops waiting, it does not end the read for the others.
        var read = ReadAsync(server, key, ++_generation);
        _reading = read;
        await read.WaitAsync(cancellationToken);
    }

    private async Task ReadAsync(ServerEntry server, (string ServerId, string? ProfileId) key, int generation)
    {
        IReadOnlyList<PluginApp>? links = null;
        bool hasNoCall = false;
        try
        {
            links = LinksOf(await plugins.ListAsync(server.BaseUri));
        }
        catch (SiloApiException ex) when (ex.Status == 404)
        {
            logger.LogInformation("The server lists no plugins");
            links = [];
            hasNoCall = true;
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            logger.LogWarning(ex, "The server's plugins could not be read");
        }
        finally
        {
            if (generation == _generation)
            {
                _asking = null;
            }
        }
        // An answer for a profile left since leaves the current one's list alone, also once the viewer is back and a newer
        // read of the same profile's took its place.
        if (generation != _generation || session.State != SessionState.Ready || (session.ActiveServer?.Id, session.ProfileId) != key)
        {
            return;
        }
        _shownFor = key;
        _readAt = time.GetUtcNow();
        _hasNoCall = hasNoCall;
        if (links is not null)
        {
            Show(links);
        }
    }

    // The same list again changes nothing: the sidebar's entries stay as they are.
    private void Show(IReadOnlyList<PluginApp> links)
    {
        if (!links.SequenceEqual(Links))
        {
            Links = links;
        }
    }

    // As the web's pluginNavLinks (components/AppSidebar.tsx): pages for viewers only; the administrators' are the admin area's.
    private static IReadOnlyList<PluginApp> LinksOf(IReadOnlyList<PluginSettings> plugins) =>
        [.. plugins.SelectMany(plugin => (plugin.Routes ?? [])
            .Where(route => route.Navigable && route.NavigationKind == PluginRoute.UserNavigation)
            .Select(route => new PluginApp(
                $"{plugin.Id}:{(string.IsNullOrEmpty(route.Id) ? route.Path : route.Id)}",
                string.IsNullOrEmpty(route.NavigationLabel) ? plugin.PluginId : route.NavigationLabel,
                plugin.PluginId, plugin.Id, route.Path, plugin.Category)))
            .DistinctBy(link => link.Key)];
}
