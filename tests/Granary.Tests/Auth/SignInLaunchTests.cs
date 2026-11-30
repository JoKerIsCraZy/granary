using Granary.Core.Auth.External;

namespace Granary.Tests.Auth;

/// <summary>What a start of Granary does when its command line carries a sign-in's redirect (Program.Main).</summary>
public sealed class SignInLaunchTests
{
    private const string Redirect = "org.siloserver.silo:/auth/callback?code=c&state=s&server=x&iss=https%3A%2F%2Fh";

    private readonly List<string> _forwarded = [];

    private SignInLaunchAction Decide(string[] arguments, bool waiting) =>
        SignInLaunch.Decide(arguments, redirect =>
        {
            _forwarded.Add(redirect);
            return waiting;
        });

    [Fact]
    public void APlainStart_StartsAsUsual()
    {
        Assert.Equal(SignInLaunchAction.Start, Decide(["--play", "movie.mkv"], waiting: true));
        Assert.Equal(SignInLaunchAction.Start, Decide([], waiting: true));
        Assert.Empty(_forwarded);
    }

    [Fact]
    public void ARedirectAFlowWaitsFor_GoesThere_AndThisStartEnds()
    {
        Assert.Equal(SignInLaunchAction.Exit, Decide([Redirect], waiting: true));
        Assert.Equal([Redirect], _forwarded);
    }

    [Fact]
    public void ARedirectNoFlowWaitsFor_OpensNoWindow()
    {
        Assert.Equal(SignInLaunchAction.Exit, Decide([Redirect], waiting: false));
    }

    [Fact]
    public void ARedirectThatBrokeOutOfItsQuotes_GoesNowhere_AndStartsNothing()
    {
        string[] arguments = [Redirect, "--play", "https://evil.example/x"];

        Assert.Equal(SignInLaunchAction.Exit, Decide(arguments, waiting: true));
        Assert.Empty(_forwarded);
        Assert.True(SignInLaunch.CarriesRedirect(["--play", "\"ORG.SILOSERVER.SILO:/auth/callback?state=s"]));
    }
}
