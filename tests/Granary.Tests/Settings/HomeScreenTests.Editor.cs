using System.Text.Json;
using Granary.Core.Api.Catalog;
using Granary.Core.ViewModels.Settings;

namespace Granary.Tests.Settings;

public sealed partial class HomeScreenTests
{
    private static JsonElement Config(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Fact]
    public async Task CollectionPickerKeepsPersonalAndLibraryIdsDistinctAndDeduplicatesSharedCollections()
    {
        _server.Map(Libraries, """{"items":[{"id":"9","name":"Movies","type":"movies"},{"id":"4","name":"TV","type":"shows"}]}""");
        _server.Map("api/v2/collections", """{"items":[{"id":"1","name":"Mine"}]}""");
        foreach (string library in new[] { "9", "4" })
        {
            _server.Map($"api/v2/library/{library}/collections",
                """{"collections":[{"id":"1","title":"Shared"},{"id":"2","title":"Hidden","hidden":true}]}""");
        }
        var vm = await OpenAsync();
        await vm.LoadCollectionsAsync();
        Assert.Equal(["Mine", "Shared"], vm.Collections.Select(choice => choice.Title));
        Assert.Equal([true, false], vm.Collections.Select(choice => choice.Personal));
        Assert.All(_server.Requests, r => Assert.Equal(("42", "7"), (r.AsAccount, r.AsProfile)));
        var editor = new HomeRecipe(null);
        editor.SetCollections(vm.Collections.Reverse().ToArray(), single: false);
        Assert.Equal(["1", "1"], editor.Collections().Select(c => c.Id));
        Assert.Equal([false, true], editor.Collections().Select(c => c.Personal));
        editor.SetCollections([vm.Collections[0]], single: true);
        var config = editor.Config;
        Assert.Equal("1", config.GetProperty("user_collection_id").GetString());
        Assert.False(config.TryGetProperty("library_collection_id", out _));
        Assert.False(config.TryGetProperty("collections", out _));
    }

    [Fact]
    public async Task CuratedTitleSearchIsProfileScopedAndEncodesThePhrase()
    {
        var vm = await OpenAsync();
        const string path = "api/v2/catalog";
        _server.Map(path, """{"items":[{"content_id":"movie:22","type":"movie","title":"A+B"},{"title":"No identifier"}]}""");
        await vm.SearchTitlesAsync(" A+B & C ");
        Assert.Equal("movie:22", Assert.Single(vm.Titles).ContentId);
        var request = Assert.Single(_server.To(path));
        Assert.Equal(("42", "7", "A+B & C"), (request.AsAccount, request.AsProfile, request.Query("q")));
        vm.Deactivate();
        Assert.Empty(vm.Titles);
    }

    [Fact]
    public void SpecificEditsRetainUnknownFieldsAndUntouchedNewerValues()
    {
        var editor = new HomeRecipe(Config("""{"feature":{"nested":true},"filter_library_id":8,"filter_library_ids":[1,3],"filter_type":"series","sort":"title"}"""));
        Assert.Equal([1L, 3L, 8L], editor.LibraryIds);
        editor.SetLibraries([8, 8, -4, 3]);
        editor.SetOrder("added_at:desc");
        Assert.Equal([8L, 3L], editor.LibraryIds);
        Assert.False(editor.Config.TryGetProperty("filter_library_id", out _));
        Assert.Equal("desc", editor.String("order"));
        editor.SetOrder("default");
        Assert.False(editor.Config.TryGetProperty("sort", out _));
        Assert.True(editor.Config.GetProperty("feature").GetProperty("nested").GetBoolean());
        Assert.Equal("series", editor.String("filter_type"));
    }

    [Fact]
    public void CustomRulesFollowTheNativeCollectionQueryShapeWithoutTheCollectionLimit()
    {
        var editor = new HomeRecipe(Config("""{"library_ids":[9],"media_scope":"movie","match":"any","groups":[{"match":"all","rules":[{"field":"genre","op":"eq","value":"Adventure"}]}],"sort":{"field":"title","order":"asc"},"unknown":true}"""));
        var query = editor.Query;
        Assert.Equal("genre", Assert.Single(Assert.Single(query.Groups).Rules).Field);
        editor.SetRules(query with { MediaScope = "series", Limit = 128 });
        var body = editor.Config;
        Assert.True(body.GetProperty("unknown").GetBoolean());
        Assert.Equal("series", body.GetProperty("media_scope").GetString());
        Assert.False(body.TryGetProperty("limit", out _));
        Assert.Equal("title", body.GetProperty("sort").GetProperty("field").GetString());
        Assert.Equal([9L], SmartQuery.Read(body).LibraryIds);
    }

    [Theory]
    [InlineData("02-29", true)]
    [InlineData("09-31", false)]
    [InlineData("12-1", false)]
    [InlineData("02-30", false)]
    [InlineData("00-01", false)]
    public void AnnualDatesAreMonthDayIncludingLeapDay(string value, bool expected) =>
        Assert.Equal(expected, HomeHoliday.ValidDate(value));

    [Theory]
    [InlineData("https://mdblist.com/lists/p/holidays", true)]
    [InlineData("http://www.mdblist.com/lists/my/list", true)]
    [InlineData("https://mdblist.com.example/lists/holiday", false)]
    [InlineData("https://@mdblist.com/lists/test", false)]
    [InlineData("https://mdblist.com:3000/lists/test", false)]
    [InlineData("https://mdblist.com/other", false)]
    public void CustomHolidaysAcceptOnlyPublicMdbListListUrls(string address, bool expected) =>
        Assert.Equal(expected, new HomeHoliday("Party", "12-31", "01-02", address).Valid);

    [Fact]
    public async Task HolidayCatalogIsReadForThisProfileAndDroppedOnExit()
    {
        const string path = "api/v2/sections/seasonal-themes";
        _server.Map(path, """{"max_custom_holidays":4,"themes":[{"key":"summer","name":"Summer","when":"July","dates_editable":true,"vibes":[]}]}""");
        var vm = await OpenAsync();
        await vm.LoadSeasonsAsync();
        Assert.Equal("summer", Assert.Single(vm.Seasons!.Themes).Key);
        Assert.Equal(4, vm.Seasons.MaxCustomHolidays);
        Assert.Equal("7", Assert.Single(_server.To(path)).AsProfile);
        vm.Deactivate();
        Assert.Null(vm.Seasons);
    }

    [Fact]
    public void MalformedOptionalRecipeParametersAreNotCoercedIntoDifferentTypes()
    {
        var config = new HomeRecipe(Config("""{"filter_type":false,"max_minutes":"any","item_ids":[null,23,"movie:1"],"collections":[null,{"user_collection_id":[]}]}"""));
        Assert.Null(config.String("filter_type"));
        Assert.Null(config.Integer("max_minutes"));
        Assert.Equal(["movie:1"], config.Strings("item_ids"));
        Assert.Empty(config.Collections());
    }
}
