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
    public void AButtonThatHoldsAPanel_HasANameForScreenReaders(string path)
    {
        var unnamed = XDocument.Load(Path.Combine(RepositoryFiles.Root, path)).Descendants()
            .Where(element => ButtonTypes.Contains(element.Name.LocalName) && HoldsAPanel(element)
                && element.Attribute("AutomationProperties.Name") is null)
            .Select(element => element.ToString().Split('\n')[0]);

        Assert.Empty(unnamed);
    }

    private static bool HoldsAPanel(XElement button) =>
        button.Elements().Any(child => child.Name.LocalName is "StackPanel" or "Grid" or "WrapPanel");
}
