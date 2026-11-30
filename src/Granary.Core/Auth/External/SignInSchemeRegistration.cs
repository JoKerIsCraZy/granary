namespace Granary.Core.Auth.External;

/// <summary>What to do with the registration of the app redirect's scheme for the current user.</summary>
public enum SignInSchemeAction
{
    /// <summary>It is exactly what this Granary writes.</summary>
    Keep,

    /// <summary>Write it for this Granary: there is none, or it is Granary's own (this install's or another's).</summary>
    Write,

    /// <summary>Anything else, or it could not be read: it is left alone, and no provider sign-in starts.</summary>
    LeaveTaken,
}

/// <summary>
/// A registry key as read: its values by name (the default value under the empty name) and its subkeys. Names compare
/// without regard to case, as Windows' do.
/// </summary>
public sealed record RegistryKeySnapshot(IReadOnlyDictionary<string, object?> Values, IReadOnlyDictionary<string, RegistryKeySnapshot> SubKeys)
{
    public static RegistryKeySnapshot Of(IEnumerable<KeyValuePair<string, object?>> values, IEnumerable<KeyValuePair<string, RegistryKeySnapshot>> subKeys) =>
        new(new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, RegistryKeySnapshot>(subKeys, StringComparer.OrdinalIgnoreCase));
}

/// <summary>
/// The rule for Silo's app redirect scheme (docs/architecture.md, "Signing in with a provider"), judged on the registration
/// Windows uses (<c>HKEY_CLASSES_ROOT</c>: the user's over the machine's). Granary writes it, for the current user only and
/// only when a provider sign-in starts, in two cases: there is no registration of the scheme at all, or the one there is
/// Granary's own. Granary's own means the key holds exactly what Granary writes and nothing more (no <c>DelegateExecute</c>,
/// no <c>ddeexec</c>, no other verb, no default verb) and the mark beside it (<see cref="MarkName"/>) names the very program
/// its command starts; another Granary install's own counts too, so of several installs the last to start a sign-in holds
/// it. Anything else is another program's and is left alone: nothing on disk is probed to guess whether that program is
/// still there.
/// </summary>
public static class SignInSchemeRegistration
{
    /// <summary>The value Granary writes beside its registration: the exe it wrote the command for.</summary>
    public const string MarkName = "GranaryProgram";

    public const string UrlProtocolName = "URL Protocol";

    /// <summary>The command that opens the redirect with <paramref name="exePath"/>.</summary>
    public static string CommandFor(string exePath) => $"\"{exePath}\" \"%1\"";

    /// <summary>The icon Granary registers with it.</summary>
    public static string IconFor(string exePath) => $"\"{exePath}\",0";

    /// <param name="key">The scheme's key as Windows uses it; null when there is none.</param>
    /// <param name="readable">False when it could not be read; nothing is written then.</param>
    /// <param name="exePath">This Granary's executable.</param>
    public static SignInSchemeAction Decide(RegistryKeySnapshot? key, bool readable, string exePath)
    {
        ArgumentNullException.ThrowIfNull(exePath);
        if (!readable)
        {
            return SignInSchemeAction.LeaveTaken;
        }
        if (key is null)
        {
            return SignInSchemeAction.Write;
        }
        if (GranaryProgramOf(key) is not { } program)
        {
            return SignInSchemeAction.LeaveTaken;
        }
        // Exactly this install's, URL Protocol included: without it Windows does not treat the key as a scheme at all.
        bool exactlyThis = string.Equals(program, exePath, StringComparison.OrdinalIgnoreCase)
            && key.Values.TryGetValue(UrlProtocolName, out object? urlProtocol) && urlProtocol is ""
            && string.Equals(CommandOf(key), CommandFor(exePath), StringComparison.OrdinalIgnoreCase)
            && string.Equals(key.SubKeys.GetValueOrDefault("DefaultIcon")?.Values.GetValueOrDefault("") as string, IconFor(exePath),
                StringComparison.OrdinalIgnoreCase);
        return exactlyThis ? SignInSchemeAction.Keep : SignInSchemeAction.Write;
    }

    /// <summary>Whether <paramref name="key"/> is this install's own registration: only then does uninstalling remove it.</summary>
    public static bool IsThisInstalls(RegistryKeySnapshot? key, string exePath) =>
        key is not null && GranaryProgramOf(key) is { } program && string.Equals(program, exePath, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The exe a registration of Granary's own opens; null when the key holds anything Granary does not write, its command
    /// cannot be read for certain, or its mark does not name the program its command starts.
    /// </summary>
    public static string? GranaryProgramOf(RegistryKeySnapshot key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Only(key.Values, "", UrlProtocolName, MarkName) || !Only(key.SubKeys, "DefaultIcon", "shell")
            || key.Values.GetValueOrDefault(MarkName) is not string { Length: > 0 } mark)
        {
            return null;
        }
        if (key.SubKeys.GetValueOrDefault("DefaultIcon") is { } icon && (!Only(icon.Values, "") || icon.SubKeys.Count > 0))
        {
            return null;
        }
        // shell with open only and no default verb; open with command only; command with its default value only.
        if (key.SubKeys.GetValueOrDefault("shell") is not { } shell || shell.Values.Count > 0 || !Exactly(shell.SubKeys, "open")
            || shell.SubKeys["open"] is not { } open || open.Values.Count > 0 || !Exactly(open.SubKeys, "command")
            || open.SubKeys["command"] is not { } command || !Exactly(command.Values, "") || command.SubKeys.Count > 0
            || command.Values[""] is not string text || ProgramOf(text) is not { } program)
        {
            return null;
        }
        return string.Equals(program, mark, StringComparison.OrdinalIgnoreCase) ? program : null;
    }

    /// <summary>
    /// The program a <c>shell\open\command</c> starts, when that is certain: the quoted first part, or an unquoted command that
    /// is one path. Null when the path holds whitespace (unquoted) or characters a path cannot have.
    /// </summary>
    public static string? ProgramOf(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        string value = command.Trim();
        string program;
        if (value.StartsWith('"'))
        {
            int end = value.IndexOf('"', 1);
            if (end <= 1)
            {
                return null;
            }
            program = value[1..end];
        }
        else
        {
            if (value.Any(char.IsWhiteSpace))
            {
                return null;
            }
            program = value;
        }
        return program.Length == 0 || program.IndexOfAny(['"', '<', '>', '|', '?', '*', '\t', '\r', '\n']) >= 0
            || program.Any(char.IsControl) || program.IndexOfAny(Path.GetInvalidPathChars()) >= 0
            ? null
            : program;
    }

    private static string? CommandOf(RegistryKeySnapshot key) =>
        key.SubKeys.GetValueOrDefault("shell")?.SubKeys.GetValueOrDefault("open")?.SubKeys.GetValueOrDefault("command")?.Values.GetValueOrDefault("") as string;

    private static bool Only<T>(IReadOnlyDictionary<string, T> entries, params string[] allowed) =>
        entries.Keys.All(name => allowed.Contains(name, StringComparer.OrdinalIgnoreCase));

    private static bool Exactly<T>(IReadOnlyDictionary<string, T> entries, string name) =>
        entries.Count == 1 && entries.ContainsKey(name);
}
