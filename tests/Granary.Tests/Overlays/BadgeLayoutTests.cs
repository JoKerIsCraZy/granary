using Granary.Core.Overlays;

namespace Granary.Tests.Overlays;

/// <summary>Where badges stand and how they fit, as the web's <c>CardOverlays.tsx</c> and <c>topBadgeFit.ts</c>.</summary>
public sealed class BadgeLayoutTests
{
    // 2 border, 16 padding (6 compact), an icon 12 wide, 40 of letters, 4 between them (2 compact).
    private static readonly BadgeParts Parts = new(2, 16, 6, 12, 40, 4, 2);

    private static BadgeBox Box(double width, double height = 16) => new(0, 0, width, height);

    [Theory]
    [InlineData(74, false, 1)]
    [InlineData(73, true, 1)]
    [InlineData(62, true, 1)]
    [InlineData(59, true, 0.9)]
    [InlineData(55, true, 0.8)]
    public void ABadge_SavesWidth_ThenCondenses(double room, bool compact, double scale)
    {
        var fit = TopBadgeFit.Fit(Parts, room);

        Assert.Equal((BadgeFitKind.Single, compact), (fit.Kind, fit.IsCompact));
        Assert.Equal(scale, fit.ScaleX, 3);
        Assert.Null(fit.TextRoom);
    }

    [Fact]
    public void ThenACombinedBadgeSplits_ARatingStacks_AndAnyOtherIsCutShort()
    {
        Assert.Equal(BadgeFitKind.Split, TopBadgeFit.Fit(Parts with { CanSplit = true }, 50).Kind);
        Assert.Equal(BadgeFitKind.StackRating, TopBadgeFit.Fit(Parts with { CanStackRating = true }, 50).Kind);
        Assert.Equal(new BadgeFit(BadgeFitKind.Single, IsCompact: true, ScaleX: 0.8, TextRoom: 28), TopBadgeFit.Fit(Parts, 50));
        Assert.Equal(BadgeFitKind.Hidden, TopBadgeFit.Fit(Parts, 20).Kind);
        Assert.Equal(BadgeFitKind.Hidden, TopBadgeFit.Fit(Parts, 0).Kind);
    }

    [Fact]
    public void AWordAlone_ShrinksToItsRoom()
    {
        var atmos = new BadgeParts(2, 20, 6, 40, 0, 0, 0, HasWordmark: true);

        Assert.Equal(new BadgeFit(BadgeFitKind.Single, IsCompact: true, ShrinksWordmark: true), TopBadgeFit.Fit(atmos, 30));
    }

    [Fact]
    public void ASourceChip_CondensesWithItsScore()
    {
        var rating = Parts with { HasChip = true, CanStackRating = true };

        // 52 of letters in 44: with the chip fixed the 40 would not have fitted.
        Assert.Equal(0.8462, TopBadgeFit.Fit(rating, 55).ScaleX, 3);
    }

    [Theory]
    [InlineData(40, 1.0)]
    [InlineData(30, 0.667)]
    [InlineData(20, null)]
    [InlineData(8, null)]
    public void AStackedRating_ShrinksToHalfAtMost(double room, double? scale)
    {
        double? fit = TopBadgeFit.RatingScale(room, 10, 30);

        Assert.Equal(scale is null, fit is null);
        Assert.Equal(scale ?? 0, fit ?? 0, 3);
    }

    [Fact]
    public void AtTheFoot_ABadgeSharesItsWidth_OnlyWithTheOneBesideIt()
    {
        // Two left, one right: the long one on top stands alone, the short ones share the foot.
        var (places, height) = BadgeLayout.BottomRows([Box(150), Box(40)], [Box(100)], 169, 8, 4);

        Assert.Equal([new(0, 0, 150, 16), new(0, 20, 40, 16), new(69, 20, 100, 16)], places);
        Assert.Equal(36, height);
    }

    [Fact]
    public void APairTooWide_TakesTwoLines_AndOnlyABadgeWiderThanTheCardIsCut()
    {
        var (places, height) = BadgeLayout.BottomRows([Box(100)], [Box(200)], 169, 8, 4);

        Assert.Equal([new(0, 0, 100, 16), new(0, 20, 169, 16)], places);
        Assert.Equal(36, height);
        Assert.Equal((0, 0), (BadgeLayout.BottomRows([], [], 169, 8, 4).Places.Count, BadgeLayout.BottomRows([], [], 169, 8, 4).Height));
    }

    [Theory]
    [InlineData(100, 3)]
    [InlineData(85, 2)]
    [InlineData(20, 1)]
    public void ABand_ShowsTheMarksThatFitWhole(double width, int marks)
    {
        // 15 between two marks: a gap of 7, the divider, a gap of 7.
        Assert.Equal(marks, BadgeLayout.BandMarks([30, 20, 20], width, 7, 1));
    }
}
