using System.Net;
using Granary.Core.Tmdb;
using Granary.Core.ViewModels.Settings;
using Granary.Tests.Fakes;
using Granary.Tests.Tmdb;

namespace Granary.Tests.Settings;

/// <summary>Settings → Title Pages → Titles from TMDB: the token is checked, saved to the secret store and never shown back.</summary>
public sealed class TmdbKeySettingsViewModelTests
{
    private const string Accepted = """{ "success": true, "status_code": 1, "status_message": "Success." }""";

    private readonly InMemorySecretStore _secrets = new();
    private readonly LogSink _logs = new();
    private FakeHttpMessageHandler _network = TmdbFixtures.Answering(Accepted);

    private TmdbKeySettingsViewModel Create() =>
        new(new TmdbKey(_secrets, _logs.For<TmdbKey>()), new TmdbApi(new HttpClient(_network)), _logs.For<TmdbKeySettingsViewModel>());

    private static Task SaveAsync(TmdbKeySettingsViewModel settings, string entry)
    {
        settings.Entry = entry;
        return settings.SaveCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task WithoutAToken_ThePageSaysSo_AndThereIsNothingToRemove()
    {
        var settings = Create();

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        Assert.False(settings.HasKey);
        Assert.Equal("No token saved.", settings.Status);
        Assert.False(settings.RemoveCommand.CanExecute(null));
        Assert.False(settings.SaveCommand.CanExecute(null));
        Assert.Empty(_network.Requests);
    }

    [Fact]
    public async Task ATokenTmdbTakes_IsSaved_AndLeavesTheBox()
    {
        var settings = Create();

        await SaveAsync(settings, "  " + TmdbFixtures.Token + " \n");

        Assert.Equal(new Uri("https://api.themoviedb.org/3/authentication"), Assert.Single(_network.Requests).RequestUri);
        Assert.Equal(TmdbFixtures.Token, _secrets.Values[TmdbKey.SecretName]);
        Assert.True(settings.HasKey);
        Assert.Equal("", settings.Entry);
        Assert.Equal("A token is saved on this PC.", settings.Status);
        Assert.Equal("Saved. TMDB accepted the token.", settings.Notice);
        Assert.False(settings.IsNoticeError);
    }

    [Fact]
    public async Task ASavedToken_IsNeverShownBack()
    {
        _secrets.Values[TmdbKey.SecretName] = TmdbFixtures.Token;
        var settings = Create();

        await settings.LoadAsync(TestContext.Current.CancellationToken);

        Assert.True(settings.HasKey);
        Assert.Equal("", settings.Entry);
        Assert.DoesNotContain(TmdbFixtures.Token, settings.Status + settings.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATokenTmdbRefuses_IsNotSaved()
    {
        _network = TmdbFixtures.Answering(TmdbFixtures.InvalidKey, HttpStatusCode.Unauthorized);
        var settings = Create();

        await SaveAsync(settings, TmdbFixtures.Token);

        Assert.Empty(_secrets.Values);
        Assert.False(settings.HasKey);
        Assert.Equal("TMDB didn't accept this token. Nothing was saved.", settings.Notice);
        Assert.True(settings.IsNoticeError);
        // What was typed stays, to be corrected.
        Assert.Equal(TmdbFixtures.Token, settings.Entry);
    }

    [Fact]
    public async Task ARefusedToken_LeavesTheOneSavedBefore()
    {
        _secrets.Values[TmdbKey.SecretName] = "an-older.tmdb-token.for-tests";
        _network = TmdbFixtures.Answering(TmdbFixtures.InvalidKey, HttpStatusCode.Unauthorized);
        var settings = Create();
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        await SaveAsync(settings, TmdbFixtures.Token);

        Assert.Equal("an-older.tmdb-token.for-tests", _secrets.Values[TmdbKey.SecretName]);
        Assert.True(settings.HasKey);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task WhenTmdbCannotSay_TheTokenIsSaved_AndThePageSaysItWasNotChecked(HttpStatusCode status)
    {
        _network = TmdbFixtures.Answering("{}", status);
        var settings = Create();

        await SaveAsync(settings, TmdbFixtures.Token);

        Assert.Equal(TmdbFixtures.Token, _secrets.Values[TmdbKey.SecretName]);
        Assert.Equal("Saved, but TMDB couldn't be reached to check it.", settings.Notice);
        Assert.False(settings.IsNoticeError);
    }

    [Fact]
    public async Task Offline_TheTokenIsSavedUnchecked()
    {
        _network = new FakeHttpMessageHandler((_, _) => throw new HttpRequestException(HttpRequestError.ConnectionError, "offline"));
        var settings = Create();

        await SaveAsync(settings, TmdbFixtures.Token);

        Assert.True(settings.HasKey);
        Assert.Equal("Saved, but TMDB couldn't be reached to check it.", settings.Notice);
    }

    [Fact]
    public async Task TheShortApiKey_IsNotTaken_AndNeverSent()
    {
        var settings = Create();

        await SaveAsync(settings, TmdbFixtures.ApiKeyForm);

        Assert.Equal("That's the API Key. Granary needs the longer API Read Access Token.", settings.Notice);
        Assert.True(settings.IsNoticeError);
        Assert.Empty(_network.Requests);
        Assert.Empty(_secrets.Values);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("one.two.three four")]
    [InlineData("one.two.three\r\nX-Injected: 1")]
    public async Task WhatIsNoToken_IsNotTaken_AndNeverSent(string entry)
    {
        var settings = Create();

        await SaveAsync(settings, entry);

        Assert.Equal("That doesn't look like an API Read Access Token.", settings.Notice);
        Assert.True(settings.IsNoticeError);
        Assert.Empty(_network.Requests);
        Assert.Empty(_secrets.Values);
    }

    [Fact]
    public async Task AStoreThatCannotBeWritten_SaysSo()
    {
        _secrets.FailWrites = new IOException("disk");
        var settings = Create();

        await SaveAsync(settings, TmdbFixtures.Token);

        Assert.False(settings.HasKey);
        Assert.Equal("Couldn't save the token on this PC.", settings.Notice);
        Assert.True(settings.IsNoticeError);
        Assert.False(settings.IsBusy);
    }

    [Fact]
    public async Task ASaveCutShortByLeavingThePage_StoresNothing()
    {
        // The page cancels the command as it goes: a token still being checked must not be stored behind the user's back,
        // over one they have removed since.
        var asked = new TaskCompletionSource();
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        _network = new FakeHttpMessageHandler((_, _) =>
        {
            asked.SetResult();
            return answer.Task;
        });
        var settings = Create();
        settings.Entry = TmdbFixtures.Token;
        var saving = settings.SaveCommand.ExecuteAsync(null);
        await asked.Task.WaitAsync(TestContext.Current.CancellationToken);

        settings.SaveCommand.Cancel();
        answer.SetResult(TmdbFixtures.Json(Accepted));
        await saving;

        Assert.Empty(_secrets.Values);
        Assert.False(settings.HasKey);
        Assert.False(settings.IsBusy);
        Assert.Equal("", settings.Notice);
    }

    [Fact]
    public async Task WhatIsTypedWhileAnotherTokenIsChecked_StaysInTheBox()
    {
        var asked = new TaskCompletionSource();
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        _network = new FakeHttpMessageHandler((_, _) =>
        {
            asked.SetResult();
            return answer.Task;
        });
        var settings = Create();
        settings.Entry = TmdbFixtures.Token;
        var saving = settings.SaveCommand.ExecuteAsync(null);
        await asked.Task.WaitAsync(TestContext.Current.CancellationToken);

        settings.Entry = "another.tmdb-token.typed-meanwhile";
        answer.SetResult(TmdbFixtures.Json(Accepted));
        await saving;

        Assert.Equal(TmdbFixtures.Token, _secrets.Values[TmdbKey.SecretName]);
        Assert.Equal("another.tmdb-token.typed-meanwhile", settings.Entry);
    }

    [Fact]
    public async Task Remove_ForgetsTheToken()
    {
        _secrets.Values[TmdbKey.SecretName] = TmdbFixtures.Token;
        var settings = Create();
        await settings.LoadAsync(TestContext.Current.CancellationToken);
        Assert.True(settings.RemoveCommand.CanExecute(null));

        await settings.RemoveCommand.ExecuteAsync(null);

        Assert.Empty(_secrets.Values);
        Assert.False(settings.HasKey);
        Assert.Equal("The token was removed.", settings.Notice);
        Assert.Equal("No token saved.", settings.Status);
        Assert.Empty(_network.Requests);
    }

    [Fact]
    public async Task NothingOfTheToken_IsLogged_WhateverHappens()
    {
        _network = TmdbFixtures.Answering(TmdbFixtures.InvalidKey, HttpStatusCode.Unauthorized);
        var refused = Create();
        await SaveAsync(refused, TmdbFixtures.Token);
        _network = TmdbFixtures.Answering("{}", HttpStatusCode.TooManyRequests);
        var unverified = Create();
        await SaveAsync(unverified, TmdbFixtures.Token);
        _secrets.FailWrites = new IOException("disk");
        _network = TmdbFixtures.Answering(Accepted);
        await SaveAsync(Create(), TmdbFixtures.Token);

        Assert.NotEmpty(_logs.Lines);
        Assert.DoesNotContain(TmdbFixtures.Token, _logs.All, StringComparison.Ordinal);
    }
}
