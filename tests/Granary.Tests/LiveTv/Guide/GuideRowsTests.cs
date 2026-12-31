using Granary.Core.Api.Catalog;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Guide;

/// <summary>The guide's cells, rows, blocks and times (the web's <c>lib/tv/guide.test.ts</c>, <c>guideBlocks.test.ts</c> and <c>guideTimeline.test.ts</c>).</summary>
public sealed class GuideRowsTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 18, 4, 5, TimeSpan.Zero);
    private static readonly DateTimeOffset Six = new(2026, 1, 2, 18, 0, 0, TimeSpan.Zero);
    private static readonly GuideSpan Evening = new(Six, Six.AddHours(6));

    private readonly FakeGuide _guide = new(new ManualTimeProvider(Now)) { Count = 3 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AProgramIsKnownByItsOwnStart_WhereverTheCellIsCut()
    {
        var program = new TvProgram("p", "c", Six, Six.AddHours(2), "Film");

        var whole = GuideCell.Of("c", new TvGuideCell(Six, Six.AddHours(2), "program", program), null);
        var cut = GuideCell.Of("c", new TvGuideCell(Six.AddHours(1), Six.AddHours(2), "program", program), null);

        Assert.Equal(whole.Key, cut.Key);
        Assert.Equal(new GuideSpan(Six, Six.AddHours(2)), cut.Times);
    }

    [Fact]
    public void AProgramIsOnAir_ByItsOwnTimes_AlsoWhereItsCellIsCut()
    {
        var program = new TvProgram("p", "c", Six, Six.AddHours(4), "Film");
        var cut = GuideCell.Of("c", new TvGuideCell(Six, Six.AddHours(1), "program", program), null);
        var row = new GuideRow(FakeGuide.Channel("c"), [cut], new GuideSpan(Six, Six.AddHours(1)));

        Assert.True(TvPanel.Of(row, cut, Six.AddHours(2)).IsOnAir);
        Assert.False(TvPanel.Of(row, cut, Six.AddHours(4)).IsOnAir);
    }

    [Theory]
    [InlineData("program", GuideCellKind.Unavailable)]
    [InlineData("block", GuideCellKind.Unavailable)]
    [InlineData("something_new", GuideCellKind.Unavailable)]
    public void ACellThatDoesNotSayWhatItHolds_IsNothingToShow(string status, GuideCellKind kind) =>
        Assert.Equal(kind, GuideCell.Of("c", new TvGuideCell(Six, Six.AddHours(1), status), null).Kind);

    [Fact]
    public void ALiveChannelsTimeWithoutAListing_IsItsOwnKind()
    {
        var program = new TvProgram("p", "c", Six, Six.AddHours(2), "Channel", Listing: "none");

        Assert.Equal(GuideCellKind.Unlisted, GuideCell.Of("c", new TvGuideCell(Six, Six.AddHours(2), "program", program), null).Kind);
    }

    [Fact]
    public async Task ARowCutShortInTime_IsReadOnFromThere_AsOneProgram()
    {
        var cut = Six.AddHours(2.5);
        _guide.Instead.Enqueue(() => _guide.Page(Evening, 0, 50, end: cut));

        var block = await GuideBlocks.ReadAsync(ReadPage, 0, Evening, Token);

        Assert.Equal(["18:00+6h 0/50", "20:30+3.5h 0/3"], _guide.Asked);
        Assert.Equal(3, block.Rows.Count);
        Assert.All(block.Rows, row => Assert.Equal(6, row.Cells.Count));
        Assert.Equal(new GuideSpan(Six.AddHours(2), Six.AddHours(3)), Span(block.Rows[0].Cells[2]));
    }

    [Fact]
    public async Task APageWithFewerChannels_IsGoneOnWithAtItsCursor()
    {
        _guide.Instead.Enqueue(() => _guide.Page(Evening, 0, 2) with { Page = new PageInfo(true, "next") });
        _guide.Instead.Enqueue(() => _guide.Page(Evening, 2, 48));

        var block = await GuideBlocks.ReadAsync(ReadPage, 0, Evening, Token);

        Assert.Equal(["18:00+6h 0/50", "18:00+6h next/48"], _guide.Asked);
        Assert.Equal(["c0", "c1", "c2"], block.Rows.Select(row => row.Channel.Id));
        Assert.Equal((0, 3), (block.Offset, block.Total));
    }

    [Fact]
    public async Task ABlockWhoseLineupMoves_IsNotPutTogether()
    {
        _guide.Instead.Enqueue(() => _guide.Page(Evening, 0, 2) with { Page = new PageInfo(true, "next") });
        _guide.Instead.Enqueue(() => _guide.Page(Evening, 2, 48) with { LineupRevision = "r2" });

        await Assert.ThrowsAsync<GuideLineupMovedException>(() => GuideBlocks.ReadAsync(ReadPage, 0, Evening, Token));
    }

    [Fact]
    public async Task TimeNoAnswerReaches_IsNothingToShow()
    {
        // A server that says it covers no more than it did.
        _guide.Instead.Enqueue(() => _guide.Page(Evening, 0, 50, end: Six.AddHours(1)));
        _guide.Instead.Enqueue(() => _guide.Page(Evening, 0, 50, end: Six.AddHours(1)));

        var block = await GuideBlocks.ReadAsync(ReadPage, 0, Evening, Token);

        Assert.Equal([GuideCellKind.Program, GuideCellKind.Unavailable], block.Rows[0].Cells.Select(cell => cell.Kind));
        Assert.Equal(Evening.To, block.Rows[0].Cells[^1].End);
    }

    [Fact]
    public async Task StretchesThatFollowOneAnother_AreOneTimeline()
    {
        var film = new TvProgram("film", "c0", Six.AddHours(5), Six.AddHours(7), "Film");
        var night = new GuideSpan(Evening.To, Evening.To.AddHours(6));
        _guide.Count = 1;
        _guide.Instead.Enqueue(() => WithFilm(_guide.Page(Evening, 0, 50), 5, new TvGuideCell(Six.AddHours(5), Evening.To, "program", film)));
        _guide.Instead.Enqueue(() => WithFilm(_guide.Page(night, 0, 50), 0, new TvGuideCell(night.From, Six.AddHours(7), "program", film)));
        var first = await GuideBlocks.ReadAsync(ReadPage, 0, Evening, Token);
        var second = await GuideBlocks.ReadAsync(ReadPage, 0, night, Token);

        var row = Assert.Single(GuideBlocks.Join([first, second], first, null));

        Assert.Equal(11, row.Cells.Count);
        Assert.Equal(new GuideSpan(Six.AddHours(5), Six.AddHours(7)), Span(row.Cells[5]));
        Assert.Equal(new GuideSpan(Six, night.To), row.Held);
    }

    [Fact]
    public async Task AChannelTheOtherStretchHasNot_HasNothingToShowThere()
    {
        var night = new GuideSpan(Evening.To, Evening.To.AddHours(6));
        var first = await GuideBlocks.ReadAsync(ReadPage, 0, Evening, Token);
        _guide.Count = 2;
        var second = await GuideBlocks.ReadAsync(ReadPage, 0, night, Token);

        var rows = GuideBlocks.Join([first, second], first, null);

        Assert.Equal(GuideCellKind.Unavailable, rows[2].Cells[^1].Kind);
        Assert.Equal(night, Span(rows[2].Cells[^1]));
    }

    [Fact]
    public void NothingToShow_KeepsItsName_AsMoreTimeIsHeld()
    {
        var before = new GuideRowBuilder(FakeGuide.Channel("c")).Build(Evening);
        var builder = new GuideRowBuilder(FakeGuide.Channel("c"));

        var after = builder.Build(new GuideSpan(Six.AddHours(-6), Evening.To), before);

        Assert.Equal(before.Cells[0].Key, Assert.Single(after.Cells).Key);
    }

    [Fact]
    public void ACellIsFoundByTheTimeItHolds_OrTheNearest()
    {
        var builder = new GuideRowBuilder(FakeGuide.Channel("c"));
        builder.Append(GuideCell.Of("c", FakeGuide.Program("c", Six, Six.AddHours(1), "a"), null));
        builder.Append(GuideCell.Of("c", FakeGuide.Program("c", Six.AddHours(1), Six.AddHours(3), "b"), null));
        var row = builder.Build(new GuideSpan(Six, Six.AddHours(3)));

        Assert.Equal(0, row.IndexAt(Six.AddHours(-1)));
        Assert.Equal(0, row.IndexAt(Six.AddMinutes(59)));
        Assert.Equal(1, row.IndexAt(Six.AddHours(1)));
        Assert.Equal(1, row.IndexAt(Six.AddHours(9)));
        Assert.Equal(-1, new GuideRow(FakeGuide.Channel("c"), [], Evening).IndexAt(Six));
    }

    [Fact]
    public void TheFrame_IsCutToWhatTheServerKeeps()
    {
        var frame = GuideFrame.At(Now);

        // The half hour of now, less two steps: the guide opens one step after it.
        Assert.Equal(Six.AddHours(-1), frame.Anchor);
        Assert.Equal(new DateTimeOffset(2025, 12, 31, 18, 0, 0, TimeSpan.Zero), frame.Min);
        Assert.Equal(new DateTimeOffset(2026, 1, 16, 17, 30, 0, TimeSpan.Zero), frame.Max);
        Assert.Equal(0, frame.StretchAt(Now));
        Assert.Equal(-1, frame.StretchAt(frame.Anchor.AddTicks(-1)));
        Assert.Equal(frame.Min, frame.SpanOf(frame.StretchAt(DateTimeOffset.MinValue)).From);
        Assert.Equal(frame.Max, frame.SpanOf(frame.StretchAt(DateTimeOffset.MaxValue)).To);
        Assert.False(frame.Has(frame.StretchAt(DateTimeOffset.MaxValue) + 1));
    }

    private Task<TvGuidePage> ReadPage(GuideSpan span, int offset, string? cursor, int limit, CancellationToken token) =>
        _guide.ReadGuideAsync(TvFilter.All, span, offset, cursor, limit, token);

    private static TvGuidePage WithFilm(TvGuidePage page, int index, TvGuideCell film)
    {
        var cells = page.Items[0].Cells.ToList();
        cells[index] = film;
        return page with { Items = [page.Items[0] with { Cells = cells }] };
    }

    private static GuideSpan Span(GuideCell cell) => new(cell.Start, cell.End);
}
