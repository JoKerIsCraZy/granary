using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.ViewModels.LiveTv.Guide;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Guide;

/// <summary>Where the guide's grid stands and where the keyboard goes in it (the web's <c>GuideGrid.test.tsx</c> and its neighbours).</summary>
public sealed class GuideGridTests : IDisposable, IGuideGridHost
{
    // Two hours of lanes and five rows beside the column of channels.
    private const double Width = GuideGridViewModel.UsualColumn + 600;
    private const double Height = 5 * 76;

    private static readonly DateTimeOffset Start = new(2026, 1, 2, 18, 4, 5, TimeSpan.Zero);

    private readonly ManualTimeProvider _clock = new(Start);
    private readonly LogSink _logs = new();
    private readonly FakeGuide _guide;
    private readonly GuideFrame _frame = GuideFrame.At(Start);
    private readonly GuideGridViewModel _grid;
    private readonly List<string> _picked = [];
    private readonly List<string> _done = [];
    private GuideSheet? _sheet;

    public GuideGridTests()
    {
        _guide = new FakeGuide(_clock);
        _grid = new GuideGridViewModel(this);
        _grid.Begin(_frame.Span);
        _grid.Resize(Width, Height);
    }

    public DateTimeOffset Now => _clock.GetUtcNow();

    TvZone IGuideGridHost.Zone => TvZone.Find("UTC")!;

    Uri IGuideGridHost.Server => new("https://silo.example/");

    void IGuideGridHost.OnViewed(GuideSpan view)
    {
    }

    void IGuideGridHost.OnMeasured()
    {
    }

    void IGuideGridHost.Pick(GuideRow row, GuideCell cell, bool byPointer) => _picked.Add($"{row.Channel.Id} {cell.Program?.StartAt:HH:mm}{(byPointer ? "!" : "")}");

    void IGuideGridHost.ShowDetails() => _done.Add("details");

    void IGuideGridHost.Watch(TvChannel channel) => _done.Add($"watch {channel.Id}");

    void IGuideGridHost.ToggleFavorite(TvChannel channel) => _done.Add($"star {channel.Id}");

    public void Dispose() => _sheet?.Dispose();

    [Fact]
    public async Task ItOpensALittleBeforeNow()
    {
        await ShowAsync();

        Assert.Equal(Start - GuideGridViewModel.NowLead, _grid.View.From, TimeSpan.FromSeconds(1));
        Assert.Equal(TimeSpan.FromHours(2), _grid.View.Length);
        Assert.Equal((0, 4), _grid.Rows);
        Assert.Equal(200, _grid.Total);
    }

    [Fact]
    public async Task AChannelFurtherDown_OpensInTheMiddle_AndOneOnTheFirstScreenStaysThere()
    {
        await ShowAsync(120);
        Assert.Equal((118, 122), _grid.Rows);

        await ShowAsync(3);
        Assert.Equal((0, 4), _grid.Rows);
    }

    [Fact]
    public async Task AnotherWidth_KeepsTheTimeAtTheLeft_AndLowerRowsTheRowAtTheTop()
    {
        await ShowAsync(120);
        var from = _grid.View.From;

        _grid.Resize(Width - 200, Height);
        _grid.SetCompact(true);

        Assert.Equal(from, _grid.View.From);
        Assert.Equal(118, _grid.Rows.First);
        Assert.Equal(44, _grid.RowHeight);
    }

    [Fact]
    public async Task TheColumn_StaysInItsLimits_AndLeavesTheLanesTheirRoom()
    {
        await ShowAsync();

        _grid.SetColumn(20);
        Assert.Equal(GuideGridViewModel.MinColumn, _grid.ColumnWidth);
        _grid.SetColumn(9000);
        Assert.Equal(GuideGridViewModel.MaxColumn, _grid.ColumnWidth);

        // A narrower window takes from the column; a wider one gives it back.
        _grid.Resize(600, Height);
        Assert.Equal(360, _grid.ColumnWidth);
        _grid.Resize(Width, Height);
        Assert.Equal(GuideGridViewModel.MaxColumn, _grid.ColumnWidth);
        _grid.SetColumn(double.NaN);
        Assert.Equal(GuideGridViewModel.UsualColumn, _grid.ColumnWidth);
    }

