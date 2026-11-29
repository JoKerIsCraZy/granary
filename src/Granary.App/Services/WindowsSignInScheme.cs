using Granary.Core.Auth.External;
using Microsoft.Win32;

namespace Granary.App.Services;

/// <summary>
/// The registration that makes Windows hand Silo's app redirect (<c>org.siloserver.silo:</c>) to Granary, for the current user
/// only: <c>HKCU\Software\Classes\org.siloserver.silo</c> with <c>URL Protocol</c> and <c>shell\open\command</c>, as unpackaged
/// apps register a scheme. Written when a provider sign-in starts, by the rule of <see cref="SignInSchemeRegistration"/>, so it
/// follows the copy of Granary that signs in (an update keeps Velopack's <c>current</c> folder, and with it the path); taken off
/// at uninstall when it is this install's (Program.Main).
/// </summary>
internal static class WindowsSignInScheme
{
    private const string KeyPath = @"Software\Classes\" + NativeSignIn.CallbackScheme;
    private const string CommandPath = @"shell\open\command";

    /// <summary>Makes sure the redirect opens <paramref name="exePath"/>, unless another program holds it (<see cref="SignInSchemeAction.LeaveTaken"/>).</summary>
    /// <exception cref="UnauthorizedAccessException">The user's registry could not be written.</exception>
    /// <exception cref="IOException">The user's registry could not be written.</exception>
    public static SignInSchemeAction Ensure(string exePath)
    {
        string? command;
        using (var existing = Registry.CurrentUser.OpenSubKey(KeyPath + @"\" + CommandPath))
        {
            command = existing?.GetValue(null) as string;
        }
        var action = SignInSchemeRegistration.Decide(command, exePath, File.Exists);
        if (action != SignInSchemeAction.Write)
        {
            return action;
        }
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
        key.SetValue(null, "URL:Silo sign-in");
        key.SetValue("URL Protocol", "");
        using (var icon = key.CreateSubKey("DefaultIcon", writable: true))
        {
            icon.SetValue(null, $"\"{exePath}\",0");
        }
        using (var open = key.CreateSubKey(CommandPath, writable: true))
        {
            open.SetValue(null, SignInSchemeRegistration.CommandFor(exePath));
        }
        return action;
    }

    /// <summary>Takes the registration off when it opens <paramref name="exePath"/>; another program's or another Granary's stays. Never throws.</summary>
    public static void Remove(string exePath)
    {
        try
        {
            string? command;
            using (var existing = Registry.CurrentUser.OpenSubKey(KeyPath + @"\" + CommandPath))
            {
                command = existing?.GetValue(null) as string;
            }
            if (SignInSchemeRegistration.IsFor(command, exePath))
            {
                Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
            }
        }
        catch (Exception)
        {
            // Nothing to log to: the app's logs are not set up while Velopack uninstalls it.
        }
    }
}
