using System.Xml.Linq;
using Granary.Core.Navigation;

namespace Granary.Tests.Navigation;

public sealed class PlayerDockLayoutTests
{
    [Fact]
    public void TheUpdateActions_ClearTheMinimizedPlayer_EvenWhenThePageReservesItsOwnSpace()
    {
        var dock = new PlayerDockLayout(IsDocked: true);

        Assert.Equal(116, dock.Reserved);
        Assert.Equal(24, dock.UpdateBottom - dock.Reserved);
        Assert.True(dock.UpdateBottom > PlayerDockLayout.Height + PlayerDockLayout.Inset);
    }

    [Fact]
    public void ClosingOrExpandingThePlayer_RestoresTheUsualCorner()
    {
        var free = new PlayerDockLayout(IsDocked: false);

        Assert.Equal(0, free.Reserved);
        Assert.Equal(24, free.UpdateBottom);
    }

    [Fact]
    public void BothActions_MoveWithTheWindowNotice_AndStayBehindFullScreenPlayback()
    {
        var window = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", "MainWindow.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var notice = Assert.Single(window.Descendants(), element => (string?)element.Attribute(x + "Name") == "UpdateNotice");
        Assert.Equal("Bottom", (string?)notice.Attribute("VerticalAlignment"));
        Assert.Equal("Right", (string?)notice.Attribute("HorizontalAlignment"));
        Assert.Null(notice.Attribute("Margin"));
        Assert.Contains(notice.ElementsAfterSelf(), element => (string?)element.Attribute(x + "Name") == "PlayerHost");
        var commands = notice.Descendants().Attributes("Command").Select(attribute => attribute.Value);
        Assert.Contains("{x:Bind Updates.RestartNowCommand}", commands);
        Assert.Contains("{x:Bind Updates.LaterCommand}", commands);
    }
}
