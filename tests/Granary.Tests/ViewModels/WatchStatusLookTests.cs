using Granary.Core.ViewModels.Cards;

namespace Granary.Tests.ViewModels;

public class WatchStatusLookTests
{
    // The web's bounds: 16 to 20 px for the check, 20 to 24 for the count with 11 to 13 px digits, 5 to 9 px from the edges.
    [Theory]
    [InlineData(100, 16, 20, 11, 5)]
    [InlineData(156, 17, 22, 13, 7)]
    [InlineData(185, 20, 24, 13, 8)]
    [InlineData(300, 20, 24, 13, 9)]
    public void APostersStatus_FollowsItsWidth_WithinBounds(double width, double check, double count, double font, double inset)
    {
        Assert.Equal(new WatchStatusLook(check, count, font, inset), WatchStatusLook.Of(width, width * 1.5, isWide: false));
    }

    [Theory]
    [InlineData(120, 18, 5)]
    [InlineData(168, 21, 8)]
    [InlineData(260, 24, 9)]
    public void AWideCardsCheck_FollowsItsHeight(double height, double check, double inset)
    {
        var look = WatchStatusLook.Of(height * 16 / 9, height, isWide: true);

        Assert.Equal((check, inset), (look.CheckDiameter, look.Inset));
    }

    // Past 1.35 times it would cover a small poster; smaller text than usual never shrinks it.
    [Theory]
    [InlineData(0.8, 20)]
    [InlineData(1.2, 24)]
    [InlineData(2.25, 27)]
    public void LargerText_MakesItLarger_ToALimit(double textScale, double check)
    {
        Assert.Equal(check, WatchStatusLook.Of(185, 277.5, isWide: false, textScale).CheckDiameter, 6);
    }
}
