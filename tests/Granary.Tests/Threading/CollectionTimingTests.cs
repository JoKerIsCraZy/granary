using Granary.Core.Threading;
using Granary.Tests.Fakes;

namespace Granary.Tests.Threading;

/// <summary>A full collection WinUI asks for holds the window, so it waits until the viewer does nothing.</summary>
public sealed class CollectionTimingTests
{
    private readonly ManualTimeProvider _time = new();
    private readonly CollectionTiming _timing;

    public CollectionTimingTests() => _timing = new CollectionTiming(_time);

    [Fact]
    public void NothingRuns_WhileNoCollectionIsDue()
    {
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.False(_timing.IsDue);
        Assert.Null(_timing.Take(TimeSpan.FromMinutes(5), isInFront: true));
    }

    [Fact]
    public void ACollection_WaitsWhileTheViewerScrolls()
    {
        _time.Advance(TimeSpan.FromMinutes(1));
        _timing.Ask();
        _time.Advance(TimeSpan.FromSeconds(10));

        Assert.Null(_timing.Take(TimeSpan.FromMilliseconds(80), isInFront: true));
        Assert.True(_timing.IsDue);
    }

    [Fact]
    public void ACollection_RunsOnceTheViewerRests()
    {
        _timing.Ask();
        _time.Advance(TimeSpan.FromSeconds(4));

        Assert.Equal(TimeSpan.FromSeconds(4), _timing.Take(CollectionTiming.Rest, isInFront: true));
        Assert.False(_timing.IsDue);
        Assert.Null(_timing.Take(TimeSpan.FromSeconds(10), isInFront: true));
    }

    [Fact]
    public void InputToAnotherWindow_DoesNotHoldItBack()
    {
        _timing.Ask();
        _time.Advance(CollectionTiming.Rest);

        Assert.NotNull(_timing.Take(TimeSpan.Zero, isInFront: false));
    }

    [Fact]
    public void AControllersPress_OrAPageThatOpened_HoldsItBack()
    {
        _time.Advance(TimeSpan.FromMinutes(1));
        _timing.Ask();
        _timing.Use();
        _time.Advance(TimeSpan.FromSeconds(1));

        // No mouse or key for a minute, but the page opened a second ago.
        Assert.Null(_timing.Take(TimeSpan.FromMinutes(1), isInFront: true));
        Assert.Null(_timing.Take(TimeSpan.FromMinutes(1), isInFront: false));

        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.NotNull(_timing.Take(TimeSpan.FromMinutes(1), isInFront: true));
    }

    [Fact]
    public void ACollectionThatWaitedLong_TakesAShortPause()
    {
        _timing.Ask();
        _time.Advance(CollectionTiming.Patience);

        Assert.Null(_timing.Take(CollectionTiming.ShortRest - TimeSpan.FromMilliseconds(1), isInFront: true));
        Assert.NotNull(_timing.Take(CollectionTiming.ShortRest, isInFront: true));
    }

    [Fact]
    public void ACollectionAskedForAgainAndAgain_TakesAShortPause()
    {
        _time.Advance(TimeSpan.FromMinutes(1));
        for (int ask = 1; ask < CollectionTiming.ManyAsks; ask++)
        {
            _timing.Ask();
        }
        Assert.Null(_timing.Take(CollectionTiming.ShortRest, isInFront: true));

        _timing.Ask();
        Assert.NotNull(_timing.Take(CollectionTiming.ShortRest, isInFront: true));

        // The count starts again with the next one.
        _timing.Ask();
        Assert.Null(_timing.Take(CollectionTiming.ShortRest, isInFront: true));
    }
}
