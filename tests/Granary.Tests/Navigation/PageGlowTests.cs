using System.Xml.Linq;
using Granary.Core.Abstractions;
using Granary.Core.Navigation;

namespace Granary.Tests.Navigation;

/// <summary>The web's ShellGlow stays behind the page while its content scrolls.</summary>
public sealed class PageGlowTests
{
    private static readonly XName Name = XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml");

    [Fact]
    public void AdminAndSettings_UseTheSameGlowAsOtherSignedInPages()
    {
        foreach (var route in Enum.GetValues<AppRoute>())
        {
            Assert.Equal(0, PageGlow.Opacity(route, signedIn: false));
        }
        Assert.Equal(0, PageGlow.Opacity(null, signedIn: true));
        Assert.Equal(0.08, PageGlow.Opacity(AppRoute.Admin, signedIn: true));
        Assert.Equal(0.08, PageGlow.Opacity(AppRoute.Settings, signedIn: true));
        Assert.Equal(0.08, PageGlow.Opacity(AppRoute.Home, signedIn: true));
        Assert.Equal(0.08, PageGlow.Opacity(AppRoute.Library, signedIn: true));
        Assert.Equal(0.08, PageGlow.Opacity(AppRoute.Collection, signedIn: true));
        Assert.Equal(0.08, PageGlow.Opacity(AppRoute.WatchPartyRoom, signedIn: true));
    }

    [Fact]
    public void PagesInTheSidebar_ReceiveTheGlowWithoutOptingIn()
    {
        var tags = Markup("MainWindow.xaml").Descendants().Where(element => element.Name.LocalName == "NavigationViewItem")
            .Select(element => (string?)element.Attribute("Tag")).OfType<string>().Where(tag => tag != "Profile").ToList();

        Assert.NotEmpty(tags);
        foreach (string tag in tags)
        {
            var route = Enum.Parse<AppRoute>(tag.Split(':')[0]);
            Assert.Equal(0.08, PageGlow.Opacity(route, signedIn: true));
        }
    }

    [Theory]
    [InlineData(AppRoute.Servers)]
    [InlineData(AppRoute.AddServer)]
    [InlineData(AppRoute.SignIn)]
    [InlineData(AppRoute.ChangePassword)]
    [InlineData(AppRoute.ProfilePicker)]
    [InlineData(AppRoute.Player)]
    [InlineData(AppRoute.Reader)]
    [InlineData(AppRoute.PluginApp)]
    [InlineData(AppRoute.Item)]
    [InlineData(AppRoute.Title)]
    [InlineData(AppRoute.BoxSet)]
    public void PagesWithTheirOwnBackground_NeverDrawASecondOne(AppRoute route) =>
        Assert.Equal(0, PageGlow.Opacity(route, signedIn: true));

    [Fact]
    public void TheWindowDrawsOneGlowBehindTheFrameAndThePagesItKeeps()
    {
        var window = Markup("MainWindow.xaml");
        var stage = window.Descendants().Single(element => (string?)element.Attribute(Name) == "Stage");
        var frame = stage.Elements().Single(element => (string?)element.Attribute(Name) == "ContentFrame");
        var glow = Assert.Single(frame.ElementsBeforeSelf(), element => (string?)element.Attribute(Name) == "ShellGlow");

        Assert.Equal("Top", (string?)glow.Attribute("VerticalAlignment"));
        Assert.Equal("280", (string?)glow.Attribute("Height"));
        Assert.Equal("False", (string?)glow.Attribute("IsHitTestVisible"));
        Assert.Equal("Raw", (string?)glow.Attribute("AutomationProperties.AccessibilityView"));
        Assert.Equal("Collapsed", (string?)glow.Attribute("Visibility"));
        Assert.Single(glow.DescendantsAndSelf(), element => (string?)element.Attribute("Background") == "{StaticResource SiloPageGlowBrush}");
        var edge = Assert.Single(glow.Elements(), element => (string?)element.Attribute(Name) == "GlowEdge");
        Assert.Equal("256", (string?)edge.Attribute("Width"));
        Assert.Equal("Right", (string?)edge.Attribute("HorizontalAlignment"));
        Assert.DoesNotContain(RepositoryFiles.Under("src/Granary.App/Views", "*.xaml"),
            file => File.ReadAllText(file).Contains("SiloPageGlowBrush", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("LiveTvPage")]
    [InlineData("CalendarPage")]
    [InlineData("CollectionEditorPage")]
    [InlineData("SettingsPage")]
    [InlineData("AdminPage")]
    public void APageWithItsOwnLayout_LeavesTheGlowVisible(string name)
    {
        var page = Markup($"Views/{name}.xaml");
        var content = page.Elements().Single(element => !element.Name.LocalName.Contains('.'));

        Assert.True(IsClear(page), name);
        Assert.True(IsClear(content), name);
    }

    [Fact]
    public void Search_LeavesTheGlowVisibleUntilThereIsArtwork()
    {
        var backdrop = Markup("Controls/FocusBackdrop.xaml");
        Assert.Equal("Collapsed", (string?)backdrop.Elements().Single().Attribute("Visibility"));
    }

    private static bool IsClear(XElement element) => (string?)element.Attribute("Background") is null or "Transparent";

    private static XElement Markup(string file) => XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", file)).Root!;
}
