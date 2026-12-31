using Granary.Core.Overlays;

namespace Granary.Tests.Overlays;

/// <summary>A profile's own changes on top of a badge style, as the web's <c>applyOverlayStyle</c>.</summary>
public sealed class OverlayStyleTests
{
    private const string Gold = "#f5c518";
    private const string Navy = "#0f172a";

    private static OverlayPreset Styled(OverlayPresetId preset, OverlayStyle style) => OverlayPreset.Of(preset).With(style);

    [Fact]
    public void ASize_ScalesTextPaddingIconsAndGaps()
    {
        var preset = Styled(OverlayPresetId.Plate, new OverlayStyle(Size: 2));

        Assert.Equal((24, 14, 8, 26, 10, 8), (preset.FontSize, preset.PaddingX, preset.PaddingY, preset.IconSize, preset.IconGap, preset.StackGap));
        Assert.Equal(6, preset.CornerRadius);
    }

    [Theory]
    [InlineData(OverlayShape.Pill, null)]
    [InlineData(OverlayShape.Rounded, 6.0)]
    [InlineData(OverlayShape.Square, 2.0)]
    public void AShape_SetsTheCorners(OverlayShape shape, double? radius)
    {
        Assert.Equal(radius, Styled(OverlayPresetId.Vibrant, new OverlayStyle(Shape: shape)).CornerRadius);
    }

    [Fact]
    public void Shadows_ComeAndGo_WithTheSwitch()
    {
        Assert.Null(Styled(OverlayPresetId.Plate, new OverlayStyle(Shadow: false)).BoxShadow);
        Assert.Equal(6, Styled(OverlayPresetId.Classic, new OverlayStyle(Shadow: true)).BoxShadow?.Blur);
        Assert.Equal(2, Styled(OverlayPresetId.Vibrant, new OverlayStyle(Shadow: true)).BoxShadow?.Blur);
    }

    [Fact]
    public void BareText_GetsPadding_OnceItHasAFillOrABorder()
    {
        var filled = Styled(OverlayPresetId.Band, new OverlayStyle(Background: "#000000B3"));
        var bordered = Styled(OverlayPresetId.Minimal, new OverlayStyle(BorderWidth: 1));
        var none = Styled(OverlayPresetId.Band, new OverlayStyle(Background: "#00000000"));

        Assert.Equal((7.5, 2.5), (filled.PaddingX, filled.PaddingY));
        Assert.Equal((5.4, 1.8), (bordered.PaddingX, bordered.PaddingY), new Close());
        Assert.Equal((0, 1), (none.PaddingX, none.PaddingY));
    }

    [Fact]
    public void ASolidFill_TakesReadableText_AndNoTextShadow()
    {
        var light = Styled(OverlayPresetId.Classic, new OverlayStyle(Background: "#FFFFFFE6"));

        Assert.Equal(BadgeColor.Black, light.Colors(null).Text);
        Assert.Null(Styled(OverlayPresetId.Minimal, new OverlayStyle(Background: "#000000FF")).TextShadow);
        // The badge's colour tints the fill in a style that fills with it.
        Assert.Equal(BadgeColor.Mix(BadgeColor.FromHex(Gold)!.Value, 0.3, BadgeColor.FromHexWithAlpha("#FFFFFFE6")!.Value), light.Colors(Gold).Fill);
    }

    [Fact]
    public void ASeeThroughFill_LeavesTheTextOnTheArtwork_WhiteWithAShadow()
    {
        var clear = Styled(OverlayPresetId.Vibrant, new OverlayStyle(Background: "#00000000"));

        Assert.Equal(BadgeColor.White, clear.Colors(Gold).Text);
        Assert.NotNull(clear.TextShadow);
        Assert.Null(Styled(OverlayPresetId.Vibrant, new OverlayStyle(Background: "#00000000", Shadow: false)).TextShadow);
    }

    [Fact]
    public void AColourWrittenAsText_TintsTheFill_WhereItWouldNotRead()
    {
        var black = Styled(OverlayPresetId.Minimal, new OverlayStyle(Background: "#000000FF"));

        Assert.Equal(BadgeColor.FromHex(Gold), black.Colors(Gold).Text);
        Assert.Equal(BadgeColor.Black, black.Colors(Gold).Fill);
        Assert.Equal(BadgeColor.White, black.Colors(Navy).Text);
        Assert.NotEqual(BadgeColor.Black, black.Colors(Navy).Fill);
    }

    [Fact]
    public void ATextOrBorderColour_YieldsToTheBadgesOwn_WhereTheStyleShowsItThere()
    {
        var text = new OverlayStyle(TextColor: "#FFFFFF");
        var border = new OverlayStyle(BorderColor: "#FFFFFFB3", BorderWidth: 2);

        Assert.Equal(BadgeColor.FromHex(Gold), Styled(OverlayPresetId.Minimal, text).Colors(Gold).Text);
        Assert.Equal(BadgeColor.White, Styled(OverlayPresetId.Minimal, text).Colors(null).Text);
        Assert.Equal(OverlayPreset.Of(OverlayPresetId.Plate).Colors(Gold).Border, Styled(OverlayPresetId.Plate, border).Colors(Gold).Border);
        Assert.Equal(BadgeColor.FromHexWithAlpha("#FFFFFFB3"), Styled(OverlayPresetId.Plate, border).Colors(null).Border);
        Assert.Equal(2, Styled(OverlayPresetId.Plate, border).BorderWidth);
    }

    [Fact]
    public void TheSameChanges_AreTheSameStyle()
    {
        var prefs = CardOverlayPrefs.Default with { Preset = OverlayPresetId.Pill, Style = new OverlayStyle(Size: 1.5) };
        var again = CardOverlayPrefs.Default with { Preset = OverlayPresetId.Pill, Style = new OverlayStyle(Size: 1.5) };

        Assert.Equal(OverlayPreset.Of(prefs), OverlayPreset.Of(again));
        Assert.Same(OverlayPreset.Of(OverlayPresetId.Pill), OverlayPreset.Of(prefs with { Style = null }));
    }

    private sealed class Close : IEqualityComparer<(double X, double Y)>
    {
        public bool Equals((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) < 0.001 && Math.Abs(a.Y - b.Y) < 0.001;

        public int GetHashCode((double X, double Y) value) => 0;
    }
}
