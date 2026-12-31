using Granary.Core.LiveTv.Watch;
using Granary.Core.ViewModels.LiveTv;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>The channel list beside the picture: when it opens, and what a pick does.</summary>
public sealed class ChannelWatchListTests : IDisposable
{
    private readonly WatchHarness _tv = new();
    private readonly ChannelWatchViewModel _watch;

    public ChannelWatchListTests()
    {
        _watch = _tv.Open("c3");
        _tv.ShowLivePicture();
    }

    public void Dispose()
    {
        _watch.Dispose();
        _tv.Dispose();
    }

    [Fact]
    public async Task TheList_OpensOnTheChannelThatPlays_AndAPickGoesThere()
    {
        Assert.True(_watch.HasChannels);

        _watch.OpenListCommand.Execute(null);
        var list = _watch.List!;
        await list.List.Reading;
        Assert.True(_watch.IsListOpen);
        Assert.Equal("c3", list.List.Active!.Id);
        list.List.Rows.Single(row => row.Id == "c7").PickCommand.Execute(null);

        Assert.False(_watch.IsListOpen);
        Assert.Equal("c7", _watch.ChannelId);
    }

    [Fact]
    public async Task PickingTheChannelThatPlays_OnlyClosesTheList()
    {
        _watch.OpenListCommand.Execute(null);
        await _watch.List!.List.Reading;

        _watch.List.List.Active!.PickCommand.Execute(null);

        Assert.False(_watch.IsListOpen);
        Assert.Single(_tv.Tuned);
    }

    [Fact]
    public async Task ADigitTypedWhileWatching_OpensTheListOnThatNumber()
    {
        Assert.False(_watch.OpenListAt('x'));

        Assert.True(_watch.OpenListAt('9'));
        await _watch.List!.List.Reading;

        Assert.Equal("9", _watch.List.TypedNumber);
        Assert.Equal("c9", _watch.List.List.Active!.Id);
        Assert.False(_watch.OpenListAt('1'));
    }

    [Fact]
    public void TheGuide_ClosesTheList_AndTheChannelPlaysOn()
    {
        _watch.OpenListCommand.Execute(null);

        _watch.OpenGuideCommand.Execute(null);

        Assert.False(_watch.IsListOpen);
        Assert.Null(Assert.Single(_tv.Player.Guides).ChannelId);
        Assert.Equal((0, "c3"), (_tv.Player.Closed, _watch.ChannelId));
    }

    // The minimized player has room for one line about the channel.
    [Fact]
    public void AChannelPickedInTheGuide_PlaysInThePlayerThatIsThere()
    {
        Assert.Equal("Program 3", _watch.Doing);

        _watch.Pick("c7");

        Assert.Equal(("c7", _watch.Cover!.Status), (_watch.ChannelId, _watch.Doing));
        Assert.NotEqual("", _watch.Doing);
        _tv.ShowLivePicture();
        Assert.Equal("Program 7", _watch.Doing);
    }

    [Fact]
    public void AnotherChannel_ClosesTheList()
    {
        _watch.OpenListCommand.Execute(null);

        _watch.Step(isUp: true);

        Assert.Equal("c4", _watch.ChannelId);
        Assert.False(_watch.IsListOpen);
        Assert.False(_watch.CloseList());
    }

    [Fact]
    public void AnEmptyLineup_HasNoList()
    {
        using var tv = new WatchHarness();
        tv.Lineup.Count = 0;
        using var watch = tv.Open("c3");

        Assert.False(watch.HasChannels);
        Assert.False(watch.OpenListCommand.CanExecute(null));
        Assert.False(watch.OpenListAt('1'));
    }
}
