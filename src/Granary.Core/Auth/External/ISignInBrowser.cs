namespace Granary.Core.Auth.External;

/// <summary>How opening the browser for a sign-in went.</summary>
public enum SignInBrowserOpening
{
    Opened,

    /// <summary>The browser could not be started.</summary>
    Failed,

    /// <summary>Another program handles the app redirect on this PC; it would never come back to Granary.</summary>
    SchemeTaken,
}

/// <summary>
/// The system browser a provider sign-in runs in, and the way back: the app makes sure Windows hands the app redirect
/// (<see cref="NativeSignIn.CallbackScheme"/>) to this Granary before it opens the browser, and brings its window to the
/// front when the redirect came.
/// </summary>
public interface ISignInBrowser
{
    SignInBrowserOpening Open(Uri url);

    /// <summary>Brings Granary's window to the front: the person just came from the browser.</summary>
    void ReturnToApp();
}

/// <summary>Where no app put in its own browser: nothing opens.</summary>
public sealed class NoSignInBrowser : ISignInBrowser
{
    public SignInBrowserOpening Open(Uri url) => SignInBrowserOpening.Failed;

    public void ReturnToApp()
    {
    }
}
