using System.Diagnostics;
using Granary.App.Services;
using Granary.Core;
using Granary.Core.Abstractions;
using Granary.Core.Playback;
using Granary.Core.Plugins;
using Granary.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.System;

namespace Granary.App.Views;

// The WebView2 of a plugin's page. It carries only the launch cookie, never Granary's own sign-in, stays on the plugins'
// pages of the profile's server (PluginWebPolicy), and is granted nothing. The page itself works as in a browser: its
// dialogs, menus and downloads are its own (docs/architecture.md, "Plugin apps"). No address is logged: a plugin's may
// carry what the viewer does in it.
public sealed partial class PluginAppPage
{
    // F11 from a page toggles the window at most this often, whatever the page posts: each toggle resizes the window.
    private static readonly TimeSpan FullScreenInterval = TimeSpan.FromMilliseconds(500);

    private long? _fullScreenToggledAt;
    private WebView2? _web;
    private CoreWebView2? _core;
    // The server whose plugin pages the browser may show.
    private Uri? _server;
    // The browser has shown a page of the plugin's.
    private bool _hasShown;

    private async void StartBrowser(WebView2 web, PluginPage page)
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateWithOptionsAsync("", AppPaths.PluginAppsDirectory, new CoreWebView2EnvironmentOptions());
            if (!ReferenceEquals(_web, web))
            {
                return;
            }
            // InPrivate: the launch cookie and what a plugin keeps last only as long as the page, never on disk, so nothing
            // of one profile is there for the next.
            var controller = environment.CreateCoreWebView2ControllerOptions();
            controller.IsInPrivateModeEnabled = true;
            await web.EnsureCoreWebView2Async(environment, controller);
            if (!ReferenceEquals(_web, web))
            {
                // Closed while it started: its browser came up after the control was closed, and goes now.
                CloseBrowser(web);
                return;
            }
            if (web.CoreWebView2 is not { } core)
            {
                ViewModel.PageFailed();
                return;
            }
            _server = page.Server;
            _hasShown = false;
            _core = core;
            SetUp(core);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(PluginWebPolicy.KeysScript);
            if (!ReferenceEquals(_core, core))
            {
                return;
            }
            var launch = page.Cookie;
            var cookie = core.CookieManager.CreateCookie(launch.Name, launch.Value, launch.Domain, launch.Path);
            cookie.IsHttpOnly = true;
            cookie.IsSecure = launch.IsSecure;
            cookie.SameSite = CoreWebView2CookieSameSiteKind.Lax;
            core.CookieManager.AddOrUpdateCookie(cookie);
            core.Navigate(page.Address.AbsoluteUri);
        }
        catch (Exception ex) when (!ReferenceEquals(_web, web))
        {
            // Closed while it started: its start broke off with it.
            _logger.LogDebug("A closed plugin page's browser stopped starting: {Error}", ex.GetType().Name);
        }
        catch (Exception ex)
        {
            // async void: nothing may escape. Also a PC without the WebView2 runtime.
            _logger.LogWarning("A plugin page's browser did not start: {Error} 0x{Code:X8}", ex.GetType().Name, ex.HResult);
            ViewModel.PageFailed();
        }
    }

    private void SetUp(CoreWebView2 core)
    {
        var settings = core.Settings;
        settings.AreDevToolsEnabled = false;
        settings.AreHostObjectsAllowed = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsBuiltInErrorPageEnabled = false;
        core.NavigationStarting += OnNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NewWindowRequested += OnNewWindowRequested;
        core.WebMessageReceived += OnWebMessageReceived;
        core.ProcessFailed += OnProcessFailed;
        core.PermissionRequested += OnPermissionRequested;
        core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
        core.BasicAuthenticationRequested += OnBasicAuthenticationRequested;
    }

    private void TearDown()
    {
        _server = null;
        if (_core is { } core)
        {
            _core = null;
            core.NavigationStarting -= OnNavigationStarting;
            core.NavigationCompleted -= OnNavigationCompleted;
            core.NewWindowRequested -= OnNewWindowRequested;
            core.WebMessageReceived -= OnWebMessageReceived;
            core.ProcessFailed -= OnProcessFailed;
            core.PermissionRequested -= OnPermissionRequested;
            core.LaunchingExternalUriScheme -= OnLaunchingExternalUriScheme;
            core.BasicAuthenticationRequested -= OnBasicAuthenticationRequested;
        }
        if (_web is { } web)
        {
            _web = null;
            WebHost.Child = null;
            // Closed once the WebView's own event that ended the page (a message, a failed process) has returned.
            if (!DispatcherQueue.TryEnqueue(() => CloseBrowser(web)))
            {
                CloseBrowser(web);
            }
        }
    }

    private void CloseBrowser(WebView2 web)
    {
        try
        {
            web.Close();
        }
        catch (Exception ex)
        {
            _logger.LogWarning("A plugin page's browser did not close: {Error} 0x{Code:X8}", ex.GetType().Name, ex.HResult);
        }
    }

    // On the plugins' pages the page goes where it likes. A link the viewer clicked that leads elsewhere opens in the
    // browser, as does the page it redirects to, or plays in Granary's player when it is the web's player it leads to; what
    // the page tries by itself is dropped.
    private void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (_server is not { } server || PluginWebPolicy.AllowsNavigation(server, args.Uri))
        {
            return;
        }
        args.Cancel = true;
        LeaveTo(args.Uri, _hasShown && args.IsUserInitiated);
        if (!_hasShown)
        {
            // The plugin's first page is somewhere else: there is nothing to show here.
            ViewModel.PageFailed();
        }
    }

    private void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        // Another navigation took this one's place, or Granary refused it: the page that shows stays.
        if (args.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled)
        {
            return;
        }
        if (PluginWebPolicy.Fails(!_hasShown, args.IsSuccess, args.HttpStatusCode, args.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionAborted))
        {
            _logger.LogWarning("A plugin's page did not open: HTTP {Status}, {Error}", args.HttpStatusCode, args.WebErrorStatus);
            ViewModel.PageFailed();
            return;
        }
        _hasShown = true;
        ViewModel.PageShown();
    }

    // Granary has one window for the plugin: a page of its own opens in place, a title in the player, any other page in the
    // browser.
    private void OnNewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        args.Handled = true;
        if (args.IsUserInitiated && _server is { } server && PluginWebPolicy.AllowsNavigation(server, args.Uri))
        {
            sender.Navigate(args.Uri);
            return;
        }
        LeaveTo(args.Uri, args.IsUserInitiated);
    }

    private void OnWebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (_server is not { } server)
        {
            return;
        }
        switch (PluginWebPolicy.KeyOf(server, args.Source, args.WebMessageAsJson))
        {
            case PluginPageKey.Back when sender.CanGoBack:
                sender.GoBack();
                break;
            case PluginPageKey.Back:
                App.Services.GetRequiredService<INavigationService>().GoBack();
                break;
            case PluginPageKey.Leave:
                App.Services.GetRequiredService<MainWindow>().LeaveByEscape();
                break;
            case PluginPageKey.FullScreen when _fullScreenToggledAt is not { } last || Stopwatch.GetElapsedTime(last) >= FullScreenInterval:
                _fullScreenToggledAt = Stopwatch.GetTimestamp();
                App.Services.GetRequiredService<WindowModeService>().ToggleFullScreen();
                break;
        }
    }

    // The browser or the page's renderer gone: the page cannot go on. Other processes come back by themselves, and an
    // unresponsive page may still answer.
    private void OnProcessFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
    {
        _logger.LogWarning("A WebView2 process of a plugin's page failed: {Kind}", args.ProcessFailedKind);
        if (args.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)
        {
            ViewModel.PageFailed();
        }
    }

    // Camera, microphone, location, clipboard: a plugin's page gets none of them.
    private void OnPermissionRequested(CoreWebView2 sender, CoreWebView2PermissionRequestedEventArgs args) => args.State = CoreWebView2PermissionState.Deny;

    private void OnLaunchingExternalUriScheme(CoreWebView2 sender, CoreWebView2LaunchingExternalUriSchemeEventArgs args) => args.Cancel = true;

    private void OnBasicAuthenticationRequested(CoreWebView2 sender, CoreWebView2BasicAuthenticationRequestedEventArgs args) => args.Cancel = true;

    // Once the browser's own event has returned: the player hides the page, and the browser with it. The second click of a
    // double click asks again, when the title already plays.
    private void Play(PlayRequest title)
    {
        var core = _core;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (core is not null && ReferenceEquals(_core, core) && !App.Services.GetRequiredService<MainWindow>().IsPlayerFull)
            {
                ViewModel.Play(title);
            }
        });
    }

    private async void LeaveTo(string? url, bool isAsked)
    {
        if (isAsked && _server is { } server && PluginWebPolicy.PlayOf(server, url) is { } title)
        {
            Play(title);
            return;
        }
        if (!isAsked || PluginWebPolicy.BrowserTarget(url) is not { } target)
        {
            _logger.LogInformation("A plugin's page was kept from leaving its server");
            return;
        }
        try
        {
            if (!await Launcher.LaunchUriAsync(target))
            {
                _logger.LogWarning("The browser did not open a plugin's link");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("A plugin's link could not be opened: {Error}", ex.GetType().Name);
        }
    }
}
