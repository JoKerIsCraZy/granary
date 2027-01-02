using System.Xml.Linq;
using Granary.Core.Abstractions;

namespace Granary.Tests.Navigation;

/// <summary>About Granary belongs to the sidebar, directly below the profile and outside its menu.</summary>
public sealed class AboutPageTests
{
    private static readonly XNamespace Ui = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    [Fact]
    public void About_IsItsOwnDestination_ImmediatelyAfterTheProfile()
    {
        var window = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", "MainWindow.xaml"));
        var footer = Assert.Single(window.Descendants(Ui + "NavigationView.FooterMenuItems"));
        var profile = Assert.Single(footer.Elements(), element => (string?)element.Attribute("Tag") == "Profile");
        Assert.Equal("False", (string?)profile.Attribute("SelectsOnInvoked"));

        var about = Assert.Single(window.Descendants(Ui + "NavigationViewItem"), element => (string?)element.Attribute("Tag") == "About");
        Assert.Same(about, profile.ElementsAfterSelf().FirstOrDefault());
        Assert.True(Enum.TryParse<AppRoute>("About", out _));
        Assert.Equal("{x:Bind t:AppText.Get('granary.settings.nav.about')}", (string?)about.Attribute("Content"));
        Assert.Single(about.Descendants(Ui + "FontIcon"));
    }

    [Fact]
    public void TheStandalonePage_KeepsUpdatesAndReleaseNotesWithinReach()
    {
        var page = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", "Views", "AboutPage.xaml"));
        Assert.Equal(Ui + "Page", page.Root?.Name);
        var content = Assert.Single(page.Descendants(Ui + "ScrollViewer"));
        var commands = content.Descendants(Ui + "Button").Attributes("Command").Select(attribute => attribute.Value);
        Assert.Contains("{x:Bind ViewModel.Updates.CheckNowCommand}", commands);
        Assert.Contains("{x:Bind ViewModel.Updates.DownloadAndInstallCommand}", commands);
        Assert.Contains("{x:Bind ViewModel.Updates.RestartNowCommand}", commands);
        Assert.Equal("{x:Bind ViewModel.Updates.IsAutomatic, Mode=TwoWay}",
            (string?)Assert.Single(content.Descendants(Ui + "ToggleSwitch")).Attribute("IsOn"));
        Assert.Contains(content.Descendants(Ui + "ItemsRepeater"), item => (string?)item.Attribute("ItemsSource") == "{x:Bind ViewModel.Releases}");
    }
}
