namespace Granary.Core.Auth.External;

/// <summary>What to do with the registration of the app redirect's scheme for the current user.</summary>
public enum SignInSchemeAction
{
    /// <summary>It already points at this Granary.</summary>
    Keep,

    /// <summary>Write it for this Granary: there is none, it is Granary's from another place, or its program is gone.</summary>
    Write,

    /// <summary>Another program that still exists holds it; it is left alone.</summary>
    LeaveTaken,
}

/// <summary>
/// The rule for <c>HKCU\Software\Classes\org.siloserver.silo</c> (docs/architecture.md, "Signing in with a provider"). Granary
/// writes it when a provider sign-in starts, never at a plain start, so a second build (a worktree, a debug run) only takes it
/// over when someone signs in with it. A registration of another program is never overwritten; one of a Granary elsewhere
/// (an older install, a moved copy) or of a program that is gone is.
/// </summary>
public static class SignInSchemeRegistration
{
    public const string ProgramFileName = "Granary.exe";

    /// <summary>The command that opens the redirect with <paramref name="exePath"/>.</summary>
    public static string CommandFor(string exePath) => $"\"{exePath}\" \"%1\"";

    /// <param name="command">The registered <c>shell\open\command</c>, or null when there is none.</param>
    /// <param name="exePath">This Granary's executable.</param>
    /// <param name="fileExists">Whether a file exists, given its full path.</param>
    public static SignInSchemeAction Decide(string? command, string exePath, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(exePath);
        ArgumentNullException.ThrowIfNull(fileExists);
        if (string.IsNullOrWhiteSpace(command) || ProgramOf(command) is not { } program)
        {
            return SignInSchemeAction.Write;
        }
        if (string.Equals(command.Trim(), CommandFor(exePath), StringComparison.OrdinalIgnoreCase))
        {
            return SignInSchemeAction.Keep;
        }
        if (string.Equals(Path.GetFileName(program), ProgramFileName, StringComparison.OrdinalIgnoreCase) || !fileExists(program))
        {
            return SignInSchemeAction.Write;
        }
        return SignInSchemeAction.LeaveTaken;
    }

    /// <summary>Whether <paramref name="command"/> opens the redirect with <paramref name="exePath"/>: only then does uninstalling remove it.</summary>
    public static bool IsFor(string? command, string exePath) =>
        command is not null && ProgramOf(command) is { } program && string.Equals(program, exePath, StringComparison.OrdinalIgnoreCase);

    /// <summary>The program a <c>shell\open\command</c> starts: the quoted first part, else up to the first space.</summary>
    public static string? ProgramOf(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        string value = command.Trim();
        if (value.StartsWith('"'))
        {
            int end = value.IndexOf('"', 1);
            return end > 1 ? value[1..end] : null;
        }
        int space = value.IndexOf(' ', StringComparison.Ordinal);
        string program = space < 0 ? value : value[..space];
        return program.Length > 0 ? program : null;
    }
}
