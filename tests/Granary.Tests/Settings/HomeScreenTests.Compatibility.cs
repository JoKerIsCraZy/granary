using System.Text.Json;
using System.Text.Json.Nodes;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Home;
using Granary.Core.ViewModels.Settings;
using Granary.Tests.Browse;

namespace Granary.Tests.Settings;

public sealed partial class HomeScreenTests
{
    [Theory]
    [InlineData("title", "desc", "title", "desc")]
    [InlineData("sort_title", "", "title", "asc")]
    [InlineData("rating", "asc", "rating_imdb", "asc")]
    public void FlatRowSortSurvivesAnEditAndDropsAnySavedCollectionLimit(string sort, string order, string field, string direction)
    {
        var recipe = new HomeRecipe(Config($$"""{"sort":"{{sort}}","order":"{{order}}","limit":5,"filter_type":"movie"}"""));
        var query = recipe.Query;
        Assert.Equal(new SmartSort(field, direction), query.Sort);
        Assert.Null(query.Limit);
        recipe.SetRules(query with { Limit = 9 });
        Assert.Equal(query.Sort, recipe.Query.Sort);
        Assert.False(recipe.Config.TryGetProperty("limit", out _));
        Assert.False(recipe.Config.TryGetProperty("order", out _));
    }

    [Fact]
    public void AHiddenHolidayEditorKeepsItsOriginalCustomHolidays()
    {
        var recipe = new HomeRecipe(Config("""{"enabled_themes":["family_movie_night"],"custom_holidays":[{"name":"My day","extra":1}]}"""));
        recipe.SetCustomHolidays(new JsonArray(), familyOnly: true);
        Assert.Equal("My day", recipe.Config.GetProperty("custom_holidays")[0].GetProperty("name").GetString());
        Assert.Equal(1, recipe.Config.GetProperty("custom_holidays")[0].GetProperty("extra").GetInt32());
        recipe.SetCustomHolidays(new JsonArray(), familyOnly: false);
        Assert.False(recipe.Config.TryGetProperty("custom_holidays", out _));
    }

    [Fact]
    public async Task TheLastAllowedRowClosesThePickerButLeavesExistingRowsEditable()
    {
        string rows = string.Join(',', Enumerable.Range(1, 500).Select(i =>
            $$"""{"id":"row-{{i}}","position":{{i}},"section_type":"watchlist","title":"My row","item_limit":20}"""));
        _server.Map(Settings, """{"items":[""" + rows + "]}");
        var vm = await OpenAsync();
        Assert.True(vm.CanEdit);
        Assert.False(vm.CanAdd);
        await vm.LoadRecipesAsync();
        Assert.Empty(_server.To(Recipes));
        Assert.Empty(vm.Presets);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("separate", false)]
    [InlineData("separate", true)]
    public async Task NextUpReloadsThePageAndItsOverridesEvenAfterAnUncertainWrite(string? value, bool interrupted)
    {
        const string path = "api/v2/settings/values/ui.next_up_mode";
        _server.Map(path, _ => interrupted ? BrowseFakeSilo.Problem(503, "unavailable") : BrowseFakeSilo.NoContent());
        var vm = await OpenAsync();
        _server.Map(Settings, Rows.Replace("watchlist", "next_up", StringComparison.Ordinal));
        await vm.PreferenceAsync(HomeScreenApi.NextUp, value);
        Assert.Equal("next_up", vm.Rows[2].SectionType);
        Assert.Equal(2, _server.To(Root).Count(r => r.Method == HttpMethod.Get));
        Assert.Equal(interrupted, vm.IsError);
        Assert.True(vm.CanEdit);
    }

    [Fact]
    public async Task AFailedRowRefreshAfterNextUpDisablesEditsOfTheOldPage()
    {
        _server.Map("api/v2/settings/values/ui.next_up_mode", _ => BrowseFakeSilo.NoContent());
        var vm = await OpenAsync();
        _server.Map(Settings, _ => BrowseFakeSilo.Problem(503, "unavailable"));
        await vm.PreferenceAsync(HomeScreenApi.NextUp, "separate");
        Assert.False(vm.CanEdit);
        Assert.Empty(vm.Rows);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"scoped_override_replace\":false}")]
    public async Task OlderServersReceiveAFullReplacementIncludingUnlistedRowsButNotTheDeletedRow(string flags)
    {
        _server.Map(Flags, flags);
        _server.Map(Root, r => r.Method != HttpMethod.Get ? BrowseFakeSilo.NoContent() : BrowseFakeSilo.Json("""
            {"items":[{"id":"custom","is_user_added":true,"section_type":"favorites"},
            {"id":"gone","section_id":"not-on-page","removed":true},
            {"id":"external","section_id":"","is_user_added":true,"section_type":"watchlist","config":{"future":true}}]}
            """));
        var vm = await OpenAsync();
        await vm.RemoveAsync([vm.Rows[^1]]);
        using var body = Saved();
        Assert.False(body.RootElement.TryGetProperty("listed_ids", out _));
        Assert.True(For(body, "not-on-page").GetProperty("removed").GetBoolean());
        var entries = body.RootElement.GetProperty("overrides").EnumerateArray().ToArray();
        Assert.DoesNotContain(entries, e => e.GetProperty("id").GetString() == "custom");
        Assert.True(Assert.Single(entries, e => e.GetProperty("id").GetString() == "external")
            .GetProperty("config").GetProperty("future").GetBoolean());
    }
}
