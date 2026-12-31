using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.ViewModels.LiveTv;
using Granary.Core.ViewModels.LiveTv.Guide;

namespace Granary.Tests.LiveTv.Guide;

/// <summary>What a cell of the guide says at which width (the web's <c>guideCell.test.ts</c> and <c>GuideCellBody.test.tsx</c>).</summary>
public sealed class GuideCellTextTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 2, 20, 0, 0, TimeSpan.Zero);
    private static readonly TvZone Zone = TvZone.Find("UTC")!;

    private static readonly GuideCell Movie = Cell(new TvProgram("p1", "c", Start, Start.AddHours(2), "The Glass Horizon") { MediaItemId = "m", Rating = "PG-13" }) with
    {
        Summary = new TvProgramSummary("m", "movie", "The Glass Horizon") { Year = 2024 },
    };

    private static readonly GuideCell Episode = Cell(new TvProgram("p2", "c", Start, Start.AddHours(1), "The Long Voyage")
    {
        SeasonNumber = 2, EpisodeNumber = 5, Subtitle = "Landfall", IsNew = true,
    });

    private static readonly GuideCell Run = new("c:block:1", GuideCellKind.Block, Start, Start.AddMinutes(30), Block: new TvGuideBlock(Start, Start.AddMinutes(30), 18));

    [Fact]
    public void AWideMovie_HasItsYearItsTimesAndItsRating()
    {
        var text = GuideCellText.Of(Movie, isOn: false, Zone);

        Assert.Equal(new GuideCellLines("The Glass Horizon (2024)", text.TimeRange, " · PG-13", IsAsideDropped: true), text.At(600, isCompact: false));
        Assert.Equal(("The Glass Horizon", text.TimeRange, " · PG-13"), Parts(text.At(175, isCompact: false)));
        Assert.Equal(("The Glass Horizon", text.TimeRange, ""), Parts(text.At(160, isCompact: false)));
        Assert.Equal(("The Glass Horizon", text.Start, ""), Parts(text.At(120, isCompact: false)));
        Assert.Equal(new GuideCellLines("The Glass Horizon", IsSmall: true, IsCut: true), text.At(100, isCompact: false));
        Assert.Equal(new GuideCellLines("", IsCut: true), text.At(43, isCompact: false));
    }

    [Fact]
    public void AnEpisode_IsToldFromTheOthersOfItsSeries()
    {
        var text = GuideCellText.Of(Episode, isOn: false, Zone);

        Assert.Equal(("The Long Voyage", "S2:E5 · Landfall", " · " + text.TimeRange), Parts(text.At(300, isCompact: false)));
        Assert.Equal(("The Long Voyage", "S2:E5 · Landfall", ""), Parts(text.At(200, isCompact: false)));
        Assert.Equal(("S2:E5", "Landfall", 8, TvProgramMark.New), (text.EpisodeCode, text.EpisodeName, text.NameFloor, text.Mark));
        Assert.Equal(new GuideCellLines("The Long Voyage", Mark: TvProgramMark.New, IsCut: true), text.At(400, isCompact: true));
        Assert.Contains("The Long Voyage · S2:E5 · Landfall", text.Label);
    }

    [Fact]
    public void ARunOfShortPrograms_SaysHowManyAndHowLong()
    {
        var text = GuideCellText.Of(Run, isOn: true, Zone);

        Assert.Equal(new GuideCellLines("18 short programs", text.TimeRange + " · 30m", HasBlockMark: true, IsCut: true), text.At(200, isCompact: false));
        Assert.False(text.At(150, isCompact: false).HasBlockMark);
        Assert.Equal(("18 short programs", "", ""), Parts(text.At(300, isCompact: true)));
    }

    [Fact]
    public void TimeWithoutAProgram_SaysSo_AndTheCellsOwnTime()
    {
        var gap = GuideCellText.Of(new GuideCell("c:1", GuideCellKind.Unavailable, Start, Start.AddHours(1)), isOn: false, Zone);
        // The server's "program" for it may go on long before and after.
        var program = new TvProgram("x", "c", Start.AddHours(-5), Start.AddHours(9), "") { Listing = "none" };
        var unlisted = GuideCellText.Of(new GuideCell("c:2", GuideCellKind.Unlisted, Start, Start.AddHours(1), program), isOn: true, Zone);

        Assert.False(gap.IsDescribed || unlisted.IsDescribed);
        Assert.Equal(new GuideCellLines(gap.Title), gap.At(80, isCompact: false));
        Assert.Contains(Zone.Time(Start), unlisted.Label);
        Assert.NotEqual(gap.Title, unlisted.Title);
    }

    [Fact]
    public void AProgramInsideOneMinute_ShowsItsSeconds()
    {
        var clip = Cell(new TvProgram("p", "c", Start.AddSeconds(5), Start.AddSeconds(50), "Clip"));

        Assert.Equal(Zone.Time(Start.AddSeconds(5), seconds: true), GuideCellText.Of(clip, isOn: false, Zone).Start);
    }

    private static (string, string, string) Parts(GuideCellLines lines) => (lines.Title, lines.Second, lines.Aside);

    private static GuideCell Cell(TvProgram program) => new($"c:program:{program.Id}", GuideCellKind.Program, program.StartAt, program.EndAt, program);
}
