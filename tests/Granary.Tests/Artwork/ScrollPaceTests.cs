using Granary.Core.Artwork;

namespace Granary.Tests.Artwork;

public sealed class ScrollPaceTests
{
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    [Theory]
    // A window 1,600 wide shows 8 posters in a row, an ultrawide one 18.
    [InlineData(1600, 5000, false)]
    [InlineData(1600, 9000, true)]
    [InlineData(3500, 2500, false)]
    [InlineData(3500, 4000, true)]
    public void AWideWindow_IsFastAtALowerSpeed(double width, double speed, bool isFast)
    {
        var pace = new ScrollPace();

        Scroll(pace, frames: 30, down: speed * Frame.TotalSeconds, width: width);

        Assert.Equal(isFast, pace.IsFast);
    }

    [Fact]
    public void ARowPagedSideways_KeepsItsArtwork()
    {
        var pace = new ScrollPace();

        for (int i = 0; i < 20; i++)
        {
            pace.Move(across: 180, down: 0, viewWidth: 3500, viewHeight: 330, Frame);
        }

        Assert.False(pace.IsFast);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void AFastScroll_IsFastBothWays_AndNoLongerOnceItSlowsDown(int direction)
    {
        var pace = new ScrollPace();
        Scroll(pace, frames: 30, down: direction * 120, width: 3500);
        Assert.True(pace.IsFast);

        Scroll(pace, frames: 10, down: direction * 10, width: 3500);

        Assert.False(pace.IsFast);
    }

    [Fact]
    public void AJumpAfterARest_CountsInFull()
    {
        var pace = new ScrollPace();

        pace.Move(across: 0, down: 40_000, viewWidth: 1600, viewHeight: 1400, TimeSpan.FromSeconds(2));

        Assert.True(pace.IsFast);
    }

    [Fact]
    public void AViewAtRest_IsNotFast()
    {
        var pace = new ScrollPace();
        Scroll(pace, frames: 30, down: 200, width: 3500);

        pace.Stop();

        Assert.False(pace.IsFast);
    }

    private static void Scroll(ScrollPace pace, int frames, double down, double width)
    {
        for (int i = 0; i < frames; i++)
        {
            pace.Move(across: 0, down, width, viewHeight: 1400, Frame);
        }
    }
}
