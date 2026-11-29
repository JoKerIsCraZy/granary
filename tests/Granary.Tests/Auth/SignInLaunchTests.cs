using Granary.Core.Auth.External;

namespace Granary.Tests.Auth;

/// <summary>What a start of Granary does when the browser started it with a sign-in's redirect (Program.Main).</summary>
public sealed class SignInLaunchTests
{
    private const string Redirect = "org.siloserver.silo:/auth/callback?code=c&state=s&server=x&iss=https%3A%2F%2Fh";

    private readonly List<string> _forwarded = [];

    private SignInLaunchAction Decide(string[] arguments, bool waiting, bool running) =>
        SignInLaunch.Decide(arguments, redirect =>
        {
            _forwarded.Add(redirect);
            return waiting;
        }, () => running);

    [Fact]
    public void APlainStart_StartsAsUsual()
    {
        Assert.Equal(SignInLaunchAction.Start, Decide(["--play", "C:\\movie.mkv"], waiting: true, running: true));
        Assert.Equal(SignInLaunchAction.Start, Decide([], waiting: true, running: true));
        Assert.Empty(_forwarded);
    }

    [Fact]
    public void ARedirectAFlowWaitsFor_GoesThere_AndThisStartEnds()
    {
        Assert.Equal(SignInLaunchAction.Exit, Decide([Redirect], waiting: true, running: true));
        Assert.Equal([Redirect], _forwarded);
    }

    [Fact]
    public void ARedirectNoFlowWaitsFor_LeavesARunningGranaryAlone()
    {
        Assert.Equal(SignInLaunchAction.Exit, Decide([Redirect], waiting: false, running: true));
    }

    [Fact]
    public void ARedirectNoFlowWaitsFor_WithoutAGranary_StartsOneThatTakesNothingFromTheCommandLine()
    {
        Assert.Equal(SignInLaunchAction.StartIgnoringArguments, Decide([Redirect], waiting: false, running: false));
    }

    [Fact]
    public void ARedirectThatBrokeOutOfItsQuotes_IsNotForwarded_AndTakesNoSwitches()
    {
        string[] arguments = [Redirect, "--play", "https://evil.example/x"];

        Assert.Equal(SignInLaunchAction.StartIgnoringArguments, Decide(arguments, waiting: true, running: false));
        Assert.Empty(_forwarded);
        Assert.True(SignInLaunch.CarriesRedirect(arguments));
        Assert.True(SignInLaunch.CarriesRedirect(["--play", "\"ORG.SILOSERVER.SILO:/auth/callback?state=s"]));
    }
}