    [Fact]
    public async Task ItScrollsAsFarAsTheScheduleGoes_AndALittlePastItsEnd()
    {
        await ShowAsync();

        _grid.ScrollTo(-100, -100);
        Assert.Equal((0, 0), (_grid.Left, _grid.Top));
        Assert.Equal(_frame.Min, _grid.View.From);

        _grid.ScrollTo(double.MaxValue, double.MaxValue);
        Assert.Equal(_frame.Max, _grid.View.To);
        Assert.Equal(_grid.LanesSpanWidth + GuideGridViewModel.TailWidth - _grid.LanesWidth, _grid.Left);
        Assert.Equal(199, _grid.Rows.Last);
    }

    [Fact]
    public async Task TabComesToTheFirstChannel_OrToTheSelectedProgram()
    {
        await ShowAsync();
        Assert.Equal(new GuideFocus("c0", GuidePart.Channel), _grid.TabStop);

        var cell = _grid.RowAt(2)!.CellAt(Now)!;
        _grid.Select(new GuideSelection("c2", cell.Key));

        Assert.Equal(new GuideFocus("c2", GuidePart.Cell, cell.Key), _grid.TabStop);
    }

    [Fact]
    public async Task RightGoesFromTheChannelToItsStar_AndIntoWhatIsOnNow()
    {
        await ShowAsync();
        _grid.FocusCame(_grid.TabStop);

        Assert.True(_grid.Press(GuideKey.Right));
        Assert.Equal(GuidePart.Favorite, _grid.Focus!.Part);
        Assert.True(_grid.Press(GuideKey.Right));
        Assert.True(_grid.Press(GuideKey.Right));
        Assert.True(_grid.Press(GuideKey.Down));
        Assert.True(_grid.Press(GuideKey.Left));

        Assert.Equal(["c0 18:00", "c0 19:00", "c1 19:00", "c1 18:00"], _picked);
        Assert.True(_grid.Press(GuideKey.Home));
        Assert.Equal(new GuideFocus("c1", GuidePart.Channel), _grid.Focus);
        // Nowhere to go: the page takes the key.
        Assert.False(_grid.Press(GuideKey.Left));
    }

    [Fact]
    public async Task UpAndDown_KeepToOneInstant_AndPagesGoByTheRowsOnScreen()
    {
        await ShowAsync();
        FocusCell(0, Now);

        _grid.Press(GuideKey.PageDown);
        Assert.Equal("c5", _grid.Focus!.ChannelId);
        Assert.Equal((1, 5), _grid.Rows);
        _grid.Press(GuideKey.PageUp);

        Assert.Equal(["c5 18:00", "c0 18:00"], _picked);
        Assert.False(_grid.Press(GuideKey.Up));
    }

    [Fact]
    public async Task EnterWatches_SpaceShowsTheDetails_AndBothTurnTheStar()
    {
        await ShowAsync();
        FocusCell(1, Now);

        _grid.Press(GuideKey.Enter);
        _grid.Press(GuideKey.Space);
        _grid.FocusCame(new GuideFocus("c1", GuidePart.Favorite));
        _grid.Press(GuideKey.Enter);
        _grid.Press(GuideKey.Space);

        Assert.Equal(["watch c1", "details", "star c1", "star c1"], _done);
        Assert.Equal(["c1 18:00!"], _picked);
    }

    [Fact]
    public async Task AStepPastWhatIsRead_WaitsForIt()
    {
        await ShowAsync();
        FocusCell(0, _grid.RowAt(0)!.Held.To - TimeSpan.FromMinutes(1));
        await WaitAsync(GuideSheet.Quiet);
        _guide.Gate = new TaskCompletionSource();

        Assert.True(_grid.Press(GuideKey.Right));
        Assert.Empty(_picked);
        _guide.Gate.SetResult();
        await SettleAsync();

        Assert.Equal(["c0 23:00"], _picked);
        Assert.Equal("23:00", _grid.RowAt(0)!.Find(_grid.Focus!.CellKey)!.Program!.StartAt.ToString("HH:mm"));
    }

