using System.Threading.Channels;
using Granary.Core.Auth.External;

namespace Granary.Tests.Fakes;

/// <summary>A browser that records what it opened; <see cref="Answer"/> says how opening goes.</summary>
internal sealed class FakeSignInBrowser : ISignInBrowser
{
    private readonly TaskCompletionSource<Uri> _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public SignInBrowserOpening Answer { get; set; } = SignInBrowserOpening.Opened;

    public List<Uri> Opened { get; } = [];

    public int Returns { get; private set; }

    /// <summary>The first address opened.</summary>
    public Task<Uri> FirstOpened => _opened.Task;

    /// <summary>The <c>app_state</c> of the first address opened.</summary>
    public async Task<string> StateAsync()
    {
        var url = await FirstOpened.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        return url.Query.TrimStart('?').Split('&').Single(p => p.StartsWith("app_state=", StringComparison.Ordinal))["app_state=".Length..];
    }

    public SignInBrowserOpening Open(Uri url)
    {
        Opened.Add(url);
        _opened.TrySetResult(url);
        return Answer;
    }

    public void ReturnToApp() => Returns++;
}

/// <summary>Redirects the test hands in with <see cref="Deliver"/>, as the pipe would bring them.</summary>
internal sealed class FakeSignInCallbacks : ISignInCallbacks
{
    private readonly Channel<string> _redirects = Channel.CreateUnbounded<string>();

    public List<string> Listened { get; } = [];

    public bool Disposed { get; private set; }

    public void Deliver(string redirect) => _redirects.Writer.TryWrite(redirect);

    public ISignInCallbackListener Listen(string appState)
    {
        Listened.Add(appState);
        return new Listener(this);
    }

    private sealed class Listener(FakeSignInCallbacks owner) : ISignInCallbackListener
    {
        public async Task<string> NextAsync(CancellationToken cancellationToken) => await owner._redirects.Reader.ReadAsync(cancellationToken);

        public void Dispose() => owner.Disposed = true;
    }
}
