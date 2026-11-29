using Granary.Core.Auth.External;
using Granary.Core.Updates;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;

namespace Granary.App;

/// <summary>
/// The entry point, as the XAML compiler writes it, with Velopack first: while an install, an update or an uninstall runs
/// Granary's exe with its own arguments, Velopack does its part and exits before any window opens (docs/release.md).
/// </summary>
public static class Program
{
    // How long a redirect waits for the Granary it belongs to; one that waits is listening already.
    private static readonly TimeSpan ForwardBudget = TimeSpan.FromSeconds(2);

    [STAThread]
    private static void Main(string[] args)
    {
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
        // The browser starts Granary with a provider sign-in's redirect: it goes to the Granary whose sign-in waits for it, and
        // this one ends before any window, log or data is touched. One that no sign-in waits for is dropped: a running Granary
        // stays as it is, and without one Granary starts, its command line ignored (App.DeveloperSwitches).
        var launch = SignInLaunch.Decide(args,
            redirect => SignInCallbackPipe.TryForward(redirect, ForwardBudget, Interop.ForegroundRight.GiveToPipeServer),
            AnotherGranaryRuns);
        if (launch == SignInLaunchAction.Exit)
        {
            return;
        }
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(start =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }

    // Another Granary of this user, from any folder: the one the person has open, whose window the redirect should not double.
    private static bool AnotherGranaryRuns()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var others = System.Diagnostics.Process.GetProcessesByName(self.ProcessName);
        try
        {
            return others.Any(p => p.Id != self.Id && p.SessionId == self.SessionId);
        }
        finally
        {
            foreach (var process in others)
            {
                process.Dispose();
            }
        }
    }
}
