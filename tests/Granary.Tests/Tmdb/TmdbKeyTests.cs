using Granary.Core.Tmdb;
using Granary.Tests.Fakes;

namespace Granary.Tests.Tmdb;

/// <summary>The user's own TMDB token: only in the secret store, only in a token's form.</summary>
public sealed class TmdbKeyTests
{
    private readonly InMemorySecretStore _secrets = new();
    private readonly LogSink _logs = new();

    private TmdbKey Create() => new(_secrets, _logs.For<TmdbKey>());

    [Fact]
    public async Task WithoutAToken_ThereIsNone()
    {
        Assert.Null(await Create().GetAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ASavedToken_LivesInTheSecretStore_AndIsReadFromItOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        await Create().SetAsync(TmdbFixtures.Token, ct);
        Assert.Equal(TmdbFixtures.Token, _secrets.Values[TmdbKey.SecretName]);

        // Another run of the app.
        var key = Create();
        Assert.Equal(TmdbFixtures.Token, await key.GetAsync(ct));
        _secrets.Values.Clear();
        Assert.Equal(TmdbFixtures.Token, await key.GetAsync(ct));
    }

    [Fact]
    public async Task ARemovedToken_IsGoneFromTheStoreAndFromMemory()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = Create();
        await key.SetAsync(TmdbFixtures.Token, ct);

        await key.RemoveAsync(ct);

        Assert.Null(await key.GetAsync(ct));
        Assert.Empty(_secrets.Values);
    }

    [Theory]
    [InlineData("")]
    [InlineData("one.two")]
    [InlineData("one.two.three.four")]
    [InlineData("one.two.th ree")]
    [InlineData("one.two.three\n")]
    [InlineData("one.two.three\r\nX-Other: 1")]
    [InlineData("one..three")]
    [InlineData("Bearer one.two.three")]
    public async Task WhatIsNoToken_IsNotSaved(string value)
    {
        Assert.False(TmdbKey.IsWellFormed(value));

        await Assert.ThrowsAsync<ArgumentException>(() => Create().SetAsync(value, TestContext.Current.CancellationToken));

        Assert.Empty(_secrets.Values);
    }

    [Fact]
    public void ATokenLongerThanAnyTmdbGives_IsNoToken()
    {
        string tooLong = new string('a', TmdbKey.MaxLength) + ".b.c";

        Assert.False(TmdbKey.IsWellFormed(tooLong));
    }

    [Fact]
    public void TheShortApiKey_IsToldApart()
    {
        Assert.True(TmdbKey.IsApiKey(TmdbFixtures.ApiKeyForm));
        Assert.False(TmdbKey.IsWellFormed(TmdbFixtures.ApiKeyForm));
        Assert.False(TmdbKey.IsApiKey(TmdbFixtures.Token));
        Assert.False(TmdbKey.IsApiKey(TmdbFixtures.ApiKeyForm + "a"));
        Assert.False(TmdbKey.IsApiKey(TmdbFixtures.ApiKeyForm[1..] + "z"));
    }

    [Fact]
    public async Task SomethingElseInTheStore_CountsAsNoToken()
    {
        _secrets.Values[TmdbKey.SecretName] = "no token at all";

        Assert.Null(await Create().GetAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AStoreThatCannotBeRead_CountsAsNoToken_AndTheLogNamesOnlyTheKindOfFailure()
    {
        _secrets.FailReads = new IOException("secrets.bin of " + TmdbFixtures.Token);

        Assert.Null(await Create().GetAsync(TestContext.Current.CancellationToken));

        Assert.Contains("IOException", _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain(TmdbFixtures.Token, _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStoreThatCouldNotBeRead_IsReadAgainTheNextTime()
    {
        // A file held for a moment by another program must not hide a saved token until the app starts again.
        _secrets.Values[TmdbKey.SecretName] = TmdbFixtures.Token;
        _secrets.FailReads = new IOException("in use");
        var key = Create();
        Assert.Null(await key.GetAsync(TestContext.Current.CancellationToken));

        _secrets.FailReads = null;

        Assert.Equal(TmdbFixtures.Token, await key.GetAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ARefusedToken_IsNotNamedInTheError()
    {
        string almost = TmdbFixtures.Token + " ";

        var error = await Assert.ThrowsAsync<ArgumentException>(() => Create().SetAsync(almost, TestContext.Current.CancellationToken));

        Assert.DoesNotContain(TmdbFixtures.Token, error.Message, StringComparison.Ordinal);
    }
}