    [Fact]
    public async Task ARowThatIsNotRead_IsSteppedToOnceItIs_AndMoreStepsGoOn()
    {
        await ShowAsync(30);
        FocusCell(49, Now);
        _guide.Gate = new TaskCompletionSource();

        _grid.Press(GuideKey.Down);
        _grid.Press(GuideKey.Down);
        _grid.Press(GuideKey.Down);
        Assert.Empty(_picked);

        _guide.Gate.SetResult();
        await WaitAsync(GuideSheet.Rest);
        await SettleAsync();

        Assert.Equal(["c52 18:00"], _picked);
    }

    [Fact]
    public async Task ScrollingByHand_DropsAStepThatStillWaits()
    {
        await ShowAsync(30);
        FocusCell(49, Now);
        _guide.Gate = new TaskCompletionSource();
        _grid.Press(GuideKey.Down);

        double top = _grid.Top + 10;
        _grid.ScrollTo(_grid.Left, top);
        _guide.Gate.SetResult();
        await WaitAsync(GuideSheet.Rest);
        await SettleAsync();

        Assert.NotNull(_grid.RowAt(50));
        Assert.Empty(_picked);
        Assert.Equal(top, _grid.Top);
    }

    [Fact]
    public async Task AClick_DropsAStepThatStillWaits()
    {
        await ShowAsync(30);
        FocusCell(49, Now);
        _guide.Gate = new TaskCompletionSource();
        _grid.Press(GuideKey.Down);

        _grid.Click(48, _grid.RowAt(48)!.CellAt(Now)!.Key);
        _guide.Gate.SetResult();
        await WaitAsync(GuideSheet.Rest);
        await SettleAsync();

        Assert.Equal(["c48 18:00!"], _picked);
    }

    [Fact]
    public async Task WhatHadTheFocusIsGone_TheFocusGoesToTheSelectedProgram()
    {
        await ShowAsync();
        int asked = 0;
        _grid.FocusAsked += (_, _) => asked++;
        _grid.FocusCame(new GuideFocus("c0", GuidePart.Cell, "gone"));
        var selected = _grid.RowAt(1)!.CellAt(Now)!;
        _grid.Select(new GuideSelection("c1", selected.Key));

        _sheet!.TurnFavorite("c4", true);

        Assert.Equal(new GuideFocus("c1", GuidePart.Cell, selected.Key), _grid.Focus);
        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task AChannelThatMovesInTheLineup_IsFollowed()
    {
        await ShowAsync(120);
        (_guide.Added, _guide.Revision) = (3, "r2");
        _guide.LineupRevision = "r2";

        _sheet!.CheckLineup();
        await SettleAsync();
        await WaitAsync(GuideSheet.StaleGap);
        await SettleAsync();

        Assert.Equal((121, 125), _grid.Rows);
        Assert.Equal("c118", _grid.RowAt(121)!.Channel.Id);
    }

    [Fact]
    public async Task AStarIsTurnedAtOnce_OnTheRow()
    {
        await ShowAsync();

        _sheet!.TurnFavorite("c1", true);

        Assert.True(_grid.RowAt(1)!.Channel.Favorite);
        Assert.False(_grid.RowAt(2)!.Channel.Favorite);
    }

    [Fact]
    public async Task TheRuler_HasTheHalfHours_AndADayForItsMidnight()
    {
        await ShowAsync();
        double midnight = _grid.X(new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero));

        var ticks = GuideRuler.Ticks(_grid, midnight - 200, midnight + 200);

        Assert.Equal([-150, 0, 150], ticks.OrderBy(tick => tick.X).Select(tick => tick.X - midnight));
        Assert.Equal(_grid.Zone.Day(ticks[0].At, isShort: true), Assert.Single(ticks, tick => tick.IsDay).Text);
        // The schedule's start has a label of its own.
        Assert.DoesNotContain(GuideRuler.Ticks(_grid, 0, 400), tick => tick.X == 0);
    }

