using Granary.Core.Navigation;

namespace Granary.Tests.Browse;

public sealed class DetailHeroLayoutTests
{
    [Theory]
    [InlineData(900, false, 648)]
    [InlineData(1552, false, 704)]
    [InlineData(1000, true, 580)]
    [InlineData(500, true, 384)]
    [InlineData(2000, true, 704)]
    [InlineData(double.NaN, false, 0)]
    [InlineData(double.NaN, true, 384)]
    public void TheHead_IsAShareOfThePage(double page, bool isSeries, double height) =>
        Assert.Equal(height, DetailHeroLayout.MinHeight(page, isSeries), 6);

    [Fact]
    public void AMoviesTitle_HasOneSize_AndAnyNumberOfLines()
    {
        var wide = Assert.Single(DetailHeroLayout.TitleSteps(isSeries: false, isEpisode: false, isNarrow: false));
        var narrow = Assert.Single(DetailHeroLayout.TitleSteps(isSeries: false, isEpisode: false, isNarrow: true));

        Assert.Equal((72, 0), (wide.FontSize, wide.MaxLines));
        Assert.Equal((48, 0), (narrow.FontSize, narrow.MaxLines));
        Assert.True(wide.Fits(5000));
    }

    [Theory]
    [InlineData(true, false, new double[] { 72, 60, 48 })]
    [InlineData(false, true, new double[] { 36, 30, 24 })]
    public void ASeriesTitle_StepsDownUntilItFits(bool isSeries, bool isEpisode, double[] sizes)
    {
        var steps = DetailHeroLayout.TitleSteps(isSeries, isEpisode, isNarrow: false);

        Assert.Equal(sizes, steps.Select(s => s.FontSize));
        Assert.Equal([2, 2, 3], steps.Select(s => s.MaxLines));
        Assert.True(steps[0].Fits(steps[0].LineHeight * 2));
        Assert.False(steps[0].Fits(steps[0].LineHeight * 3));
        var narrow = Assert.Single(DetailHeroLayout.TitleSteps(isSeries, isEpisode, isNarrow: true));
        Assert.Equal((30, 3), (narrow.FontSize, narrow.MaxLines));
    }
}
