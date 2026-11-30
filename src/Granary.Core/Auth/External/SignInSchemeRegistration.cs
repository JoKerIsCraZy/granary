namespace Granary.Core.Auth.External;

/// <summary>What to do with the registration of the app redirect's scheme for the current user.</summary>
public enum SignInSchemeAction
{
    /// <summary>It already points at this Granary.</summary>
    Keep,

    /// <summary>Write it for this Granary: there is none, another Granary wrote it, or its program is certainly gone.</summary>
    Write,

    /// <summary>Another program holds it, or which program it starts cannot be told for certain; it is left alone.</summary>
    LeaveTaken,
}

/// <summary>
/// The rule for Silo's app redirect scheme (docs/architecture.md, "Signing in with a provider"), judged on the registration
/// Windows uses (the user's, else the machine's). Granary writes it, for the current user only, when a provider sign-in
/// starts, never at a plain start, so a second build (a worktree, a debug run) takes it over only when someone signs in with
/// it. A registration counts as Granary's only by the mark Granary writes beside it (<see cref="MarkName"/>), never by a
/// program's file name; of several Granary installs, the last one to start a sign-in holds it. Another program's is never
/// replaced, unless the program it starts, read by Windows' rules, is certainly gone.
/// </summary>
public static class SignInSchemeRegistration
{
    /// <summary>The value Granary writes beside its registration, naming the exe it wrote it for.</summary>
    public const string MarkName = "GranaryProgram";

    /// <summary>The command that opens the redirect with <paramref name="exePath"/>.</summary>
    public static string CommandFor(string exePath) => $"\"{exePath}\" \"%1\"";

    /// <param name="command">The registered <c>shell\open\command</c>, or null when there is none.</param>
    /// <param name="writtenByGranary">Whether the registration carries Granary's mark.</param>
    /// <param name="exePath">This Granary's executable.</param>
    /// <param name="fileExists">Whether a file exists, given its full path.</param>
    public static SignInSchemeAction Decide(string? command, bool writtenByGranary, string exePath, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(exePath);
        ArgumentNullException.ThrowIfNull(fileExists);
        if (string.IsNullOrWhiteSpace(command))
        {
            return SignInSchemeAction.Write;
        }
        if (string.Equals(command.Trim(), CommandFor(exePath), StringComparison.OrdinalIgnoreCase))
        {
            return writtenByGranary ? SignInSchemeAction.Keep : SignInSchemeAction.Write;
        }
        if (writtenByGranary)
        {
            return SignInSchemeAction.Write;
        }
        return ProgramOf(command) is { } program && !fileExists(program) ? SignInSchemeAction.Write : SignInSchemeAction.LeaveTaken;
    }

    /// <summary>Whether <paramref name="command"/> opens the redirect with <paramref name="exePath"/>: only then does uninstalling remove it.</summary>
    public static bool IsFor(string? command, string exePath) =>
        command is not null && ProgramOf(command) is { } program && string.Equals(program, exePath, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The program a <c>shell\open\command</c> starts, when that is certain: the quoted first part, or an unquoted command
    /// without a space. Null for an unquoted path with spaces, which Windows reads by trying ever longer parts of it.
    /// </summary>
    public static string? ProgramOf(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        string value = command.Trim();
        if (value.StartsWith('"'))
        {
            int end = value.IndexOf('"', 1);
            return end > 1 ? value[1..end] : null;
        }
        return value.Length > 0 && !value.Contains(' ', StringComparison.Ordinal) ? value : null;
    }
}
