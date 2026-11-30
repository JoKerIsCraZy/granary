namespace Granary.Core.Auth.External;

/// <summary>What a start of Granary does with its command line.</summary>
public enum SignInLaunchAction
{
    /// <summary>No redirect: Granary starts as usual, its developer switches included.</summary>
    Start,

    /// <summary>The start carries a sign-in's redirect: it is handed on, if a flow waits for it, and this start ends.</summary>
    Exit,
}

/// <summary>
/// The rule <c>Program.Main</c> follows before anything else, Velopack's hooks included. The browser starts Granary with
/// <c>"%1"</c> replaced by an address a web page chose, and any page can open one, so a start that carries Silo's app redirect
/// anywhere on its command line never opens a window: it goes to the flow that waits for it, or nowhere.
/// </summary>
public static class SignInLaunch
{
    /// <summary>Whether any argument is Silo's app redirect, however it was split.</summary>
    public static bool CarriesRedirect(IEnumerable<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments.Any(a => a.TrimStart('"', ' ').StartsWith(NativeSignIn.CallbackScheme + ":", StringComparison.OrdinalIgnoreCase));
    }

    /// <param name="arguments">The start's arguments, without the program.</param>
    /// <param name="forward">Hands a redirect to the waiting flow; true when one took it.</param>
    public static SignInLaunchAction Decide(IReadOnlyList<string> arguments, Func<string, bool> forward)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(forward);
        if (!CarriesRedirect(arguments))
        {
            return SignInLaunchAction.Start;
        }
        // A redirect split over several arguments broke out of its quotes: it goes nowhere.
        if (arguments.Count == 1)
        {
            forward(arguments[0]);
        }
        return SignInLaunchAction.Exit;
    }
}
