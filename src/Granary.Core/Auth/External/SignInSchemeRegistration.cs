namespace Granary.Core.Auth.External;

/// <summary>What to do with the registration of the app redirect's scheme for the current user.</summary>
public enum SignInSchemeAction
{
    /// <summary>It already points at this Granary.</summary>
    Keep,

    /// <summary>Write it for this Granary: there is none, Granary wrote it for another exe, or its program is certainly gone.</summary>
    Write,

    /// <summary>Another program holds it, or whose it is cannot be told for certain; it is left alone.</summary>
    LeaveTaken,
}

/// <summary>
/// The file system as the scheme rule looks at it, so the rule can be tested without one. <see cref="System"/> is the real one.
/// </summary>
/// <param name="Expand">Expands environment variables, as Windows does for a command written with them.</param>
/// <param name="DriveReady">Whether the drive of a root (<c>C:\</c>) is there and ready.</param>
/// <param name="DirectoryReadable">Whether a directory exists and its entries can be listed.</param>
/// <param name="FileExists">Whether a file exists.</param>
public sealed record ProgramProbe(
    Func<string, string> Expand,
    Func<string, bool> DriveReady,
    Func<string, bool> DirectoryReadable,
    Func<string, bool> FileExists)
{
    public static ProgramProbe System { get; } = new(Environment.ExpandEnvironmentVariables, IsDriveReady, IsDirectoryReadable, File.Exists);

    private static bool IsDriveReady(string root)
    {
        try
        {
            return new DriveInfo(root).IsReady;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsDirectoryReadable(string directory)
    {
        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(directory).GetEnumerator();
            entries.MoveNext();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or global::System.Security.SecurityException)
        {
            return false;
        }
    }
}

/// <summary>
/// The rule for Silo's app redirect scheme (docs/architecture.md, "Signing in with a provider"), judged on the registration
/// Windows uses (the user's, else the machine's). Granary writes it, for the current user only, when a provider sign-in
/// starts, never at a plain start, so a second build (a worktree, a debug run) takes it over only when someone signs in with
/// it. A registration counts as Granary's only while the mark Granary writes beside it (<see cref="MarkName"/>, the exe it
/// wrote the command for) names the very program the command starts: a command another program rewrote under a stale mark is
/// that program's. Another program's is never replaced, unless the program is certainly gone (<see cref="IsCertainlyGone"/>).
/// Of several Granary installs, the last one to start a sign-in holds it.
/// </summary>
public static class SignInSchemeRegistration
{
    /// <summary>The value Granary writes beside its registration: the exe it wrote the command for.</summary>
    public const string MarkName = "GranaryProgram";

    /// <summary>The command that opens the redirect with <paramref name="exePath"/>.</summary>
    public static string CommandFor(string exePath) => $"\"{exePath}\" \"%1\"";

    /// <param name="command">The registered <c>shell\open\command</c>, or null when there is none.</param>
    /// <param name="mark">The <see cref="MarkName"/> value beside it, or null.</param>
    /// <param name="exePath">This Granary's executable.</param>
    /// <param name="probe">The file system, for whether the registered program is certainly gone.</param>
    public static SignInSchemeAction Decide(string? command, string? mark, string exePath, ProgramProbe probe)
    {
        ArgumentNullException.ThrowIfNull(exePath);
        ArgumentNullException.ThrowIfNull(probe);
        if (string.IsNullOrWhiteSpace(command))
        {
            return SignInSchemeAction.Write;
        }
        if (string.Equals(command.Trim(), CommandFor(exePath), StringComparison.OrdinalIgnoreCase))
        {
            // This Granary's command; written again when its mark is missing or names another exe.
            return string.Equals(mark, exePath, StringComparison.OrdinalIgnoreCase) ? SignInSchemeAction.Keep : SignInSchemeAction.Write;
        }
        string? program = ProgramOf(command);
        if (program is null)
        {
            return SignInSchemeAction.LeaveTaken;
        }
        if (!string.IsNullOrEmpty(mark) && string.Equals(mark, program, StringComparison.OrdinalIgnoreCase))
        {
            return SignInSchemeAction.Write;
        }
        return IsCertainlyGone(program, probe) ? SignInSchemeAction.Write : SignInSchemeAction.LeaveTaken;
    }

    /// <summary>
    /// Whether <paramref name="program"/> certainly no longer exists: once its environment variables are expanded, a fully
    /// qualified local path (no <c>%</c> left, not a network path) on a ready drive, in a directory that exists and can be read,
    /// where the file is not. A bare name Windows finds through App Paths or PATH, a share, a drive that is not ready or a
    /// directory that cannot be read is never "gone".
    /// </summary>
    public static bool IsCertainlyGone(string program, ProgramProbe probe)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(probe);
        string path = probe.Expand(program);
        if (path.Contains('%', StringComparison.Ordinal) || !Path.IsPathFullyQualified(path)
            || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }
        string? root = Path.GetPathRoot(path);
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(directory) || !probe.DriveReady(root) || !probe.DirectoryReadable(directory))
        {
            return false;
        }
        return !probe.FileExists(path);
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
