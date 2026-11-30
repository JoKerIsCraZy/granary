using Granary.Core.Auth.External;
using Microsoft.Win32;

namespace Granary.App.Services;

/// <summary>
/// The registration that makes Windows hand Silo's app redirect (<c>org.siloserver.silo:</c>) to Granary, for the current user
/// only: <c>HKCU\Software\Classes\org.siloserver.silo</c> with <c>URL Protocol</c>, <c>DefaultIcon</c>,
/// <c>shell\open\command</c> and Granary's mark, as unpackaged apps register a scheme. Written when a provider sign-in starts,
/// by the rule of <see cref="SignInSchemeRegistration"/>, judged on the registration Windows uses; taken off at uninstall when
/// it is this install's own (Program.Main). Only the user's registration is ever written or removed.
/// </summary>
internal static class WindowsSignInScheme
{
    private const string KeyPath = @"Software\Classes\" + NativeSignIn.CallbackScheme;

    // Deeper than anything Granary writes; whatever lies below only makes the key not Granary's.
    private const int ReadDepth = 4;

    /// <summary>Makes sure the redirect opens <paramref name="exePath"/>, unless the scheme is another program's (<see cref="SignInSchemeAction.LeaveTaken"/>).</summary>
    /// <exception cref="UnauthorizedAccessException">The user's registry could not be written.</exception>
    /// <exception cref="IOException">The user's registry could not be written.</exception>
    public static SignInSchemeAction Ensure(string exePath)
    {
        // The registration Windows uses: the user's if there is one, else the machine's (HKEY_CLASSES_ROOT's merged view).
        bool readable = TryRead(Registry.ClassesRoot, NativeSignIn.CallbackScheme, out var effective);
        var action = SignInSchemeRegistration.Decide(effective, readable, exePath);
        if (action != SignInSchemeAction.Write)
        {
            return action;
        }
        // Absent or Granary's own: the user's key goes whole, so nothing of an older one (another verb, DelegateExecute)
        // stays beside what Granary writes.
        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
            // The command first: a key cut off later holds no mark, and is removed below anyway.
            using (var command = key.CreateSubKey(@"shell\open\command", writable: true))
            {
                command.SetValue(null, SignInSchemeRegistration.CommandFor(exePath));
            }
            using (var icon = key.CreateSubKey("DefaultIcon", writable: true))
            {
                icon.SetValue(null, SignInSchemeRegistration.IconFor(exePath));
            }
            key.SetValue(null, "URL:Silo sign-in");
            key.SetValue(SignInSchemeRegistration.UrlProtocolName, "");
            key.SetValue(SignInSchemeRegistration.MarkName, exePath);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            // The key was removed just before, so what is there now is only what this write left: it goes, and the next
            // sign-in finds no registration instead of a half-written one it would have to leave alone.
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
            }
            catch (Exception cleanup) when (cleanup is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                // Nothing more to do: the caller reports the first failure.
            }
            throw;
        }
        return action;
    }

    /// <summary>Takes the user's registration off when it is this install's own; anything else stays. Never throws.</summary>
    public static void Remove(string exePath)
    {
        try
        {
            if (TryRead(Registry.CurrentUser, KeyPath, out var own) && SignInSchemeRegistration.IsThisInstalls(own, exePath))
            {
                Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
            }
        }
        catch (Exception)
        {
            // Nothing to log to: the app's logs are not set up while Velopack uninstalls it.
        }
    }

    // False when the key could not be read; then nothing is judged Granary's.
    private static bool TryRead(RegistryKey root, string path, out RegistryKeySnapshot? snapshot)
    {
        snapshot = null;
        try
        {
            using var key = root.OpenSubKey(path);
            snapshot = key is null ? null : Read(key, ReadDepth);
            return true;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static RegistryKeySnapshot Read(RegistryKey key, int depth)
    {
        var values = key.GetValueNames().Select(name => KeyValuePair.Create(name, key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)));
        var subKeys = new List<KeyValuePair<string, RegistryKeySnapshot>>();
        foreach (string name in key.GetSubKeyNames())
        {
            RegistryKeySnapshot child;
            if (depth <= 0)
            {
                child = RegistryKeySnapshot.Of([], []);
            }
            else
            {
                using var sub = key.OpenSubKey(name);
                child = sub is null ? RegistryKeySnapshot.Of([], []) : Read(sub, depth - 1);
            }
            subKeys.Add(KeyValuePair.Create(name, child));
        }
        return RegistryKeySnapshot.Of(values, subKeys);
    }
}
