using Granary.Core.Artwork;
using Granary.Core.ViewModels.LiveTv.Guide;

namespace Granary.Tests.LiveTv.Guide;

/// <summary>The lines over the guide's time without listings: a piece of them is drawn, and nobody can tell.</summary>
public sealed class GuideHatchTests
{
    private const double Screen = 1300;
    private const double Height = 59;

    // All sixteen days of a channel without listings.
    private const double Schedule = 16 * 24 * 60 * GuideGridViewModel.PerMinute;

    /// <summary>Half an hour, a few hours, as much as the screen shows, and days.</summary>
    public static TheoryData<double, double> Cells => new()
    {
        { 0, 150 }, { 395, 545 }, { 1005, 2205 }, { 700, 700 + Screen }, { 250, 250 + Screen + 1 }, { 0, Schedule }, { 12_345.5, 71_002 },
    };

    [Theory]
    [MemberData(nameof(Cells))]
    public void WhatIsOnScreenOfACell_IsHatched_WhereverTheGridIs(double left, double right)
    {
        foreach (double at in Scroll(left - Screen - 50, right + 50))
        {
            var hatch = GuideHatch.Of(left, right, at, Screen);

            var (from, to) = (Math.Max(left, at), Math.Min(right, at + Screen));
            if (from < to)
            {
                Assert.True(hatch.Left <= from && hatch.Left + hatch.Width >= to, $"{hatch} at {at}");
            }
        }
    }

    [Fact]
    public void DaysWithoutListings_AreDrawnHardlyWiderThanTheScreen()
    {
        Assert.All(Scroll(0, Schedule), at => Assert.InRange(GuideHatch.Of(0, Schedule, at, Screen).Width, Screen, Screen + (2 * GuideHatch.Step)));
    }

    // Another width or height draws the lines anew, which takes longer than moving them.
    [Theory]
    [MemberData(nameof(Cells))]
    public void AScroll_OnlyMovesTheLines(double left, double right)
    {
        var widths = Scroll(left - Screen, right).Select(at => GuideHatch.Of(left, right, at, Screen).Width).Distinct();

        Assert.Single(widths);
    }

    [Fact]
    public void AnotherLongCellInItsPlace_TakesTheLinesAsTheyAre()
    {
        Assert.Equal(GuideHatch.Of(0, Schedule, 5000, Screen).Width, GuideHatch.Of(4711, 9000, 5000, Screen).Width);
    }

    [Fact]
    public void TheLines_StandStill_WhileTheGridScrolls()
    {
        double first = LineNear(GuideHatch.Of(0, Schedule, 0, Screen), 600);

        foreach (double at in Scroll(0, Schedule))
        {
            double line = LineNear(GuideHatch.Of(0, Schedule, at, Screen), at + 600);

            // A whole number of lines further on.
            double lines = (line - first) / (GuideHatch.Period * Math.Sqrt(2));
            Assert.Equal(Math.Round(lines), lines, 1e-6);
        }
    }

    // A channel without listings is one cell, which grows to the left as earlier time is read.
    [Fact]
    public void TheLines_StandStill_WhenACellBeginsEarlier()
    {
        Assert.Equal(LineNear(GuideHatch.Of(9000, 30_000, 9100, Screen), 9700), LineNear(GuideHatch.Of(7200, 30_000, 9100, Screen), 9700), 1e-6);
    }

    // Moved by a part of a pixel, the lines would be drawn softer or sharper with each move.
    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2)]
    [InlineData(2.25)]
    [InlineData(3)]
    public void TheLines_MoveByWholePixels(double scale)
    {
        Assert.True(double.IsInteger(GuideHatch.Step * scale));
        Assert.All(Scroll(0, Schedule), at => Assert.True(double.IsInteger(GuideHatch.Of(0, Schedule, at, Screen).Left * scale)));
    }

    [Fact]
    public void TheLines_AreAsFarApartAsTheWebs()
    {
        // repeating-linear-gradient(135deg, transparent 0 7px, var(--border) 7px 8px)
        Assert.Equal(8, GuideHatch.Period, 0.001);
        Assert.Equal((7, 8), (GuideHatch.From, GuideHatch.To));
    }

    [Theory]
    [InlineData(100, 100, 0, 1300)]
    [InlineData(100, 50, 0, 1300)]
    [InlineData(0, 100, 0, 0)]
    public void WithoutRoom_ThereIsNone(double left, double right, double from, double width)
    {
        Assert.Equal(0, GuideHatch.Of(left, right, from, width).Width);
    }

    // Steps of no round number, over a long way as with the jumps of the time buttons.
    private static IEnumerable<double> Scroll(double from, double to)
    {
        double step = Math.Max(7.3, (to - from) / 4000);
        for (double at = from; at <= to; at += step)
        {
            yield return at;
        }
    }

    // Where on the lanes the nearest line crosses the cell's upper edge.
    private static double LineNear(GuideHatch hatch, double x) =>
        HatchLines.Of(hatch.Width, Height, GuideHatch.From, GuideHatch.To, GuideHatch.Period).Select(line => hatch.Left + line.X1 + line.Y1).MinBy(at => Math.Abs(at - x));
}
