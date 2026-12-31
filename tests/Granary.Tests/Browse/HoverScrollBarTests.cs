using System.Xml.Linq;

namespace Granary.Tests.Browse;

/// <summary>
/// Every sidebar shows its scroll bar only under the mouse (<c>Controls/HoverScrollBar.cs</c>), as the web's three do
/// (<c>.sidebar-scroll</c> in <c>app.css</c>): WinUI keeps a bar for seconds after the mouse has left.
/// </summary>
public sealed class HoverScrollBarTests
{
    [Theory]
    [InlineData("SettingsPage.xaml")]
    [InlineData("AdminPage.xaml")]
    public void ASidebarOfPages_ShowsItsBarOnHover(string page)
    {
        var document = XDocument.Load(RepositoryFiles.Under("src/Granary.App/Views", page).Single());

        var scroller = document.Descendants().Single(element => element.Attributes().Any(attribute => attribute is { Name.LocalName: "Name", Value: "PagesScroller" }));

        Assert.Equal("True", (string?)scroller.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == "HoverScrollBar.IsEnabled"));
    }

    // Its scrollers are parts of NavigationView's own template, out of the markup's reach.
    [Fact]
    public void TheAppsSidebar_ShowsItsBarOnHover()
    {
        string window = File.ReadAllText(RepositoryFiles.Under("src/Granary.App", "MainWindow.xaml.cs").Single());

        Assert.Contains("HoverScrollBar.SetIsEnabled(", window, StringComparison.Ordinal);
    }
}
