using System.Xml.Linq;
using Granary.Core.Navigation;

namespace Granary.Tests.Navigation;

/// <summary>The header every plain page opens with (Controls/PageHeader), as the web's <c>PageHeader</c>.</summary>
public sealed class PageHeaderTests
{
    private static readonly XName Header = XName.Get("PageHeader", "using:Granary.App.Controls");

    [Theory]
    // Side by side while both fit with the 24 px between them.
    [InlineData(1000, 600, 376, false)]
    [InlineData(1000, 600, 377, true)]
    [InlineData(400, 300, 200, true)]
    // Nothing to put under the title, or no title to put it under.
    [InlineData(400, 900, 0, false)]
    [InlineData(400, 0, 900, false)]
    public void ButtonsThatDoNotFitBesideTheTitle_GoUnderIt(double width, double title, double buttons, bool wraps) =>
        Assert.Equal(wraps, PageHeaderLayout.Wraps(width, title, buttons));

    // The Calendar is left out on purpose: its look is Granary's own (docs/ui-design.md).
    [Theory]
    [InlineData("Views/CollectionsPage.xaml")]
    [InlineData("Views/DownloadedSeriesPage.xaml")]
    [InlineData("Views/DownloadsPage.xaml")]
    [InlineData("Views/ForYouPage.xaml")]
    [InlineData("Views/NotificationsPage.xaml")]
    [InlineData("Views/PersonalListPage.xaml")]
    [InlineData("Views/RecommendationSectionPage.xaml")]
    [InlineData("Views/RequestsPage.xaml")]
    [InlineData("Views/SectionPage.xaml")]
    [InlineData("Views/ServersPage.xaml")]
    [InlineData("Controls/IssueQueuePanel.xaml")]
    [InlineData("Views/Admin/AdminActivityView.xaml")]
    [InlineData("Views/Admin/AdminDashboardView.xaml")]
    [InlineData("Views/Admin/AdminInsightsView.xaml")]
    [InlineData("Views/Admin/AdminRequestsView.xaml")]
    [InlineData("Views/Admin/AdminUsersView.xaml")]
    [InlineData("Views/Settings/AccessibilitySettingsView.xaml")]
    [InlineData("Views/Settings/DevicesSettingsView.xaml")]
    [InlineData("Views/Settings/DownloadsSettingsView.xaml")]
    [InlineData("Views/Settings/InterfaceSettingsView.xaml")]
    [InlineData("Views/Settings/LanguageSettingsView.xaml")]
    [InlineData("Views/Settings/PlaybackSettingsView.xaml")]
    [InlineData("Views/Settings/ProfilesSettingsView.xaml")]
    [InlineData("Views/Settings/ServersSettingsView.xaml")]
    [InlineData("Views/Settings/TitlePagesSettingsView.xaml")]
    public void APlainPage_OpensWithTheOneHeader(string file)
    {
        var page = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", file));

        Assert.Single(page.Descendants(Header));
        // An open issue takes the queue's place, with its title, linked or not, as the heading.
        int others = file == "Controls/IssueQueuePanel.xaml" ? 2 : 0;
        Assert.Equal(others, page.Descendants().Count(element => (string?)element.Attribute("AutomationProperties.HeadingLevel") == "Level1"));
    }
}
