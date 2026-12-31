using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Guide;

/// <summary>Which parts of the guide are read, and when (the web's <c>hooks/useGuideSheet.test.tsx</c>).</summary>
public sealed class GuideSheetTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 18, 4, 5, TimeSpan.Zero);

    private readonly ManualTimeProvider _clock = new(Now);
    private readonly LogSink _logs = new();
    private readonly FakeGuide _guide;
    private readonly GuideFrame _frame = GuideFrame.At(Now);
    private readonly List<int> _moves = [];
    private GuideSheet? _sheet;

    public GuideSheetTests() => _guide = new FakeGuide(_clock);

    private GuideSheet Sheet => _sheet!;

    public void Dispose() => _sheet?.Dispose();

    [Fact]
    public async Task ItOpens_OnOneRead()
    {
        await OpenAsync();

        Assert.Equal(["17:00+6h 0/50"], _guide.Asked);
        Assert.Equal(200, Sheet.Total);
        Assert.Equal("c7", Sheet.RowAt(7)!.Channel.Id);
        Assert.Equal(7, Sheet.PlaceOf("c7"));
        Assert.Null(Sheet.RowAt(50));
    }

    [Fact]
    public async Task OnceTheScreenIsIn_WhatIsAroundItIsReadAhead()
    {
        await OpenAsync();
        _guide.Asked.Clear();

        await WaitAsync(GuideSheet.Idle);
        await SettleAsync();

        Assert.Equal(["17:00+6h 50/50", "17:00+6h 100/50", "23:00+6h 0/50"], _guide.Asked);
    }

    [Fact]
    public async Task AViewOnTheMove_IsReadWhereItStops()
    {
        await OpenAsync();
        await WaitAsync(GuideSheet.Quiet);
        _guide.Asked.Clear();

        Sheet.See(View(), 60, 70);
        for (int row = 80; row <= 180; row += 20)
        {
            await WaitAsync(TimeSpan.FromMilliseconds(20));
            Sheet.See(View(), row, row + 10);
        }
        // The first look after a rest is read at once, and stopped as it leaves the screen.
        Assert.Equal(["17:00+6h 50/50"], _guide.Asked);

        await WaitAsync(GuideSheet.Rest);
        await SettleAsync();

        Assert.Equal(["17:00+6h 50/50", "17:00+6h 150/50"], _guide.Asked);
        Assert.Equal("c185", Sheet.RowAt(185)!.Channel.Id);
    }

    [Fact]
    public async Task WhileTheScrollBarIsHeld_ItWaitsLonger_AndIsReadAsItIsLetGo()
    {
        await OpenAsync();
        await WaitAsync(GuideSheet.Quiet);
        _guide.Asked.Clear();

        Sheet.SetDragging(true);
        Sheet.See(View(), 160, 170);
        await WaitAsync(GuideSheet.Rest);
        Assert.Empty(_guide.Asked);

        Sheet.SetDragging(false);
        Assert.Equal(["17:00+6h 150/50"], _guide.Asked);
        await SettleAsync();
    }

    [Fact]
    public async Task TimeReadBeside_IsDrawnAsOneRow()
    {
        await OpenAsync();
        await WaitAsync(GuideSheet.Quiet);

        Sheet.See(View(hours: 4), 0, 10);
        await SettleAsync();

        var row = Sheet.RowAt(0)!;
        Assert.Equal(new GuideSpan(_frame.Anchor, _frame.Anchor.AddHours(12)), row.Held);
        Assert.Equal(12, row.Cells.Count);
    }

    [Fact]
    public async Task AfterAJump_TheRowsStay_WhileTheirTimeIsRead()
    {
        await OpenAsync();
        await WaitAsync(GuideSheet.Quiet);
        _guide.Gate = new TaskCompletionSource();

        Sheet.See(View(hours: 48), 0, 10);

        Assert.Equal("c0", Sheet.RowAt(0)!.Channel.Id);
        Assert.False(Sheet.RowAt(0)!.Held.Overlaps(View(hours: 48)));
        Assert.True(Sheet.IsReading);

        _guide.Gate.SetResult();
        await SettleAsync();
        Assert.True(Sheet.RowAt(0)!.Held.Overlaps(View(hours: 48)));
    }

    [Fact]
    public async Task OpenedAtAChannelFurtherDown_TheRowsAroundItAreRead()
    {
        await OpenAsync(openRow: 120);

        Assert.Equal(["17:00+6h 100/50"], _guide.Asked);
        Assert.Equal("c120", Sheet.RowAt(120)!.Channel.Id);
    }

    [Fact]
    public async Task AFirstReadThatFails_IsTheGuides_UntilRetried()
    {
        _guide.Failures.Enqueue(new HttpRequestException("down"));

        await OpenAsync();

        Assert.IsType<HttpRequestException>(Sheet.Failure);
        Assert.Null(Sheet.Total);

        Sheet.Retry();
        await SettleAsync();

        Assert.Null(Sheet.Failure);
        Assert.Equal(200, Sheet.Total);
    }

    [Fact]
    public async Task APartThatFails_SaysSoWhereItIs_AndIsAskedOnlyWhenTold()
    {
        await OpenAsync();
        await WaitAsync(GuideSheet.Quiet);
        _guide.Failures.Enqueue(new HttpRequestException("down"));

        Sheet.See(View(), 60, 70);
        await SettleAsync();

        Assert.Null(Sheet.Failure);
        Assert.Equal(new GuideFailure(50, 100, _frame.SpanOf(0)), Assert.Single(Sheet.Failures()));
        _guide.Asked.Clear();
        await WaitAsync(TimeSpan.FromMinutes(1));
        Assert.DoesNotContain(_guide.Asked, asked => asked.EndsWith(" 50/50", StringComparison.Ordinal));

        Sheet.Retry();
        await SettleAsync();
        Assert.Empty(Sheet.Failures());
        Assert.NotNull(Sheet.RowAt(60));
    }

    [Fact]
    public async Task APartThatFailed_IsWell_OnceItWasReadAhead()
    {
        await OpenAsync();
        await WaitAsync(GuideSheet.Quiet);
        _guide.Failures.Enqueue(new HttpRequestException("down"));
        Sheet.See(View(), 60, 70);
        await SettleAsync();
        Assert.Single(Sheet.Failures());

        await WaitAsync(GuideSheet.Quiet);
        Sheet.See(View(), 0, 10);
        await WaitAsync(GuideSheet.Idle);
        await SettleAsync();
        await WaitAsync(GuideSheet.Quiet);
        Sheet.See(View(), 60, 70);
        await SettleAsync();

        Assert.NotNull(Sheet.RowAt(60));
        Assert.Empty(Sheet.Failures());
    }

    [Fact]
    public async Task AChangedLineup_KeepsTheViewerOnTheirChannel()
    {
        await OpenAsync();
        await WaitAsync(GuideSheet.Quiet);
        Sheet.See(View(), 60, 70);
        await SettleAsync();
        _guide.Asked.Clear();
        (_guide.Revision, _guide.LineupRevision, _guide.Added) = ("r2", "r2", 45);

        Sheet.CheckLineup();
        await SettleAsync();
        await WaitAsync(GuideSheet.StaleGap);
        await SettleAsync();

        Assert.Equal(["c60"], _guide.Sought);
        Assert.Equal([105], _moves);
        Assert.Contains("17:00+6h 100/50", _guide.Asked);
        Assert.Equal("c60", Sheet.RowAt(105)!.Channel.Id);
        Assert.Equal(245, Sheet.Total);
        // Rows of the last lineup are not drawn among those of the new one.
        Assert.Null(Sheet.RowAt(0));
    }

    [Fact]
    public async Task AtTheTopOfTheList_AChangedLineupIsJustReadAgain()
    {
        await OpenAsync();
        _guide.Asked.Clear();
        (_guide.Revision, _guide.LineupRevision, _guide.Added) = ("r2", "r2", 1);

        Sheet.CheckLineup();
        await WaitAsync(GuideSheet.StaleGap);
        await SettleAsync();

        Assert.Empty(_guide.Sought);
        Assert.Empty(_moves);
        Assert.Equal("17:00+6h 0/50", _guide.Asked[0]);
        Assert.Equal("new0", Sheet.RowAt(0)!.Channel.Id);
    }

    [Fact]
    public async Task ASearch_IsReadAgain_AndMoreOftenWhileTheIndexIsBuilt()
    {
        _guide.Count = 3;
        _guide.IsPartial = true;
        await OpenAsync(new TvFilter(Search: "news"));
        Assert.True(Sheet.IsPartial);
        _guide.Asked.Clear();
        _guide.IsPartial = false;

        await WaitAsync(GuideSheet.PartialSearchRefresh);
        await SettleAsync();
        Assert.Contains("17:00+6h 0/50", _guide.Asked);
        Assert.False(Sheet.IsPartial);
        _guide.Asked.Clear();

        await WaitAsync(GuideSheet.PartialSearchRefresh);
        Assert.DoesNotContain("17:00+6h 0/50", _guide.Asked);
        await WaitAsync(GuideSheet.SearchRefresh);
        await SettleAsync();
        Assert.Contains("17:00+6h 0/50", _guide.Asked);
    }

    [Fact]
    public async Task WhatCameOntoTheScreen_IsReadBeforeWhatLeftIt()
    {
        await OpenAsync();
        await WaitAsync(GuideSheet.Quiet);
        _guide.Gate = new TaskCompletionSource();
        Sheet.See(View(4.5), 60, 110);
        await WaitAsync(GuideSheet.Quiet);
        _guide.Asked.Clear();

        // Four reads are on their way, as many as there may be; two of them are for rows further up now.
        Sheet.See(View(4.5), 110, 160);

        Assert.Equal(["17:00+6h 150/50", "23:00+6h 150/50"], _guide.Asked);
        _guide.Gate.SetResult();
        await SettleAsync();
        Assert.NotNull(Sheet.RowAt(160));
    }

    [Fact]
    public async Task WhereASearchHasTwoOrdersSideBySide_TheRowsAreThoseOfTheTimeLookedAt()
    {
        _guide.Count = 3;
        _guide.SearchRevision = "a";
        await OpenAsync(new TvFilter(Search: "news"));
        await WaitAsync(GuideSheet.Quiet);
        _guide.Instead.Enqueue(() =>
        {
            var page = _guide.Page(_frame.SpanOf(1), 0, 50);
            return page with { SearchRevision = "b", Items = [page.Items[2]] };
        });
        _guide.Instead.Enqueue(() =>
        {
            // The hours before are read again for it, and have yet another order: the later ones are the old ones now.
            _guide.Gate = new TaskCompletionSource();
            return _guide.Page(_frame.SpanOf(0), 0, 50) with { SearchRevision = "c" };
        });
        Sheet.See(View(4.5), 0, 2);
        await WaitAsync(TimeSpan.Zero);
        Assert.Empty(_guide.Instead);
        Assert.Equal(("c0", "c1"), (Sheet.RowAt(0)?.Channel.Id, Sheet.RowAt(1)?.Channel.Id));

        await WaitAsync(GuideSheet.Quiet);
        Sheet.See(View(6.25), 0, 2);

        Assert.Equal(("c2", null), (Sheet.RowAt(0)?.Channel.Id, Sheet.RowAt(1)?.Channel.Id));
    }

    [Fact]
    public async Task WhatIsOnNow_IsReadAgain_EveryFewMinutes()
    {
        await OpenAsync();
        await WaitAsync(GuideSheet.Idle);
        await SettleAsync();
        _guide.Asked.Clear();

        await WaitAsync(GuideSheet.NowRefresh);
        await SettleAsync();

        Assert.Equal(["17:00+6h 0/50"], _guide.Asked);
    }

    [Fact]
    public async Task OutOfSight_NothingIsRead_AndBackItCatchesUp()
    {
        await OpenAsync();
        Sheet.SetActive(false);
        _guide.Asked.Clear();

        Sheet.Invalidate();
        await WaitAsync(TimeSpan.FromMinutes(20));
        Assert.Empty(_guide.Asked);

        Sheet.SetActive(true);
        await SettleAsync();
        Assert.Equal("17:00+6h 0/50", _guide.Asked[0]);
    }

    [Fact]
    public async Task OnlySoManyBlocksAreKept()
    {
        _guide.Count = 50 * 90;
        await OpenAsync();
        for (int block = 1; block < 80; block++)
        {
            await WaitAsync(GuideSheet.Quiet);
            Sheet.See(View(), block * 50, (block * 50) + 10);
            await SettleAsync();
        }

        Assert.Null(Sheet.RowAt(0));
        Assert.NotNull(Sheet.RowAt(79 * 50));
        Assert.NotNull(Sheet.RowAt(60 * 50));
    }

    private GuideSpan View(double hours = 0.5) => new(_frame.Anchor.AddHours(hours), _frame.Anchor.AddHours(hours + 3));

    private async Task OpenAsync(TvFilter? filter = null, int? openRow = null)
    {
        _sheet = new GuideSheet(_guide, filter ?? TvFilter.All, _frame, View(), openRow, _clock, new ImmediateDispatcher(), _logs.For<GuideSheet>());
        _sheet.Moved += (_, row) => _moves.Add(row);
        _sheet.Start();
        await SettleAsync();
    }

    private async Task WaitAsync(TimeSpan time)
    {
        _clock.Advance(time);
        await Task.Yield();
    }

    // Reads that end can start others.
    private async Task SettleAsync()
    {
        for (int round = 0; round < 5; round++)
        {
            await Sheet.Reading;
            await Task.Yield();
        }
    }
}
