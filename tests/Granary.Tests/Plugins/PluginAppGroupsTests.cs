using Granary.Core.Plugins;

namespace Granary.Tests.Plugins;

/// <summary>The groups of the sidebar's Apps, as the web's <c>groupAppNavLinks</c> (components/AppSidebar.logic.ts) makes them.</summary>
public sealed class PluginAppGroupsTests
{
    private static PluginApp App(string label, string? category) => new(label, label, label, "1", "/", category);

    [Fact]
    public void NoApps_MakeNoGroup() => Assert.Empty(PluginAppGroup.Of([]));

    [Theory]
    [InlineData(null)]
    [InlineData("Tools")]
    public void AppsOfOneCategory_AreAFlatList(string? category)
    {
        var group = Assert.Single(PluginAppGroup.Of([App("b", category), App("a", category)]));

        Assert.Equal("", group.Title);
        Assert.Equal(["b", "a"], group.Apps.Select(app => app.Label));
    }

    [Fact]
    public void SeveralCategories_AreGroups_ByTheirFirstPart_InAlphabeticalOrder_WithOtherLast()
    {
        var groups = PluginAppGroup.Of([App("z", null), App("quiz", "Games"), App("b", "tools/Utilities"), App("a", "tools / Admin"), App("y", " / x")]);

        Assert.Equal(["Games", "tools", "Other"], groups.Select(group => group.Title));
        Assert.Equal(["b", "a"], groups[1].Apps.Select(app => app.Label));
        Assert.Equal(["z", "y"], groups[2].Apps.Select(app => app.Label));
    }

    // The web keeps one bucket for a plugin that calls its category "Other" and one that names none.
    [Fact]
    public void ACategoryNamedOther_IsTheOneOfAppsWithoutACategory()
    {
        var groups = PluginAppGroup.Of([App("a", "Other"), App("b", null), App("c", "Tools")]);

        Assert.Equal(["Tools", "Other"], groups.Select(group => group.Title));
        Assert.Equal(["a", "b"], groups[1].Apps.Select(app => app.Label));
    }
}
