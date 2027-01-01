using System.Xml.Linq;
using Granary.Core.ViewModels.Admin;

namespace Granary.Tests.Admin;

/// <summary>The admin sidebar's topics, as the web's useAdminNavTopics and lib/adminNavigation.ts.</summary>
public sealed class AdminTopicsTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void Topics_HoldThePagesTheWebPutsInThem()
    {
        var topics = new AdminTopics();

        Assert.Equal([AdminPages.Logs, AdminPages.Diagnostics], topics.Logs.Pages);
        Assert.Equal([AdminPages.Users, AdminPages.Devices], topics.Users.Pages);
    }

    // A topic of one page would be a heading over nothing to choose from: such a page stays an entry of its own.
    [Fact]
    public void EveryTopic_HasAtLeastTwoPages_AndNoPageIsInTwo()
    {
        var topics = new AdminTopics().All;

        Assert.All(topics, topic => Assert.True(topic.Pages.Count > 1));
        Assert.Distinct(topics.SelectMany(topic => topic.Pages));
    }

    [Theory]
    [InlineData(AdminPages.Logs, true, false)]
    [InlineData(AdminPages.Diagnostics, true, false)]
    [InlineData(AdminPages.Users, false, true)]
    [InlineData(AdminPages.Devices, false, true)]
    [InlineData(AdminPages.Dashboard, false, false)]
    public void TheOpenPagesTopic_IsOpen(string page, bool logs, bool users)
    {
        var topics = new AdminTopics();

        topics.Arrive(page);

        Assert.Equal((logs, users), (topics.Logs.IsOpen, topics.Users.IsOpen));
    }

    [Fact]
    public void ATopic_OpensBesideTheOpenPagesOwn_AndClosesAgain()
    {
        var topics = new AdminTopics();
        topics.Arrive(AdminPages.Logs);

        topics.Users.Toggle();
        Assert.Equal((true, true), (topics.Logs.IsOpen, topics.Users.IsOpen));

        topics.Logs.Toggle();
        topics.Users.Toggle();
        Assert.Equal((false, false), (topics.Logs.IsOpen, topics.Users.IsOpen));
    }

    [Theory]
    [InlineData(AdminPages.Users)]
    [InlineData(AdminPages.Activity)]
    public void ArrivingElsewhere_FoldsTheOtherTopics(string elsewhere)
    {
        var topics = new AdminTopics();
        topics.Arrive(AdminPages.Dashboard);
        topics.Logs.Toggle();

        topics.Arrive(elsewhere);

        Assert.False(topics.Logs.IsOpen);
        Assert.Equal(elsewhere == AdminPages.Users, topics.Users.IsOpen);
    }

    [Fact]
    public void AnotherPageOfTheSameTopic_LeavesATopicOpenedByHand()
    {
        var topics = new AdminTopics();
        topics.Arrive(AdminPages.Users);
        topics.Logs.Toggle();

        topics.Arrive(AdminPages.Devices);

        Assert.Equal((true, true), (topics.Logs.IsOpen, topics.Users.IsOpen));
    }

    // A problem report's link to its log, with Logs folded by hand around the report.
    [Fact]
    public void ALinkIntoAFoldedTopic_OpensIt()
    {
        var topics = new AdminTopics();
        topics.Arrive(AdminPages.Diagnostics);
        topics.Logs.Toggle();

        topics.Arrive(AdminPages.Logs);

        Assert.True(topics.Logs.IsOpen);
    }

    [Fact]
    public void TheSidebar_ListsEachTopicsPagesUnderIt()
    {
        var topics = new AdminTopics();

        Assert.Equal(topics.Logs.Pages, PagesIn("LogPages"));
        Assert.Equal(topics.Users.Pages, PagesIn("UserPages"));
    }

    // The web shows a page's badge on its topic's heading while that is folded. No page with one is in a topic here; one that
    // moves into a topic needs its heading to show the badge.
    [Fact]
    public void NoPageWithABadge_IsHiddenInATopic()
    {
        var topics = Lists().Where(list => (string?)list.Attribute(X + "Name") is "LogPages" or "UserPages").ToList();

        Assert.Equal(2, topics.Count);
        Assert.All(topics, list => Assert.Empty(list.Descendants(Xaml + "Border")));
    }

    private static IEnumerable<string?> PagesIn(string list) =>
        Lists().Single(element => (string?)element.Attribute(X + "Name") == list).Elements(Xaml + "ListViewItem")
            .Select(row => (string?)row.Attribute("Tag"));

    private static IEnumerable<XElement> Lists() =>
        XDocument.Load(Path.Combine(RepositoryFiles.Root, "src/Granary.App/Views/AdminPage.xaml")).Descendants(Xaml + "ListView");
}
