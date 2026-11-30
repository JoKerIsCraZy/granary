using System.Diagnostics;
using Granary.App.Interop;
using Granary.Core.Auth.External;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;

namespace Granary.App.Services;

/// <summary>
/// <see cref="ISignInBrowser"/> on Windows: registers the app redirect for this Granary (<see cref="WindowsSignInScheme"/>), opens
/// the provider's sign-in in the default browser through the shell, and brings the main window back to the front when the
/// redirect came, as a notification's click does (<see cref="WindowsAppNotifications"/>).
/// </summary>
internal sealed class WindowsSignInBrowser(Func<MainWindow> window, ILogger<WindowsSignInBrowser> logger) : ISignInBrowser
{
    public SignInBrowserOpening Open(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (Environment.ProcessPath is not { } exePath)
        {
            return SignInBrowserOpening.Failed;
        }
        try
        {
            if (WindowsSignInScheme.Ensure(exePath) == SignInSchemeAction.LeaveTaken)
            {
                return SignInBrowserOpening.SchemeTaken;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            logger.LogWarning("Silo's sign-in redirect could not be registered for Granary ({Failure})", ex.GetType().Name);
            return SignInBrowserOpening.Failed;
        }
        try
        {
            // The address carries the PKCE challenge and the state, never the verifier; it is not logged all the same.
            using var browser = Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
            return SignInBrowserOpening.Opened;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            logger.LogWarning("The browser could not be opened for a provider sign-in ({Failure})", ex.GetType().Name);
            return SignInBrowserOpening.Failed;
        }
    }

    public void ReturnToApp()
    {
        var main = window();
        main.DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                if (main.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
                {
                    presenter.Restore();
                }
                main.Activate();
                ForegroundRight.Take(WinRT.Interop.WindowNative.GetWindowHandle(main));
            }
            catch (Exception ex)
            {
                logger.LogDebug("Granary's window could not come to the front after a sign-in ({Failure})", ex.GetType().Name);
            }
        });
    }
}
