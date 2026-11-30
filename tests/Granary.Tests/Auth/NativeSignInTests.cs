using System.Text.RegularExpressions;
using Granary.Core.Api.Auth;
using Granary.Core.Auth.External;

namespace Granary.Tests.Auth;

/// <summary>
/// The native handshake's pieces, with the vectors of Silo's Android app (<c>NativeSignInTest.kt</c>): PKCE, the start on the
/// saved base, origins as a browser sends them, and the app redirect.
/// </summary>
public sealed partial class NativeSignInTests
{
    private const string Rfc7636Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Rfc7636Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    [GeneratedRegex("^[A-Za-z0-9._~-]+$")]
    private static partial Regex Unreserved();

    [Fact]
    public void TheChallenge_IsRfc7636S256()
    {
        // RFC 7636, Appendix B.
        Assert.Equal(Rfc7636Challenge, NativeSignInPkce.Challenge(Rfc7636Verifier));
    }

    [Fact]
    public void VerifiersAndStates_AreFreshUnreservedTokens()
    {
        var tokens = Enumerable.Range(0, 20).Select(_ => NativeSignInPkce.RandomToken()).ToList();

        Assert.All(tokens, t => Assert.Equal(43, t.Length));
        Assert.All(tokens, t => Assert.Matches(Unreserved(), t));
        Assert.Equal(tokens.Count, tokens.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void TheStart_GoesUnderTheSavedBase_WithTheChallengeAndTheState()
    {
        var target = NativeSignIn.StartTarget("/api/v2/auth/oauth/5/native/start", new Uri("https://silo.example.test/"))!;

        var start = NativeSignIn.StartUri(target, Rfc7636Challenge, "abc")!;

        Assert.Equal("https://silo.example.test/api/v2/auth/oauth/5/native/start"
            + "?code_challenge=" + Rfc7636Challenge + "&code_challenge_method=S256&app_state=abc", start.AbsoluteUri);
        Assert.Equal("https://silo.example.test", target.Issuer);
        Assert.DoesNotContain(Rfc7636Verifier, start.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStart_KeepsTheSavedPrefixAndTheServersQuery_AndDropsAnotherPrefix()
    {
        var target = NativeSignIn.StartTarget("/elsewhere/api/v2/auth/oauth/5/native/start?x=1&app_state=theirs", new Uri("https://h.example/silo"))!;

        var start = NativeSignIn.StartUri(target, "c", "s")!;

        Assert.Equal("https://h.example/silo/api/v2/auth/oauth/5/native/start?x=1&code_challenge=c&code_challenge_method=S256&app_state=s",
            start.AbsoluteUri);
    }

    [Theory]
    [InlineData("//evil.example.test/api/v2/auth/oauth/5/native/start")]
    [InlineData("/\\evil.example.test/api/v2/auth/oauth/5/native/start")]
    [InlineData("https://evil.example.test/api/v2/auth/oauth/5/native/start")]
    [InlineData("api/v2/auth/oauth/5/native/start")]
    [InlineData("/api/v2/auth/oauth/5/native/start#frag")]
    [InlineData("/api/v2/auth/oauth/5/start")]
    [InlineData("/api/v2/auth/oauth/5/native/start/more")]
    [InlineData("/api/v2/auth/oauth/../native/start")]
    [InlineData("/api/v2/auth/oauth/./native/start")]
    [InlineData("/api/v2/auth/oauth/%2e%2e/native/start")]
    [InlineData("/api/v2/auth/oauth/a%2Fb/native/start")]
    [InlineData("")]
    [InlineData(null)]
    public void TheStart_NeverLeavesTheSavedBase(string? listed)
    {
        Assert.Null(NativeSignIn.StartTarget(listed, new Uri("https://silo.example.test")));
    }

    [Fact]
    public void TheServersQueryMembers_AreWrittenAgainInPlainEscapes()
    {
        var target = NativeSignIn.StartTarget("/api/v2/auth/oauth/5/native/start?x=%zz&y=a+b&flag&z=%E2%82%AC", new Uri("https://h.example"))!;

        var start = NativeSignIn.StartUri(target, "c", "s")!;

        Assert.NotNull(start);
        Assert.Equal("https://h.example/api/v2/auth/oauth/5/native/start?x=%25zz&y=a%20b&flag&z=%E2%82%AC&code_challenge=c&code_challenge_method=S256&app_state=s",
            start.AbsoluteUri);
    }

    [Fact]
    public void TheStart_OnALanAddress_NamesThatOrigin()
    {
        var target = NativeSignIn.StartTarget("/api/v2/auth/oauth/5/native/start", new Uri("http://192.168.1.10:8096"))!;

        Assert.Equal("http://192.168.1.10:8096", target.Issuer);
        Assert.Equal("http://192.168.1.10:8096", NativeSignIn.Origin(target.Start));
    }

    [Theory]
    [InlineData("https://Silo.Example.test:443/api/v2/x?y=1", "https://silo.example.test")]
    [InlineData("http://10.0.0.2:8096/", "http://10.0.0.2:8096")]
    [InlineData("http://silo.lan:80", "http://silo.lan")]
    [InlineData("https://bücher.example/silo", "https://xn--bcher-kva.example")]
    [InlineData("https://BÜCHER.example", "https://xn--bcher-kva.example")]
    [InlineData("http://[fd00:0:0:0:0:0:0:1]:8096", "http://[fd00::1]:8096")]
    [InlineData("http://[FD00:0000::0001]:8096/", "http://[fd00::1]:8096")]
    [InlineData("https://[2001:db8:0:0:1:0:0:1]:443", "https://[2001:db8::1:0:0:1]")]
    [InlineData("http://[2001:db8:0:1:1:1:1:1]", "http://[2001:db8:0:1:1:1:1:1]")]
    [InlineData("http://[0:0:0:0:0:0:0:0]", "http://[::]")]
    [InlineData("http://silo_server:8096/api/v2/auth/oauth/5/native/start", "http://silo_server:8096")]
    public void Origins_AreWrittenAsABrowserSendsTheHost(string url, string origin)
    {
        Assert.Equal(origin, NativeSignIn.Origin(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("silo.example.test")]
    [InlineData("ftp://silo.example.test")]
    [InlineData("https://user@silo.example.test")]
    [InlineData("ws://silo.lan")]
    public void Origins_OfAnythingButHttp_AreNone(string? url)
    {
        Assert.Null(NativeSignIn.Origin(url));
    }

    [Fact]
    public void Origins_TellSchemeAndPortApart()
    {
        Assert.NotEqual(NativeSignIn.Origin("https://silo.example.test"), NativeSignIn.Origin("http://silo.example.test"));
        Assert.NotEqual(NativeSignIn.Origin("https://silo.example.test"), NativeSignIn.Origin("https://silo.example.test:8443"));
    }

    [Theory]
    [InlineData("https://silo.example.test", "https://silo.example.test")]
    [InlineData("https://silo.example.test/", "https://silo.example.test")]
    [InlineData("https://SILO.example.test:443", "https://silo.example.test")]
    [InlineData("https://silo.example.test/silo", null)]
    [InlineData("https://silo.example.test?x=1", null)]
    [InlineData("https://silo.example.test#x", null)]
    [InlineData("https://user@silo.example.test", null)]
    [InlineData("silo.example.test", null)]
    public void TheIssuer_IsABareOrigin(string raw, string? origin)
    {
        Assert.Equal(origin, NativeSignIn.IssuerOrigin(raw));
    }

    [Fact]
    public void TheRedirect_IsReadOnlyAsTheExactAppRedirect()
    {
        var parsed = NativeSignInCallback.Parse("org.siloserver.silo:/auth/callback?code=c%2B1&state=s&server=srv-1&iss=https%3A%2F%2Fsilo.example.test")!;

        Assert.Equal("c+1", parsed.Code);
        Assert.Equal("s", parsed.State);
        Assert.Equal("srv-1", parsed.Server);
        Assert.Equal("https://silo.example.test", parsed.Issuer);
        Assert.Null(parsed.Error);
        Assert.False(parsed.Link);
        Assert.Equal("https://silo.example.test:8443",
            NativeSignInCallback.Parse("org.siloserver.silo:/auth/callback?code=c&iss=https://silo.example.test:8443")!.Issuer);
        Assert.Equal("not_permitted", NativeSignInCallback.Parse("org.siloserver.silo:/auth/callback?error=not_permitted&state=s")!.Error);
        Assert.True(NativeSignInCallback.Parse("org.siloserver.silo:/auth/callback?code=c&link=1")!.Link);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("org.siloserver.silo:/auth/other?code=c")]
    [InlineData("org.siloserver.silo:/auth/callback/extra?code=c")]
    [InlineData("org.siloserver.silo://auth/callback?code=c")]
    [InlineData("org.siloserver.silo://evil.example/auth/callback?code=c")]
    [InlineData("org.siloserver.silo:auth/callback?code=c")]
    [InlineData("org.siloserver.silo:/auth/callback")]
    [InlineData("silo:/auth/callback?code=c")]
    [InlineData("https://silo.example.test/auth/callback?code=c")]
    public void AnythingElse_IsNoRedirect(string? uri)
    {
        Assert.Null(NativeSignInCallback.Parse(uri));
    }

    [Fact]
    public void ARepeatedMember_CountsOnce_TheFirst()
    {
        Assert.Equal("a", NativeSignInCallback.Parse("org.siloserver.silo:/auth/callback?state=a&state=b&code=c")!.State);
    }

    [Fact]
    public void ARedirect_NeverPrintsItsCodeOrState()
    {
        string printed = NativeSignInCallback.Parse("org.siloserver.silo:/auth/callback?code=SECRET&state=STATE&server=x")!.ToString();

        Assert.DoesNotContain("SECRET", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("STATE", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("VERIFIER", new CompleteOAuthLoginRequest("CODE", "VERIFIER").ToString(), StringComparison.Ordinal);
    }
}
