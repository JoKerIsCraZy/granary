namespace Granary.Core.Auth.External;

/// <summary>What a start of Granary does with its command line when the browser started it with a sign-in's redirect.</summary>
public enum SignInLaunchAction
{
    /// <summary>No redirect: Granary starts as usual, its developer switches included.</summary>
    Start,

    /// <summary>The redirect went to the Granary that waits for it, or another Granary runs already: this start ends.</summary>
    Exit,

    /// <summary>No Granary runs: it starts with its command line ignored, developer switches included.</summary>
    StartIgnoringArguments,
}

/// <summary>
/// The rule <c>Program.Main</c> follows. The browser starts Granary with <c>"%1"</c> replaced by an address a web page chose,
/// so a start that carries Silo's app redirect anywhere on its command line takes nothing else from it. A redirect no flow
/// waits for is dropped: a running Granary is left as it is, and without one Granary simply starts.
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
    /// <param name="anotherInstanceRuns">Whether another Granary of this user runs.</param>
    public static SignInLaunchAction Decide(IReadOnlyList<string> arguments, Func<string, bool> forward, Func<bool> anotherInstanceRuns)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(forward);
        ArgumentNullException.ThrowIfNull(anotherInstanceRuns);
        if (!CarriesRedirect(arguments))
        {
            return SignInLaunchAction.Start;
        }
        if (arguments.Count == 1 && forward(arguments[0]))
        {
            return SignInLaunchAction.Exit;
        }
        return anotherInstanceRuns() ? SignInLaunchAction.Exit : SignInLaunchAction.StartIgnoringArguments;
    }
}
