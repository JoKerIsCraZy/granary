using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Navigation;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Browse;

/// <summary>
/// A collection's page: Edit and Delete for the profile's own, nothing for anyone else's; and its hero, with the description,
/// whose it is and a server collection's backdrop.
/// </summary>
public sealed class PersonalListCollectionTests
{
    private const string CollectionPath = "api/v2/collections/u1";

    private const string Own = """
        { "id": "u1", "name": "Rainy days", "description": "", "collection_type": "manual", "creator_profile_id": "7", "is_shared": false, "item_count": 2 }
        """;

    // Filme's Collections tab, with one collection that has a description and a backdrop.
    private const string FilmeTab = """
        {
          "library_id": "1",
          "collections": [
            { "id": "s2", "title": "Bond", "item_count": 25, "sort_order": 0 },
            {
              "id": "s1", "title": "Oscar Winners", "item_count": 12, "sort_order": 1, "description": " Best Picture,\nevery year. ",
              "backdrop_url": "/api/v2/artwork/collections/s1/backdrop.webp?sig=s", "backdrop_thumbhash": "1QcSHQRnh493V4dIh4eXh1h4kJUI"
            }
          ],
          "groups": []
        }
        """;

    private static readonly CollectionRouteParameter Rainy = new(CatalogSources.UserCollection, "u1", "Rainy days");

    private readonly LibraryHarness _harness = new();
    private readonly FakeConfirmation _confirmation = new();

