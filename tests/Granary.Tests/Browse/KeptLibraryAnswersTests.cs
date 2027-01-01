using System.Net;
using Granary.Core.Api.Catalog;
using Granary.Core.ViewModels;
using Granary.Tests.Profiles;

namespace Granary.Tests.Browse;

/// <summary>A library opened again shows what it showed a moment ago without asking the server, until something changed.</summary>
public sealed class KeptLibraryAnswersTests
{
    private readonly LibraryHarness _harness = new();

    [Fact]
    public async Task ALibraryOpenedAgain_AsksTheServerNothing()
    {
        _harness.KeepAnswers();
        var first = await _harness.OpenLibraryTabAsync();
        int asked = _harness.Silo.Sent.Count;

        var again = await _harness.OpenLibraryTabAsync();

        Assert.Equal(asked, _harness.Silo.Sent.Count);
        Assert.Equal(LibraryLoadState.Ready, again.Browse.Grid.State);
        Assert.Equal(first.Browse.Grid.Cards.Select(card => card.Id), again.Browse.Grid.Cards.Select(card => card.Id));
        Assert.Equal(first.Browse.Letters, again.Browse.Letters);
        Assert.Equal(first.Recommended.Rows.Count, again.Recommended.Rows.Count);
    }

    [Fact]
    public async Task ALibraryOpenedAgain_IsThereAtOnce()
    {
        _harness.KeepAnswers();
        await _harness.OpenLibraryTabAsync();
        int asked = _harness.Silo.Sent.Count;
        var again = _harness.Create();

        var opening = again.ActivateAsync("1");
        var tab = again.SelectTabCommand.ExecuteAsync(LibraryTab.Library);

        Assert.Equal(asked, _harness.Silo.Sent.Count);
        Assert.True(opening.IsCompletedSuccessfully);
        Assert.True(tab.IsCompletedSuccessfully);
        Assert.Equal(LibraryLoadState.Ready, again.Browse.Grid.State);
    }

    [Fact]
    public async Task WithoutKeptAnswers_EachVisitAsks()
    {
        await _harness.OpenLibraryTabAsync();

        await _harness.OpenLibraryTabAsync();

        Assert.Equal(2, _harness.Count(LibraryHarness.CatalogPath));
    }

    [Fact]
    public async Task AfterAWatchedMark_TheTitlesAreReadAgain()
    {
        _harness.KeepAnswers();
        await _harness.OpenLibraryTabAsync();

        _harness.ViewerState.Report();
        await _harness.OpenLibraryTabAsync();

        Assert.Equal(2, _harness.Count(LibraryHarness.CatalogPath));
        Assert.Equal(2, _harness.Count("api/v2/library/1/sections"));
        Assert.Equal(2, _harness.Count("api/v2/user/libraries"));
    }

    [Fact]
    public async Task AnAnswerAskedBeforeAWatchedMark_IsNotKept()
    {
        _harness.KeepAnswers();
        var release = new TaskCompletionSource();
        _harness.Answer(LibraryHarness.CatalogPath, LibraryHarness.Held(release, LibraryPayloads.OnlyPage),
            ScriptedSilo.Json(HttpStatusCode.OK, LibraryPayloads.OnlyPage));
        var opening = _harness.OpenLibraryTabAsync();

        _harness.ViewerState.Report();
        release.SetResult();
        await opening;
        await _harness.OpenLibraryTabAsync();

        Assert.Equal(2, _harness.Count(LibraryHarness.CatalogPath));
    }

    [Fact]
    public async Task AfterAWhile_TheTitlesAreReadAgain()
    {
        _harness.KeepAnswers();
        await _harness.OpenLibraryTabAsync();

        _harness.Clock.Advance(KeptLibraryAnswers.KeepFor);
        await _harness.OpenLibraryTabAsync();

        Assert.Equal(2, _harness.Count(LibraryHarness.CatalogPath));
        Assert.Equal(2, _harness.Count("api/v2/user/libraries"));
    }

    [Fact]
    public async Task AnotherProfile_GetsItsOwnAnswers()
    {
        _harness.KeepAnswers();
        await _harness.OpenLibraryTabAsync();

        _harness.Session.ProfileId = "8";
        await _harness.OpenLibraryTabAsync();

        Assert.Equal(2, _harness.Count(LibraryHarness.CatalogPath));
        Assert.Equal(2, _harness.Count("api/v2/user/libraries"));
    }

    [Fact]
    public async Task ANewSignInOfTheSameProfile_ReadsEverythingAgain()
    {
        _harness.KeepAnswers();
        await _harness.OpenLibraryTabAsync();

        _harness.Session.RaiseChanged();
        await _harness.OpenLibraryTabAsync();

        Assert.Equal(2, _harness.Count(LibraryHarness.CatalogPath));
        Assert.Equal(2, _harness.Count("api/v2/user/libraries"));
    }

