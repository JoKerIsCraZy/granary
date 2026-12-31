using Granary.Core.ViewModels;

namespace Granary.Tests.Browse;

public sealed class BannerIndicatorFitTests
{
    private const double Buttons = 250;
    // The banner's margins at both sides and the air between More Info and the counter.
    private const double Taken = 48 + Buttons + BannerIndicatorFit.Gap + 48;

    [Theory]
    [InlineData(1500, 144, true)]
    [InlineData(Taken + 292, 144, true)]
    [InlineData(Taken + 291, 80, true)]
    [InlineData(Taken + 228, 80, true)]
    [InlineData(Taken + 227, 0, true)]
    [InlineData(Taken + 136, 0, true)]
    [InlineData(Taken + 135, 0, false)]
    [InlineData(200, 0, false)]
    public void WhatStandsBesideTheButtons_GrowsShorterWithTheBanner(double width, double rail, bool counter) =>
        Assert.Equal(new BannerIndicatorFit(rail, counter), BannerIndicatorFit.For(width, Buttons));

    [Fact]
    public void ASlideWithoutPlayLeavesTheIndicatorMoreRoom() =>
        Assert.Equal(new BannerIndicatorFit(144, true), BannerIndicatorFit.For(Taken + 200, Buttons - 100));
}