    [Fact]
    public async Task ThePillOfNow_StaysInsideTheLanes_AndCoversNoTime()
    {
        await ShowAsync();
        double now = _grid.X(Now);
        var pill = GuideRuler.Pill(_grid, 100)!.Value;
        Assert.Equal((now - 50, 100), (pill.Left, pill.Width));

        // 18:00 is under it, 18:30 beside it.
        var ticks = GuideRuler.Ticks(_grid, _grid.Left, _grid.Left + _grid.LanesWidth);
        Assert.Equal([false, true], ticks.Where(tick => tick.Text is var text && tick.X > now - 60).Take(2).Select(tick => GuideRuler.ShowsLabel(tick, _grid, pill)));

        _grid.ScrollTo(now - 10, 0);
        Assert.Equal(_grid.Left + 4, GuideRuler.Pill(_grid, 100)!.Value.Left);
        _grid.ScrollTo(now + 1, 0);
        Assert.Null(GuideRuler.Pill(_grid, 100));
    }

    [Fact]
    public async Task TimeThatIsNotRead_HasABandForEachRunOfRows()
    {
        await ShowAsync(48);
        Assert.Empty(_grid.Bands(46, 50));
        _guide.Gate = new TaskCompletionSource();

        _grid.ScrollTo(_grid.X(_frame.Span.From), 48 * 76);

        // Both blocks of rows hold the evening and lack the morning.
        var view = _grid.View;
        Assert.Equal([new GuideBand(_grid.X(view.From), 48 * 76, 600, 5 * 76, false)], _grid.Bands(48, 52));
        _guide.Failures.Enqueue(new HttpRequestException("no route"));
        _guide.Failures.Enqueue(new HttpRequestException("no route"));
        await WaitAsync(GuideSheet.Rest);
        _guide.Gate.SetResult();
        await SettleAsync();
        Assert.Equal([new GuideBand(_grid.X(view.From), 48 * 76, 600, 5 * 76, true)], _grid.Bands(48, 52));
    }

    [Fact]
    public async Task WhereOneBlockOfRowsFailed_TheOtherIsStillOnItsWay()
    {
        await ShowAsync(48);
        _guide.Instead.Enqueue(() =>
        {
            // The next block's read waits.
            _guide.Gate = new TaskCompletionSource();
            throw new HttpRequestException("no route");
        });

        _grid.ScrollTo(_grid.X(_frame.Span.From), 48 * 76);
        await WaitAsync(GuideSheet.Rest);

        Assert.Equal([(48.0 * 76, 2.0 * 76, true), (50.0 * 76, 3.0 * 76, false)], _grid.Bands(48, 52).Select(band => (band.Top, band.Height, band.HasFailed)));
    }

    private void FocusCell(int row, DateTimeOffset at) =>
        _grid.FocusCame(new GuideFocus(_grid.RowAt(row)!.Channel.Id, GuidePart.Cell, _grid.RowAt(row)!.CellAt(at)!.Key));

    private async Task ShowAsync(int? row = null)
    {
        _sheet?.Dispose();
        _sheet = new GuideSheet(_guide, TvFilter.All, _frame, _grid.View, row, _clock, new ImmediateDispatcher(), _logs.For<GuideSheet>());
        _grid.Show(_sheet, row ?? 0, isCentered: row is not null);
        _sheet.Start();
        await SettleAsync();
    }

    private async Task WaitAsync(TimeSpan time)
    {
        _clock.Advance(time);
        await Task.Yield();
    }

    private async Task SettleAsync()
    {
        for (int round = 0; round < 5; round++)
        {
            await _sheet!.Reading;
            await Task.Yield();
        }
    }
}
