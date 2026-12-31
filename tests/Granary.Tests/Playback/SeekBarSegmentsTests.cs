using Granary.Core.Playback;

namespace Granary.Tests.Playback;

/// <summary>The seek bar cut where chapters start, as the web masks its track.</summary>
public sealed class SeekBarSegmentsTests
{
    [Fact]
    public void WithoutChapters_TheBarIsOnePiece()
    {
        Assert.Equal([new SeekBarSegment(0, 500)], SeekBarSegments.Of([], 100, 500));
        Assert.Equal([new SeekBarSegment(0, 500)], SeekBarSegments.Of([10], 0, 500));
        Assert.Empty(SeekBarSegments.Of([10], 100, 0));
    }

    [Fact]
    public void EachChapterStart_LeavesAGapOfTwoPixels()
    {
        Assert.Equal([new(0, 99), new(101, 249), new(251, 500)], SeekBarSegments.Of([50, 20], 100, 500));
    }

    [Fact]
    public void AStartAtTheVeryBeginningOrEnd_CutsNothing() =>
        Assert.Equal([new SeekBarSegment(0, 1000)], SeekBarSegments.Of([0, 0.5, 99.5, 100, 120], 100, 1000));

    [Fact]
    public void TwoStartsWithinAGap_LeaveNoPieceBetweenThem()
    {
        var segments = SeekBarSegments.Of([50, 50.1], 100, 500);

        Assert.Equal(2, segments.Count);
        Assert.Equal(new(0, 249), segments[0]);
        Assert.Equal(251.5, segments[1].Start, 6);
    }

    [Fact]
    public void WhatOfAPieceHasPlayed_IsItsPartBeforeThePosition()
    {
        var piece = new SeekBarSegment(100, 200);

        Assert.Equal(new SeekBarSegment(100, 150), SeekBarSegments.Within(piece, 0, 150));
        Assert.Equal(piece, SeekBarSegments.Within(piece, 0, 400));
        Assert.Null(SeekBarSegments.Within(piece, 0, 100));
        Assert.Null(SeekBarSegments.Within(piece, 200, 300));
    }
}
