using Granary.Core.ViewModels.Detail;

namespace Granary.Tests.Browse;

/// <summary>Five stars with half stars over Silo's 1 to 10, as the web's <c>StarRating.test.tsx</c> clicks and drags them.</summary>
public sealed class RatingScoreTests
{
    [Theory]
    [InlineData(0, new[] { 0, 0, 0, 0, 0.0 })]
    [InlineData(1, new[] { 0.5, 0, 0, 0, 0 })]
    [InlineData(7, new[] { 1, 1, 1, 0.5, 0 })]
    [InlineData(10, new[] { 1, 1, 1, 1, 1.0 })]
    public void ARating_FillsTheStarsByHalves(int score, double[] fills) =>
        Assert.Equal(fills, Enumerable.Range(1, RatingScore.StarCount).Select(star => RatingScore.Fill(star, score)));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(7, 4)]
    [InlineData(8, 4)]
    [InlineData(10, 5)]
    public void ARating_EndsInAStar(int score, int star) => Assert.Equal(star, RatingScore.StarOf(score));

    [Fact]
    public void AHalfStar_IsReadAsOne() => Assert.Equal(3.5m, RatingScore.Stars(7));

    [Theory]
    [InlineData(3, 0, 6)]
    [InlineData(5, 6, 10)]
    // The star that is set clears the rating.
    [InlineData(3, 6, 0)]
    // A star that is only half set is filled.
    [InlineData(4, 7, 8)]
    public void AClick_FillsTheStarOrClears(int star, int current, int expected) =>
        Assert.Equal(expected, RatingScore.Clicked(star, current));

    [Fact]
    public void OkOnAStar_TakesItWholeThenHalfThenNone()
    {
        int whole = RatingScore.Pressed(4, 3);
        int half = RatingScore.Pressed(4, whole);
        int none = RatingScore.Pressed(4, half);

        Assert.Equal([8, 7, 0], [whole, half, none]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0.49, 1)]
    [InlineData(0.5, 2)]
    [InlineData(3.2, 7)]
    [InlineData(4.99, 10)]
    // Past either end the drag keeps the nearest half star.
    [InlineData(-2, 1)]
    [InlineData(7, 10)]
    public void ADrag_SetsTheHalfStarUnderIt(double position, int expected) =>
        Assert.Equal(expected, RatingScore.Dragged(position));
}
