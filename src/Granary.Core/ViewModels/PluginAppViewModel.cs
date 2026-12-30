using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Plugins;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Plugins;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

public enum PluginAppState
{
    Closed,

    /// <summary>The server is asked to let the profile in, or the page is on its way.</summary>
    Loading,

    /// <summary>The page shows.</summary>
    Open,

    /// <summary>It did not open; Retry starts again.</summary>
    Failed,
}

/// <summary>A plugin's page to open: its address and the cookie that lets the profile in.</summary>
/// <param name="Server">The server's saved address, which the page may not leave.</param>
public sealed record PluginPage(Uri Server, Uri Address, PluginPageCookie Cookie);

/// <summary>The launch cookie as the page's browser takes it, for the plugins' pages alone. It prints without its value.</summary>
public sealed record PluginPageCookie(string Name, string Value, string Domain, string Path, bool IsSecure)
{
    public override string ToString() => $"{Name} for {Domain}{Path}";
}

/// <summary>
/// A plugin's page from the sidebar's Apps, in Granary (the App's PluginAppPage holds the WebView2 and reports to this). As
/// the web's <c>navigateToPluginRoute</c> (lib/buildPluginHref.ts), the server first lets the profile in, then the page
/// opens; an answer that comes once another profile acts opens nothing. Silo's apps show no plugin pages: here Granary goes
/// further than they do.
/// </summary>
public sealed partial class PluginAppViewModel(ISessionManager session, PluginApps apps, PluginsApi plugins, INavigationService navigation,
    ILogger<PluginAppViewModel> logger) : ObservableObject
{
    private string? _key;
    private int _generation;
    // The sign-in the page was launched for.
    private (string ServerId, string ProfileId)? _launchedFor;

    /// <summary>The page may open now: the browser gets the cookie, then goes to the address.</summary>
    public event EventHandler<PluginPage>? Opened;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(HasFailed), nameof(FailureText))]
    public partial PluginAppState State { get; private set; }

    /// <summary>The app's name in the sidebar, for screen readers; empty until it is known.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    public bool IsLoading => State == PluginAppState.Loading;

    public bool HasFailed => State == PluginAppState.Failed;

    /// <summary>The web's words for a page that did not open; empty otherwise.</summary>
    public string FailureText => HasFailed ? AppText.Get("web.common.shell.pluginOpenFailed") : "";

    /// <summary>Opens the app <paramref name="key"/> (<see cref="PluginApp.Key"/>), launched anew each time; one the server does not list fails.</summary>
    public async Task OpenAsync(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        _key = key;
        int generation = ++_generation;
        State = PluginAppState.Loading;
        PluginPage? page = null;
        try
        {
            page = await LaunchAsync(key);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            logger.LogWarning(ex, "A plugin's page could not be launched");
        }
        if (generation != _generation)
        {
            return;
        }
        if (page is null)
        {
            State = PluginAppState.Failed;
            return;
        }
        Opened?.Invoke(this, page);
    }

    [RelayCommand]
    private Task RetryAsync() => _key is { } key ? OpenAsync(key) : Task.CompletedTask;

    /// <summary>The browser shows the page.</summary>
    public void PageShown()
    {
        if (State == PluginAppState.Loading)
        {
            State = PluginAppState.Open;
        }
    }

    /// <summary>The browser could not show the page, or lost it.</summary>
    public void PageFailed()
    {
        if (State is PluginAppState.Loading or PluginAppState.Open)
        {
            State = PluginAppState.Failed;
        }
    }

    /// <summary>
    /// Plays a title the page asked the web's player for (<see cref="PluginWebPolicy.PlayOf"/>) in Granary's own, over the
    /// page, which is there again after it. Only while the page shows and the sign-in it was launched for still acts.
    /// </summary>
    public void Play(PlayRequest title)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (State != PluginAppState.Open || session is not { State: SessionState.Ready, ActiveServer: { } server, ProfileId: { } profile }
            || _launchedFor != (server.Id, profile))
        {
            logger.LogInformation("A plugin's title was not played: its page or its profile is gone");
            return;
        }
        navigation.NavigateTo(AppRoute.Player, title);
    }

    /// <summary>The page is left: a launch still on its way opens nothing.</summary>
    public void Close()
    {
        _generation++;
        State = PluginAppState.Closed;
    }

    private async Task<PluginPage?> LaunchAsync(string key)
    {
        if (Find(key) is null)
        {
            // Opened before the sidebar read its list, as a start on this page.
            await apps.RefreshAsync();
        }
        if (Find(key) is not { } app || session is not { State: SessionState.Ready, ActiveServer: { } server, ProfileId: { } profile })
        {
            logger.LogWarning("The server no longer lists this plugin's page");
            return null;
        }
        Title = app.Label;
        if (PluginWebPolicy.PageOf(server.BaseUri, app) is not { } address)
        {
            logger.LogWarning("The plugin {PluginId} declares a page outside its own", app.PluginId);
            return null;
        }
        var launch = await plugins.LaunchAsync(server.BaseUri, profile);
        if ((session.ActiveServer?.Id, session.ProfileId) != (server.Id, profile))
        {
            logger.LogInformation("A plugin's page was not opened: another profile acts now");
            return null;
        }
        _launchedFor = (server.Id, profile);
        return new PluginPage(server.BaseUri, address,
            new PluginPageCookie(launch.Name, launch.Value, PluginWebPolicy.CookieDomainOf(server.BaseUri), PluginWebPolicy.ContentPathOf(server.BaseUri),
                launch.IsSecure));
    }

    private PluginApp? Find(string key) => apps.Links.FirstOrDefault(app => app.Key == key);
}
