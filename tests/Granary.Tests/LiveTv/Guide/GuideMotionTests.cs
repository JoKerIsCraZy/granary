using Granary.Core.ViewModels.LiveTv.Guide;

namespace Granary.Tests.LiveTv.Guide;

/// <summary>Pulling the guide with the mouse (the web's <c>guidePan.test.ts</c>).</summary>
public sealed class GuideMotionTests
{
    private readonly GuidePull _pull = new(new GuidePoint(100, 100), TimeSpan.Zero);

    [Fact]
    public void APressThatHardlyMoves_IsAClick()
    {
        Assert.Equal(default, _pull.Move(new GuidePoint(103, 102), Ms(10)));

        Assert.False(_pull.IsPulling);
        Assert.Null(_pull.Release(Ms(20)));
    }

    [Fact]
    public void TheGuideGoesWithTheMouse()
    {
        Assert.Equal(new GuidePoint(-10, 0), _pull.Move(new GuidePoint(110, 100), Ms(20)));
        // Once pulled, small moves count too.
        Assert.Equal(new GuidePoint(-2, 1), _pull.Move(new GuidePoint(102, 99), Ms(40)));
        Assert.True(_pull.IsPulling);
    }

    [Fact]
    public void LetGoInMotion_ItRunsOnInTheSameDirection_AndSlowsDown()
    {
        _pull.Move(new GuidePoint(60, 100), Ms(40));
        _pull.Move(new GuidePoint(20, 100), Ms(80));

        var glide = _pull.Release(Ms(80))!;

        // One pixel a millisecond: 300 ms, a third of the way that speed would make.
        Assert.Equal((TimeSpan.FromMilliseconds(300), 100.0, 0.0), (glide.Duration, Math.Round(glide.Way.X, 6), glide.Way.Y));
        Assert.True(glide.At(Ms(100)).X > 100 / 3.0);
        Assert.False(glide.IsOver(Ms(299)));
        Assert.True(glide.IsOver(Ms(300)));
        Assert.Equal(glide.Way, glide.At(Ms(400)));
    }

    [Fact]
    public void APauseBeforeLettingGo_LeavesItWhereItIs()
    {
        _pull.Move(new GuidePoint(20, 100), Ms(40));

        Assert.Null(_pull.Release(Ms(120)));
    }

    [Fact]
    public void ASlowPull_StopsWithTheMouse()
    {
        _pull.Move(new GuidePoint(95, 100), Ms(70));

        Assert.Null(_pull.Release(Ms(75)));
    }

    [Fact]
    public void AMouseThatTurnsBack_IsMeasuredFromTheTurn()
    {
        _pull.Move(new GuidePoint(60, 100), Ms(20));
        _pull.Move(new GuidePoint(20, 100), Ms(40));
        _pull.Move(new GuidePoint(60, 100), Ms(60));
        _pull.Move(new GuidePoint(100, 100), Ms(80));

        Assert.True(_pull.Release(Ms(80))!.Way.X < 0);
    }

    [Fact]
    public void AFlick_IsMadeFaster_UpToALimit()
    {
        _pull.Move(new GuidePoint(-1100, 100), Ms(40));

        var glide = _pull.Release(Ms(40))!;

        Assert.Equal((480.0, 960.0), (glide.Duration.TotalMilliseconds, Math.Round(glide.Way.Length, 6)));
    }

    private static TimeSpan Ms(double time) => TimeSpan.FromMilliseconds(time);
}
