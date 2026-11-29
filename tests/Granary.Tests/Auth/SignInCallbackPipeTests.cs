using Granary.Core.Auth.External;

namespace Granary.Tests.Auth;

/// <summary>The redirect from the Granary the browser starts to the Granary whose sign-in waits for it.</summary>
public sealed class SignInCallbackPipeTests
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(2);

    private static string Redirect(string state) => $"org.siloserver.silo:/auth/callback?code=c&state={state}&server=s&iss=https%3A%2F%2Fh";

    [Fact]
    public async Task ASecondStart_HandsTheRedirectToTheWaitingFlow()
    {
        string state = NativeSignInPkce.RandomToken();
        using var listener = new SignInCallbackPipe().Listen(state);
        var next = listener.NextAsync(TestContext.Current.CancellationToken);
        bool connected = false;

        bool forwarded = await Task.Run(() => SignInCallbackPipe.TryForward(Redirect(state), Budget, _ => connected = true),
            TestContext.Current.CancellationToken);

        Assert.True(forwarded);
        Assert.True(connected);
        Assert.Equal(Redirect(state), await next.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ARedirectNoFlowWaitsFor_IsDropped()
    {
        Assert.False(SignInCallbackPipe.TryForward(Redirect(NativeSignInPkce.RandomToken()), TimeSpan.FromMilliseconds(200)));
    }

    [Theory]
    [InlineData("--play")]
    [InlineData("C:\\movie.mkv")]
    [InlineData("org.siloserver.silo:/auth/callback?code=c")]
    [InlineData("https://silo.example/auth/callback?state=s")]
    public void AnythingButARedirectWithAState_IsNotForwarded(string argument)
    {
        Assert.False(SignInCallbackPipe.TryForward(argument, TimeSpan.FromMilliseconds(200)));
    }

    [Fact]
    public void ThePipe_IsTheFlowsOwn_AndDoesNotNameTheState()
    {
        string state = NativeSignInPkce.RandomToken();

        Assert.NotEqual(SignInCallbackPipe.PipeName(state), SignInCallbackPipe.PipeName(NativeSignInPkce.RandomToken()));
        Assert.DoesNotContain(state, SignInCallbackPipe.PipeName(state), StringComparison.Ordinal);
    }

    [Fact]
    public void ASecondListenerForTheSameFlow_CannotTakeThePipe()
    {
        string state = NativeSignInPkce.RandomToken();
        using var first = new SignInCallbackPipe().Listen(state);

        var refused = Assert.ThrowsAny<Exception>(() => new SignInCallbackPipe().Listen(state));
        Assert.True(refused is IOException or UnauthorizedAccessException, refused.GetType().Name);
    }
}
