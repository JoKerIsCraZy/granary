using Granary.Core.Api.LiveTv;
using Granary.Core.Api.Playback;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>When a channel's logo is up over its picture, and where it stands: the web's <c>onScreenLogo.test.ts</c>.</summary>
public sealed class ScreenLogosTests
{
    private static readonly TvOnScreenLogo Logo = new(Enabled: true, Corner: "bottom_right", Anchor: "picture", Style: "color", WidthPercent: 10,
        MarginXPercent: 4, MarginYPercent: 2, OpacityPercent: 60, EverySeconds: 900, ShowSeconds: 20, AvoidCredits: true, ShowOnTune: true);

    [Theory]
    [InlineData(0, true)]
    [InlineData(19.9, true)]
    [InlineData(20, false)]
    [InlineData(899, false)]
    [InlineData(900, true)]
    [InlineData(919, true)]
    [InlineData(-1, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.MaxValue, false)]
    public void ALogo_IsUpAtTheStartOfEachPeriod(double position, bool isUp) => Assert.Equal(isUp, ScreenLogos.IsUp(Logo, position, []));

    [Fact]
    public void WithoutAPeriod_ItStays_AndOneTurnedOffNeverShows()
    {
        Assert.True(ScreenLogos.IsUp(Logo with { EverySeconds = 0 }, 450, []));
        Assert.False(ScreenLogos.IsUp(Logo with { EverySeconds = 0, Enabled = false }, 450, []));
    }

    // Two marked parts that touch are one quiet time, in whatever order they come.
    [Theory]
    [InlineData(5, false)]
    [InlineData(65, false)]
    [InlineData(90, true)]
    [InlineData(109, true)]
    [InlineData(110, false)]
    public void AShowingDueInAMarkedPart_ComesUpAfterIt(double position, bool isUp) =>
        Assert.Equal(isUp, ScreenLogos.IsUp(Logo, position, [Part(60, 90), Part(0, 60)]));

    [Fact]
    public void AMarkedPartThatOutlastsThePeriod_TakesItsShowing()
    {
        PlaybackMarker[] quiet = [Part(890, 1800)];
        Assert.False(ScreenLogos.IsUp(Logo, 1799, quiet));
        Assert.True(ScreenLogos.IsUp(Logo, 1800, quiet));
    }

    [Fact]
    public void AMarkedPartDuringAShowing_HidesIt_AndTheRestFollows()
    {
        PlaybackMarker[] quiet = [Part(905, 910)];
        Assert.True(ScreenLogos.IsUp(Logo, 904, quiet));
        Assert.False(ScreenLogos.IsUp(Logo, 907, quiet));
        Assert.True(ScreenLogos.IsUp(Logo, 915, quiet));
        Assert.False(ScreenLogos.IsUp(Logo, 921, quiet));
    }

    [Fact]
    public void ItMovesALittle_EveryThreeMinutesOfTheClock()
    {
        var start = DateTimeOffset.UnixEpoch;
        Assert.Equal(new ScreenLogoStep(0, 0), ScreenLogos.StepAt(start.AddSeconds(179)));
        Assert.Equal(new ScreenLogoStep(1, 0), ScreenLogos.StepAt(start.AddSeconds(180)));
        Assert.Equal(new ScreenLogoStep(1, -1), ScreenLogos.StepAt(start.AddSeconds(8 * 180)));
        Assert.Equal(new ScreenLogoStep(0, 0), ScreenLogos.StepAt(start.AddSeconds(9 * 180)));
    }

    // A 4:3 picture in a wide player: 1200 px of it, 200 px of bars on each side. Every measure is a part of the picture's width.
    [Theory]
    [InlineData("bottom_right", 1600 - 200 - 48 - 120, 900 - 24 - 120)]
    [InlineData("bottom_left", 200 + 48, 900 - 24 - 120)]
    [InlineData("top_right", 1600 - 200 - 48 - 120, 24)]
    [InlineData("top_left", 200 + 48, 24)]
    public void ItStandsInItsCornerOfThePicture_NotOfItsBars(string corner, double x, double y) =>
        Assert.Equal(new ScreenLogoPlace(x, y, 120, 1200), ScreenLogos.Place(Logo with { Corner = corner }, 1600, 900, 4 / 3.0, fills: false));

    [Fact]
    public void APictureWiderThanThePlayer_HasItsBarsAboveAndBelow()
    {
        var place = ScreenLogos.Place(Logo, 1000, 1000, 2, fills: false);
        Assert.Equal(new ScreenLogoPlace(1000 - 40 - 100, 750 - 20 - 100, 100, 1000), place);
    }

    [Fact]
    public void OnTheScreen_OrOverAPictureThatFillsIt_ItStandsInThePlayersCorner()
    {
        var place = new ScreenLogoPlace(1600 - 64 - 160, 900 - 32 - 160, 160, 1600);
        Assert.Equal(place, ScreenLogos.Place(Logo with { Anchor = "screen" }, 1600, 900, 0, fills: false));
        Assert.Equal(place, ScreenLogos.Place(Logo, 1600, 900, 4 / 3.0, fills: true));
    }

    [Fact]
    public void ALogoThatCannotBePlaced_IsNotDrawn()
    {
        Assert.Null(ScreenLogos.Place(Logo, 1600, 900, 0, fills: false));
        Assert.Null(ScreenLogos.Place(Logo, 0, 0, 2, fills: false));
        Assert.True(ScreenLogos.CanDraw(Logo));
        Assert.False(ScreenLogos.CanDraw(Logo with { Enabled = false }));
        Assert.False(ScreenLogos.CanDraw(Logo with { Corner = "center" }));
        Assert.False(ScreenLogos.CanDraw(Logo with { Anchor = "window" }));
        Assert.False(ScreenLogos.CanDraw(Logo with { Style = "outline" }));
    }

    private static PlaybackMarker Part(double start, double end) => new(WatchMarkerKinds.Intro, start, end);
}