    private static Func<Task<HttpResponseMessage>> Versioned(string json, string etag) => () =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        response.Headers.ETag = EntityTagHeaderValue.Parse(etag);
        return Task.FromResult(response);
    };

    private async Task<PersonalListViewModel> ShownAsync(CollectionRouteParameter collection)
    {
        _harness.Answer(WatchlistTitlesViewModelTests.StatusPath, """{ "requests_enabled": false }""");
        var list = WatchlistTitlesViewModelTests.CreateList(_harness, new ViewerStateChanges(new PlaybackStops()), _confirmation);
        await list.ShowCollectionAsync(collection);
        return list;
    }

    [Fact]
    public async Task AnOwnCollection_CanBeEdited()
    {
        _harness.Silo.On(HttpMethod.Get, CollectionPath, Versioned(Own, "\"r1\""));

        var list = await ShownAsync(Rainy);
        list.EditCollectionCommand.Execute(null);

        Assert.True(list.IsOwnCollection);
        Assert.True(list.CanEditCollection);
        Assert.Equal((AppRoute.CollectionEditor, (object?)new CollectionEditorRouteParameter("u1")), _harness.Navigation.Navigations[^1]);
    }

    [Fact]
    public async Task AnOwnSmartCollection_CanBeEditedToo()
    {
        _harness.Silo.On(HttpMethod.Get, CollectionPath, Versioned(Own.Replace("\"manual\"", "\"smart\"", StringComparison.Ordinal), "\"r1\""));

        var list = await ShownAsync(Rainy);

        Assert.True(list.CanEditCollection);
    }

    [Fact]
    public async Task AnotherProfilesCollection_HasNoActions()
    {
        _harness.Silo.On(HttpMethod.Get, CollectionPath, Versioned(Own.Replace("\"creator_profile_id\": \"7\"", "\"creator_profile_id\": \"8\"", StringComparison.Ordinal), "\"r1\""));
        _harness.Answer("api/v2/profiles", CollectionPayloads.Profiles);

        var list = await ShownAsync(Rainy);

        Assert.False(list.IsOwnCollection);
        Assert.False(list.DeleteCollectionCommand.CanExecute(null));
    }

    [Fact]
    public async Task AServerCollection_IsNotAsked()
    {
        var list = await ShownAsync(new CollectionRouteParameter(CatalogSources.LibraryCollection, "s1", "Oscar Winners", "1"));

        Assert.False(list.IsOwnCollection);
        Assert.DoesNotContain(_harness.Silo.Sent, r => r.Uri.AbsolutePath.Contains("/api/v2/collections/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACollection_ShowsItsDescription_WithoutAByline()
    {
        _harness.Silo.On(HttpMethod.Get, CollectionPath,
            Versioned(Own.Replace("\"description\": \"\"", "\"description\": \" For a wet day.\\nOr two. \"", StringComparison.Ordinal), "\"r1\""));

        var list = await ShownAsync(Rainy);

        Assert.True(list.IsCollection);
        Assert.Equal("For a wet day.\nOr two.", list.CollectionDescription);
        Assert.Empty(list.CollectionByline);
        Assert.Null(list.CollectionBackdrop);
    }

    [Theory]
    [InlineData("8", "Mara")]
    [InlineData("99", "Another profile")]
    public async Task AnotherProfilesCollection_SaysWhoseItIs(string owner, string name)
    {
        _harness.Silo.On(HttpMethod.Get, CollectionPath,
            Versioned(Own.Replace("\"creator_profile_id\": \"7\"", $"\"creator_profile_id\": \"{owner}\"", StringComparison.Ordinal), "\"r1\""));
        _harness.Answer("api/v2/profiles", CollectionPayloads.Profiles);

        var list = await ShownAsync(Rainy);

        Assert.Equal($"by {name} · Read-only", string.Concat(list.CollectionByline.Select(r => r.Text)));
        Assert.Equal(name, Assert.Single(list.CollectionByline, r => r.Tags.Contains("name")).Text);
    }

    [Fact]
    public async Task BackFromTheEditor_TheCollectionShowsItsNewNameAndDescription()
    {
        _harness.Silo.On(HttpMethod.Get, CollectionPath, Versioned(Own, "\"r1\""),
            Versioned(Own.Replace("Rainy days", "Wet days", StringComparison.Ordinal).Replace("\"description\": \"\"", "\"description\": \"New.\"", StringComparison.Ordinal), "\"r2\""));
        var list = await ShownAsync(Rainy);
        Assert.Equal("Rainy days", list.Title);

        await list.ShowCollectionAsync(Rainy);

        Assert.Equal("Wet days", list.Title);
        Assert.Equal("New.", list.CollectionDescription);
        Assert.Equal(1, _harness.Count(LibraryHarness.CatalogPath));
    }

    // Another profile's name over the profile's own collection would say the wrong thing about who can change it.
    [Fact]
    public async Task ACollectionThatIsTheProfilesOwnAfterAll_LosesItsByline()
    {
        _harness.Silo.On(HttpMethod.Get, CollectionPath,
            Versioned(Own.Replace("\"creator_profile_id\": \"7\"", "\"creator_profile_id\": \"8\"", StringComparison.Ordinal), "\"r1\""), Versioned(Own, "\"r2\""));
        _harness.Answer("api/v2/profiles", CollectionPayloads.Profiles);
        var list = await ShownAsync(Rainy);
        Assert.NotEmpty(list.CollectionByline);

        await list.ShowCollectionAsync(Rainy);

        Assert.True(list.IsOwnCollection);
        Assert.Empty(list.CollectionByline);
    }

    [Fact]
    public async Task AnAnswerAfterALaterVisits_IsNotShown()
    {
        var late = new TaskCompletionSource<HttpResponseMessage>();
        _harness.Silo.On(HttpMethod.Get, CollectionPath, () => late.Task,
            Versioned(Own.Replace("Rainy days", "Wet days", StringComparison.Ordinal), "\"r2\""));
        _harness.Answer(WatchlistTitlesViewModelTests.StatusPath, """{ "requests_enabled": false }""");
        var list = WatchlistTitlesViewModelTests.CreateList(_harness, new ViewerStateChanges(new PlaybackStops()), _confirmation);
        var first = list.ShowCollectionAsync(Rainy);
        await list.ShowCollectionAsync(Rainy);
        Assert.Equal("Wet days", list.Title);

        late.SetResult(await Versioned(Own, "\"r1\"")());
        await first;

        Assert.Equal("Wet days", list.Title);
    }

    [Fact]
    public async Task ACollectionItsLibraryNoLongerLists_LosesItsDescriptionAndBackdrop()
    {
        _harness.Silo.On(HttpMethod.Get, "api/v2/library/1/collections", ScriptedSilo.Json(HttpStatusCode.OK, FilmeTab), ScriptedSilo.Json(HttpStatusCode.OK, CollectionPayloads.SerienTab));
        var route = new CollectionRouteParameter(CatalogSources.LibraryCollection, "s1", "Oscar Winners", "1");
        var list = await ShownAsync(route);
        Assert.NotNull(list.CollectionBackdrop);

        await list.ShowCollectionAsync(route);

        Assert.Null(list.CollectionBackdrop);
        Assert.Equal("", list.CollectionDescription);
    }

    [Fact]
    public async Task AServerCollection_ShowsTheDescriptionAndBackdropOfItsLibrarysTab()
    {
        _harness.Answer("api/v2/library/1/collections", FilmeTab);

        var list = await ShownAsync(new CollectionRouteParameter(CatalogSources.LibraryCollection, "s1", "Oscar Winners", "1"));

        Assert.Equal("Best Picture,\nevery year.", list.CollectionDescription);
        Assert.Equal(new Uri("https://nas.example/silo/api/v2/artwork/collections/s1/backdrop.webp?sig=s"), list.CollectionBackdrop?.BackdropUrl);
        Assert.Equal("1QcSHQRnh493V4dIh4eXh1h4kJUI", list.CollectionBackdrop?.BackdropThumbhash);
        Assert.Equal(0, _harness.Count("api/v2/collections/server"));
    }

    [Theory]
    // Among Filme's first few: that library's tab alone.
    [InlineData("s1", 1, 0)]
    // Past every library's first few: each library that has more, until one lists it.
    [InlineData("s5", 1, 1)]
    public async Task AServerCollectionOpenedWithoutALibrary_IsLookedUp(string id, int filme, int serien)
    {
        _harness.Answer("api/v2/collections/server", CollectionPayloads.Server);
        _harness.Answer("api/v2/library/1/collections", FilmeTab);
        _harness.Answer("api/v2/library/2/collections", CollectionPayloads.SerienTab);

        await ShownAsync(new CollectionRouteParameter(CatalogSources.LibraryCollection, id, "Any"));

        Assert.Equal(filme, _harness.Count("api/v2/library/1/collections"));
        Assert.Equal(serien, _harness.Count("api/v2/library/2/collections"));
    }

    [Fact]
    public async Task AnotherList_LeavesTheHeroBehind()
    {
        _harness.Answer("api/v2/library/1/collections", FilmeTab);
        var list = await ShownAsync(new CollectionRouteParameter(CatalogSources.LibraryCollection, "s1", "Oscar Winners", "1"));

        await list.ActivateAsync(CatalogSources.Favorites);

        Assert.False(list.IsCollection);
        Assert.Equal("", list.CollectionDescription);
        Assert.Null(list.CollectionBackdrop);
    }

    [Theory]
    [InlineData(1000, true, 300)]
    [InlineData(500, true, 208)]
    [InlineData(2000, true, 352)]
    [InlineData(1000, false, 0)]
    public void OverABackdrop_TheHeroIsAThirdOfThePage(double page, bool hasBackdrop, double height) =>
        Assert.Equal(height, CollectionHeroLayout.MinHeight(page, hasBackdrop));

    [Fact]
    public async Task Delete_AsksFirst_ThenGoesToCollections()
    {
        _harness.Silo.On(HttpMethod.Get, CollectionPath, Versioned(Own, "\"r1\""));
        _harness.Silo.On(HttpMethod.Delete, CollectionPath, ScriptedSilo.NoContent());
        var list = await ShownAsync(Rainy);

        await list.DeleteCollectionCommand.ExecuteAsync(null);

        Assert.Equal(("Delete \"Rainy days\"?", "This can't be undone.", "Delete"), Assert.Single(_confirmation.Asked));
        Assert.Equal("\"r1\"", Assert.Single(_harness.Silo.SentTo(HttpMethod.Delete, CollectionPath)).IfMatch);
        Assert.Equal([AppRoute.Collections], _harness.Navigation.Sections);
    }

    [Fact]
    public async Task Delete_GoesAtTheVersionTheCollectionHasNow()
    {
        // Edited since the page showed it: the second read names the new version.
        _harness.Silo.On(HttpMethod.Get, CollectionPath, Versioned(Own, "\"r1\""), Versioned(Own, "\"r2\""));
        _harness.Silo.On(HttpMethod.Delete, CollectionPath, ScriptedSilo.NoContent());
        var list = await ShownAsync(Rainy);

        await list.DeleteCollectionCommand.ExecuteAsync(null);

        Assert.Equal("\"r2\"", Assert.Single(_harness.Silo.SentTo(HttpMethod.Delete, CollectionPath)).IfMatch);
    }

    [Fact]
    public async Task ADeleteThatIsCancelled_SendsNothing()
    {
        _harness.Silo.On(HttpMethod.Get, CollectionPath, Versioned(Own, "\"r1\""));
        _confirmation.Answer = false;
        var list = await ShownAsync(Rainy);

        await list.DeleteCollectionCommand.ExecuteAsync(null);

        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Delete, CollectionPath));
    }
}
