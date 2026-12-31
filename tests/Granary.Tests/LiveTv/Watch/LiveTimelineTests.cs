using Granary.Core.LiveTv.Watch;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>The numbers of a live channel: where "live" is, how far behind the picture is, and which segment a place is in.</summary>
public sealed class LiveTimelineTests
{
    private const string Media = """
        #EXTM3U
        #EXT-X-VERSION:7
        #EXT-X-TARGETDURATION:4
        #EXT-X-SERVER-CONTROL:CAN-BLOCK-RELOAD=NO,HOLD-BACK=14.5
        #EXTINF:4.0,
        a.ts
        #EXTINF:2.5,Title
        b.ts
        #EXT-X-DISCONTINUITY
        #EXTINF:4,
        c.ts
        #EXTINF:4,
        d.ts
        """;

    [Fact]
    public void AMediaPlaylist_GivesItsSegmentsAndHowFarFromItsEndToPlay()
    {
        var playlist = LivePlaylist.Parse(Media)!;
        Assert.Equal([4, 2.5, 4, 4], playlist.Segments);
        Assert.Equal((4.0, 14.5), (playlist.TargetSeconds, playlist.HoldBackSeconds));
        Assert.Null(LivePlaylist.Variant(Media));
        Assert.Null(LivePlaylist.Parse("#EXTM3U"));
        Assert.Equal("v1/media.m3u8", LivePlaylist.Variant("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1\r\nv1/media.m3u8\r\n"));
    }

    [Theory]
    [InlineData(0, 1, 4)]
    [InlineData(7, 2, 8)]
    [InlineData(10, 3, 10.5)]
    [InlineData(400, 3, 10.5)]
    public void APlaceBehindTheEnd_IsTheNearestSegment_NeverTheOldest(double behind, int segments, double seconds) =>
        Assert.Equal((segments, seconds), LivePlaylist.Parse(Media)!.FromEnd(behind));

    [Fact]
    public void TheDistancesFromTheEnd_GrowWithTheSegments()
    {
        var two = LiveFollow.For(2, null);
        Assert.Equal((6.0, 12.0, 20.0), (two.Delay, two.FastAbove, two.Lost));
        var six = LiveFollow.For(6, null);
        Assert.Equal((18.0, 26.0, 34.0), (six.Delay, six.FastAbove, six.Lost));
        // The stream asks for more room: it sends in bursts.
        Assert.Equal(20, LiveFollow.For(2, 20).Delay);
        Assert.Equal(LiveFollow.Default, LiveFollow.For(double.NaN, 0));
        Assert.True(two.IsLost(25, loadedAhead: 0.5));
        Assert.False(two.IsLost(25, loadedAhead: 10));
        Assert.True(two.IsLost(100, loadedAhead: 10));
    }

    [Fact]
    public void TheEnd_MovesOnBetweenReadings_ButNotFarPastAStalledSource()
    {
        var edge = new LiveEdge();
        Assert.Null(edge.End(0));
        edge.Note(loadedEnd: 10, position: 2, now: 100);
        Assert.Equal(12, edge.End(102));
        Assert.Equal(14, edge.End(150));
        edge.Note(loadedEnd: 14, position: 6, now: 103);
        Assert.Equal(15, edge.End(104));

        // A load from far back has not read to the end yet: what the playlist said stays.
        edge.Reset();
        edge.Expect(300, 200);
        edge.Note(loadedEnd: 20, position: 0, now: 201);
        Assert.Equal(310, edge.End(210));
    }

    [Fact]
    public void TheTimeline_ShowsTheWindow_AndCannotBeMovedWithoutOne()
    {
        var place = LivePlace.Of(end: 1000, start: 700, at: 900, windowSeconds: 1800, delay: 6, segment: 2);
        Assert.Equal((702, 994), (place.Earliest, place.Live));
        var behind = LiveTimelineView.Of(place, isFollowing: false, 1800, 6);
        Assert.Equal(new LiveTimelineView(false, 94, 292, 1794, true, true, true), behind);
        Assert.Equal((true, 0.0, false), (LiveTimelineView.Of(place, true, 1800, 6) is var live && live.IsAtLive, live.Behind, live.CanForward));

        var fixedBar = LiveTimelineView.Of(LivePlace.Of(1000, 700, 990, 0, 6, 2), isFollowing: false, 0, 6);
        Assert.Equal((false, false, false), (fixedBar.IsSeekable, fixedBar.CanBack, fixedBar.CanForward));
        // A small wobble of the reading does not move a picture that plays.
        Assert.Equal(94, (behind with { Behind = 95 }).SteadiedBy(behind, isPlaying: true).Behind);
        Assert.Equal(97, (behind with { Behind = 97 }).SteadiedBy(behind, isPlaying: true).Behind);
    }

    [Fact]
    public void HowFarBehind_IsSaidInSecondsThenMinutes()
    {
        var view = new LiveTimelineView(false, 92, 300, 1800, true, true, true);
        Assert.Equal("−1:32", LiveText.BehindClock(view.Behind));
        Assert.Equal("At live", LiveText.Behind(LiveTimelineView.AtLive));
        Assert.Contains("12", LiveText.Behind(view with { Behind = 12 }));
        Assert.Contains("2", LiveText.Behind(view));
    }

    [Fact]
    public void AChannelWhoseHevcFailed_IsAskedForAsH264_AndTheHevcComesBackAfterItsRest()
    {
        var clock = new ManualTimeProvider();
        var marks = new LiveHevcMarks(clock);
        var refused = new LiveRefusal(LiveRefusalKind.StreamLimit, "source");
        Assert.Same(refused, marks.After("c1", refused, tookHevc: true));
        Assert.Null(marks.After("c1", new LiveRefusal(LiveRefusalKind.Error), tookHevc: true));
        Assert.True(marks.LeavesOut("c1"));
        clock.Advance(LiveHevcMarks.LeftOut);
        Assert.False(marks.LeavesOut("c1"));

        var until = clock.GetUtcNow().AddSeconds(30);
        Assert.Null(marks.After("c2", new LiveRefusal(LiveRefusalKind.Unavailable, RetryAt: until), tookHevc: true));
        // Without a conversion there is only the HEVC: the channel waits for it.
        Assert.Equal(new LiveRefusal(LiveRefusalKind.Unavailable, RetryAt: until, MayRetry: true),
            marks.After("c2", new LiveRefusal(LiveRefusalKind.Unsupported), tookHevc: false));

        marks.Failed("c3");
        clock.Advance(TimeSpan.FromDays(1));
        Assert.True(marks.LeavesOut("c3"));
    }
}
