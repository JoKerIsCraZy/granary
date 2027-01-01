using System.Xml.Linq;

namespace Granary.Tests.Admin;

/// <summary>
/// A button takes its name for a screen reader from a text it holds, but not from a panel with an icon or a count beside
/// that text: such a button says nothing until its markup names it.
/// </summary>
public sealed class AdminButtonNameTests
{
    private static readonly string[] ButtonTypes = ["Button", "HyperlinkButton", "RadioButton", "ToggleButton"];

    [Theory]
    [InlineData("src/Granary.App/Controls/IssueQueuePanel.xaml")]
    [InlineData("src/Granary.App/Views/Admin/AdminInsightsView.xaml")]
    [InlineData("src/Granary.App/Views/Admin/AdminRequestsView.xaml")]
    public void AButtonThatHoldsAPanel_HasANameForScreenReaders(string path) =>
        Assert.Empty(Unnamed(Path.Combine(RepositoryFiles.Root, path), "StackPanel", "Grid", "WrapPanel", "IconLine"));

    [Fact]
    public void AButtonWithAnIconBesideItsText_HasANameForScreenReaders_OnEveryAdminPage() =>
        Assert.Empty(RepositoryFiles.Under("src/Granary.App/Views/Admin", "*.xaml").SelectMany(file => Unnamed(file, "IconLine")
            .Select(button => RepositoryFiles.Relative(file) + ": " + button)));

    private static IEnumerable<string> Unnamed(string file, params string[] panels) => XDocument.Load(file).Descendants()
        .Where(element => ButtonTypes.Contains(element.Name.LocalName) && element.Attribute("AutomationProperties.Name") is null
            && element.Elements().Any(child => panels.Contains(child.Name.LocalName)))
        .Select(element => element.ToString().Split('\n')[0]);
}
