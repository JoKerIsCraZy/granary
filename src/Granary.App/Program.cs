using Granary.Core.Auth.External;
using Granary.Core.Updates;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;

namespace Granary.App;

/// <summary>
/// The entry point, as the XAML compiler writes it, with a sign-in's redirect first and Velopack next: while an install, an update or an uninstall runs
/// Granary's exe with its own arguments, Velopack does its part and exits before any window opens (docs/release.md).
/// </summary>
public static class Program
{
    // How long a redirect waits for the Granary it belongs to. A flow that waits listens before the browser opens, so a
    // connection comes at once; a redirect nothing waits for ends this start quickly.
    private static readonly TimeSpan ForwardBudget = TimeSpan.FromMilliseconds(500);

    [STAThread]
    private static void Main(string[] args)
    {
        // The browser starts Granary with a provider sign-in's redirect, and any web page can open one. It goes to the Granary
        // whose sign-in waits for it, or nowhere, and this start ends at once: before Velopack's hooks, any window, log or data
        // (docs/architecture.md, "Signing in with a provider").
        if (SignInLaunch.Decide(args, redirect => SignInCallbackPipe.TryForward(redirect, ForwardBudget, Interop.ForegroundRight.GiveToPipeServer))
            == SignInLaunchAction.Exit)
        {
            return;
        }
        // Velopack would otherwise apply any newer package it finds in its packages folder at start. Only an update the
        // VelopackUpdater verified as signed is applied, as Granary exits. Uninstalling takes Granary's registration for
        // Windows' notifications off the PC (docs/release.md); Velopack ends the process right after the hook.
        // Silo's sign-in redirect goes too, when it is this install's (docs/architecture.md, "Signing in with a provider").
        VelopackApp.Build()
            .SetAutoApplyOnStartup(UpdateSafety.ApplyPackagesAtStart)
            .OnBeforeUninstallFastCallback(_ =>
            {
                Services.WindowsAppNotifications.RemoveRegistration();
                if (Environment.ProcessPath is { } exePath)
                {
                    Services.WindowsSignInScheme.Remove(exePath);
                }
            })
            .Run();
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(start =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }
}
