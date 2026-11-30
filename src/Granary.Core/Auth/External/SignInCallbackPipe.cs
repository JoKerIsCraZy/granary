using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Granary.Core.Auth.External;

/// <summary>Waits for the app redirects of one browser sign-in.</summary>
public interface ISignInCallbacks
{
    /// <summary>Starts waiting for the redirects that carry <paramref name="appState"/>, until the listener is disposed.</summary>
    ISignInCallbackListener Listen(string appState);
}

public interface ISignInCallbackListener : IDisposable
{
    /// <summary>The next redirect that arrived, as the browser passed it. Nothing in it is checked yet.</summary>
    Task<string> NextAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The app redirect from the browser to the Granary that started the sign-in. The browser starts Granary again with the
/// redirect as its argument (<c>Program.Main</c>); that start hands it on through a named pipe and ends. Granary runs no
/// single instance, so the pipe is the flow's own: its name comes from a hash of the flow's <c>app_state</c>, it exists only
/// while that flow waits, it takes the current user's connections only, and it asks to be the first instance of the name:
/// if another process created the name before, the listener fails and the sign-in does not start, rather than sharing it. A
/// redirect that reaches no waiting flow is dropped. Even a redirect read by the wrong process is worth nothing without the
/// PKCE verifier, which stays in the waiting flow's memory until the code's redemption sends it to the saved address.
/// </summary>
public sealed class SignInCallbackPipe : ISignInCallbacks
{
    /// <summary>The longest redirect taken; a real one is a few hundred characters.</summary>
    internal const int MaxLength = 8 * 1024;

    private static readonly TimeSpan ReadBudget = TimeSpan.FromSeconds(5);

    /// <summary>The pipe a flow with <paramref name="appState"/> waits on. The state itself is not in the name, which any program can list.</summary>
    public static string PipeName(string appState)
    {
        ArgumentNullException.ThrowIfNull(appState);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(NativeSignIn.CallbackScheme + ":" + appState));
        return "Granary.SignIn." + Convert.ToHexString(hash, 0, 16);
    }

    public ISignInCallbackListener Listen(string appState) => new Listener(PipeName(appState));

    /// <summary>
    /// Hands <paramref name="redirect"/> to the Granary whose flow waits for it. False when it is not the app redirect or no
    /// flow waits for its state within <paramref name="timeout"/>. <paramref name="connected"/> runs with the pipe once
    /// connected, before anything is sent: the app lets the receiving process take the foreground from there.
    /// </summary>
    public static bool TryForward(string redirect, TimeSpan timeout, Action<SafePipeHandle>? connected = null)
    {
        if (NativeSignInCallback.StateOf(redirect) is not { } state)
        {
            return false;
        }
        byte[] bytes = Encoding.UTF8.GetBytes(redirect.Trim());
        if (bytes.Length > MaxLength)
        {
            return false;
        }
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName(state), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect((int)timeout.TotalMilliseconds);
            connected?.Invoke(client.SafePipeHandle);
            client.Write(bytes);
            client.Flush();
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed class Listener(string name) : ISignInCallbackListener
    {
        private readonly NamedPipeServerStream _server = new(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);

        public async Task<string> NextAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                await _server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (await ReadAsync(cancellationToken).ConfigureAwait(false) is { } redirect)
                    {
                        return redirect;
                    }
                }
                finally
                {
                    if (_server.IsConnected)
                    {
                        _server.Disconnect();
                    }
                }
            }
        }

        // A writer gets a moment and a few kilobytes; one that holds the pipe or sends more is let go.
        private async Task<string?> ReadAsync(CancellationToken cancellationToken)
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(ReadBudget);
            var buffer = new byte[MaxLength + 1];
            int length = 0;
            try
            {
                int read;
                while (length <= MaxLength && (read = await _server.ReadAsync(buffer.AsMemory(length), budget.Token).ConfigureAwait(false)) > 0)
                {
                    length += read;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
            return length is 0 or > MaxLength ? null : Encoding.UTF8.GetString(buffer, 0, length);
        }

        public void Dispose() => _server.Dispose();
    }
}
