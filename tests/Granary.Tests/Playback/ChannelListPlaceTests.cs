using Granary.Core.Playback;

namespace Granary.Tests.Playback;

public sealed class ChannelListPlaceTests
{
    [Theory]
    [InlineData(1920, 1080, 672)]
    [InlineData(1200, 800, 576)]
    [InlineData(600, 400, 320)]
    [InlineData(300, 200, 300)]
    public void OnAWideWindow_TheListStandsBesideThePicture(double width, double height, double list) =>
        Assert.Equal(new ChannelListPlace(list, height, IsSheet: false), ChannelListPlace.For(width, height));

    [Theory]
    [InlineData(768, 1024, 320)]
    [InlineData(900, 1600, 360)]
    [InlineData(1200, 1920, 416)]
    public void OnAnUprightWindow_ItIsNarrower(double width, double height, double list) =>
        Assert.Equal(new ChannelListPlace(list, height, IsSheet: false), ChannelListPlace.For(width, height));

    [Theory]
    [InlineData(480, 1000, 730)]
    [InlineData(640, 700, 448)]
    public void OnASmallUprightWindow_ItLiesUnderThePicture(double width, double height, double list) =>
        Assert.Equal(new ChannelListPlace(width, list, IsSheet: true), ChannelListPlace.For(width, height));
}
