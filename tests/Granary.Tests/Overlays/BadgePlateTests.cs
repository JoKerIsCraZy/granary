using Granary.Core.Overlays;

namespace Granary.Tests.Overlays;

/// <summary>The shape a badge's word stands on, drawn once for every badge of that shape.</summary>
public sealed class BadgePlateTests
{
    private static readonly BadgeColor Red = new(255, 255, 0, 0);

    [Fact]
    public void AWiderBadge_ShowsTheSamePlate()
    {
        var narrow = Plate(OverlayPresetId.Pill, width: 60)!.Value;

        Assert.Equal(narrow, Plate(OverlayPresetId.Pill, width: 90));
        Assert.True(narrow.IsStretched);
        Assert.Equal(narrow.LeftEnd + 1 + narrow.RightEnd, narrow.PixelWidth);
    }

    [Fact]
    public void ABadgeNarrowerThanItsEnds_HasAPlateOfItsOwnWidth()
    {
        var plate = Plate(OverlayPresetId.Pill, width: 14)!.Value;

        Assert.Equal(14, plate.PixelWidth);
        Assert.False(plate.IsStretched);
        Assert.Equal(0, Alpha(plate, 0, 0));
        Assert.Equal(0, Alpha(plate, 13, 0));
    }

    [Fact]
    public void BareText_HasNone()
    {
        Assert.Null(Plate(OverlayPresetId.Minimal));
        Assert.Null(Plate(OverlayPresetId.Band));
    }

    [Fact]
    public void APill_IsFilledInTheMiddleAndOpenAtItsCorners()
    {
        var plate = Plate(OverlayPresetId.Pill)!.Value;

        Assert.Equal(0, Alpha(plate, 0, 0));
        Assert.Equal(0, Alpha(plate, plate.PixelWidth - 1, plate.PixelHeight - 1));
        Assert.Equal(OverlayPreset.Of(OverlayPresetId.Pill).Colors(null).Fill.A, Alpha(plate, plate.LeftEnd, plate.PixelHeight / 2));
    }

    [Fact]
    public void ASeeThroughBorder_LiesOverTheFill()
    {
        var plate = Plate(OverlayPresetId.Pill)!.Value;

        byte[] edge = Pixel(plate, plate.LeftEnd, 0);
        byte[] middle = Pixel(plate, plate.LeftEnd, plate.PixelHeight / 2);

        Assert.True(edge[3] > middle[3]);
        Assert.True(edge[0] > middle[0]);
    }

    [Fact]
    public void ATab_IsSquareAndOpenAtTheArtworksEdge()
    {
        var preset = OverlayPreset.Of(OverlayPresetId.Pill);
        var plate = BadgePlate.Of(preset, preset.Colors(null), 60, 20, 0, preset.BorderWidth, isLeftTab: true, isRightTab: false, 1)!.Value;

        Assert.Equal(preset.Colors(null).Fill.A, Alpha(plate, 0, plate.PixelHeight / 2));
        Assert.True(Alpha(plate, 0, 0) > 0);
        Assert.Equal(0, Alpha(plate, plate.PixelWidth - 1, 0));
    }

    [Fact]
    public void AColouredSquareBadge_IsMarkedOnItsLeftAlone()
    {
        var preset = OverlayPreset.Of(OverlayPresetId.Square);
        var plate = BadgePlate.Of(preset, preset.Colors("#ff0000"), 60, 20, preset.LeftBorderWidth, 0, false, false, 1)!.Value;

        Assert.Equal([0, 0, 255, 255], Pixel(plate, 0, 10));
        Assert.Equal([0, 0, 255, 255], Pixel(plate, 1, 10));
        Assert.Equal(0, Pixel(plate, 2, 10)[2]);
        Assert.Equal(0, Pixel(plate, plate.PixelWidth - 1, 10)[2]);
    }

    [Fact]
    public void AMarkBesideABorder_KeepsTheBordersColourElsewhere()
    {
        var blue = new BadgeColor(255, 0, 0, 255);
        var plate = new BadgePlate(40, 20, 0, 0, 1, 2, 1, BadgeColor.Black, blue, Red, null);

        Assert.Equal([0, 0, 255, 255], Pixel(plate, 0, 10));
        Assert.Equal([255, 0, 0, 255], Pixel(plate, 20, 0));
        Assert.Equal([255, 0, 0, 255], Pixel(plate, 39, 10));
    }

    [Fact]
    public void AShadow_FallsRoundTheShapeAndDarkerBelow()
    {
        var plate = Plate(OverlayPresetId.Plate)!.Value;
        int middle = plate.PixelWidth / 2;

        Assert.True(plate.Spread > 0);
        Assert.True(Alpha(plate, middle, plate.PixelHeight - plate.Spread) > Alpha(plate, middle, plate.Spread - 1));
        Assert.True(Alpha(plate, middle, plate.PixelHeight - 1) < 10);
        // Not under a see-through fill, which it would darken.
        Assert.Equal(OverlayPreset.Of(OverlayPresetId.Plate).Colors(null).Fill.A, Alpha(plate, middle, plate.PixelHeight / 2));
    }

    [Fact]
    public void WhatIsStretched_IsTheSameAllAlong()
    {
        // The pixel between the ends, in a plate drawn wide enough to have more of them.
        var plate = Plate(OverlayPresetId.Plate)!.Value;
        var wide = plate with { Width = plate.Width + 10 };

        for (int y = 0; y < plate.PixelHeight; y++)
        {
            Assert.Equal(Pixel(plate, plate.LeftEnd, y), Pixel(wide, plate.LeftEnd, y));
            Assert.Equal(Pixel(wide, plate.LeftEnd, y), Pixel(wide, plate.LeftEnd + 10, y));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATabsShadow_IsThatOfAWiderTab(bool isLeftTab)
    {
        var preset = OverlayPreset.Of(OverlayPresetId.Plate) with { CornerRadius = 10 };
        var plate = BadgePlate.Of(preset, preset.Colors(null), 60, 20, 0, 0, isLeftTab, !isLeftTab, 1)!.Value;
        var wide = plate with { Width = plate.Width + 20 };

        for (int y = 0; y < plate.PixelHeight; y++)
        {
            for (int x = 0; x < plate.RightEnd; x++)
            {
                Assert.Equal(Pixel(wide, wide.PixelWidth - 1 - x, y), Pixel(plate, plate.PixelWidth - 1 - x, y));
            }
            for (int x = 0; x < plate.LeftEnd; x++)
            {
                Assert.Equal(Pixel(wide, x, y), Pixel(plate, x, y));
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    [InlineData(2.25)]
    public void OnADenserScreen_TheCornersAndBorderGrow(double density)
    {
        var preset = OverlayPreset.Of(OverlayPresetId.Square);
        var plate = BadgePlate.Of(preset, preset.Colors(null), 200, 90, 0, 0, false, false, density)!.Value;

        Assert.Equal(preset.CornerRadius!.Value * density, plate.LeftRadius);
    }

    private static BadgePlate? Plate(OverlayPresetId id, int width = 60)
    {
        var preset = OverlayPreset.Of(id);
        return BadgePlate.Of(preset, preset.Colors(null), width, 20, preset.BorderWidth, preset.BorderWidth, false, false, 1);
    }

    private static byte Alpha(BadgePlate plate, int x, int y) => Pixel(plate, x, y)[3];

    private static byte[] Pixel(BadgePlate plate, int x, int y) => plate.Draw().AsSpan((y * plate.PixelWidth + x) * 4, 4).ToArray();
}