    [Fact]
    public async Task AListReadWithoutTheHiddenLibraries_ReplacesTheKeptOne()
    {
        _harness.KeepAnswers();
        var libraries = _harness.Libraries();
        var token = TestContext.Current.CancellationToken;
        await libraries.ListAsync(ScriptedSilo.Server.BaseUri, token);
        _harness.Answer(LibraryHarness.SettingsPath, ScriptedSilo.Json(HttpStatusCode.InternalServerError, "{}"));
        await libraries.ListAsync(ScriptedSilo.Server.BaseUri, token);

        await _harness.Create().ActivateAsync("1");

        Assert.Equal(3, _harness.Count("api/v2/user/libraries"));
    }

    [Fact]
    public async Task AListAskedForBeforeRetry_IsNotKeptAfterIt()
    {
        var kept = _harness.KeepAnswers();
        var release = new TaskCompletionSource();
        _harness.Answer("api/v2/user/libraries", LibraryHarness.Held(release, LibraryPayloads.Libraries),
            ScriptedSilo.Json(HttpStatusCode.OK, LibraryPayloads.Libraries));
        var reading = _harness.Libraries().ListAsync(ScriptedSilo.Server.BaseUri, TestContext.Current.CancellationToken);

        kept.Forget();
        release.SetResult();
        await reading;

        Assert.Null(kept.Libraries(ScriptedSilo.Server.BaseUri));
    }

    [Fact]
    public async Task AnOlderList_DoesNotReplaceANewerOne()
    {
        var kept = _harness.KeepAnswers();
        var release = new TaskCompletionSource();
        _harness.Answer("api/v2/user/libraries", LibraryHarness.Held(release, """{ "items": [] }"""),
            ScriptedSilo.Json(HttpStatusCode.OK, LibraryPayloads.Libraries));
        var libraries = _harness.Libraries();
        var token = TestContext.Current.CancellationToken;
        var older = libraries.ListAsync(ScriptedSilo.Server.BaseUri, token);
        await libraries.ListAsync(ScriptedSilo.Server.BaseUri, token);

        release.SetResult();
        await older;

        Assert.NotEmpty(kept.Libraries(ScriptedSilo.Server.BaseUri)!.Items);
    }

    [Fact]
    public async Task Retry_ReadsEverythingAgain()
    {
        _harness.KeepAnswers();
        var library = await _harness.OpenLibraryTabAsync();

        await library.RetryCommand.ExecuteAsync(null);

        Assert.Equal(2, _harness.Count("api/v2/user/libraries"));
        Assert.Equal(2, _harness.Count(LibraryHarness.CatalogPath));
    }

    [Fact]
    public async Task ALibraryTheListDoesNotKnow_IsLookedUp()
    {
        _harness.KeepAnswers();
        await _harness.OpenLibraryTabAsync();
        var unknown = _harness.Create();

        await unknown.ActivateAsync("99");

        Assert.Equal(LibraryLoadState.Unavailable, unknown.State);
        Assert.Equal(2, _harness.Count("api/v2/user/libraries"));
    }

    [Fact]
    public async Task TwoPagesAskingAtOnce_ShareOneRequest_AlsoWhenTheFirstIsLeft()
    {
        var kept = _harness.KeepAnswers();
        var release = new TaskCompletionSource();
        _harness.Answer(LibraryHarness.CatalogPath, LibraryHarness.Held(release, LibraryPayloads.OnlyPage));
        var query = new CatalogQuery { Source = CatalogSources.Query, Limit = 60 };
        using var left = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var first = kept.BrowseAsync(ScriptedSilo.Server.BaseUri, query, left.Token);
        var second = kept.BrowseAsync(ScriptedSilo.Server.BaseUri, query, TestContext.Current.CancellationToken);

        await left.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.False(second.IsCompleted);
        release.SetResult();

        Assert.NotEmpty((await second).Items);
        Assert.Equal(1, _harness.Count(LibraryHarness.CatalogPath));
    }

    [Fact]
    public async Task APageFarDown_IsNotKept()
    {
        var kept = _harness.KeepAnswers();
        var query = new CatalogQuery { Source = CatalogSources.Query, Limit = 60 };
        var token = TestContext.Current.CancellationToken;

        await kept.BrowseOnceAsync(ScriptedSilo.Server.BaseUri, query, token);
        await kept.BrowseOnceAsync(ScriptedSilo.Server.BaseUri, query, token);

        Assert.Equal(2, _harness.Count(LibraryHarness.CatalogPath));
    }

    [Fact]
    public async Task AFailedAnswer_IsAskedForAgain()
    {
        _harness.KeepAnswers();
        _harness.Answer(LibraryHarness.CatalogPath, ScriptedSilo.Json(HttpStatusCode.InternalServerError, "{}"),
            ScriptedSilo.Json(HttpStatusCode.OK, LibraryPayloads.OnlyPage));
        var failed = await _harness.OpenLibraryTabAsync();

        var again = await _harness.OpenLibraryTabAsync();

        Assert.Equal(LibraryLoadState.Error, failed.Browse.Grid.State);
        Assert.Equal(LibraryLoadState.Ready, again.Browse.Grid.State);
    }
}
