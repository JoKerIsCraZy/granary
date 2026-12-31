using Granary.Core.LiveTv;

namespace Granary.Tests.LiveTv;

/// <summary>As the web's <c>channelLogo.palette.test.ts</c>.</summary>
public sealed class LogoPaletteTests
{
    private const int Pixels = LogoPalette.Sample * LogoPalette.Sample;

    [Fact]
    public void LightArt_OnClearGround_IsLight()
    {
        Assert.Equal("light", LogoPalette.Of(Logo((255, 255, 255, 255), clear: 0.5)).Tone);
    }

    [Fact]
    public void DarkArt_OnClearGround_IsDark()
    {
        Assert.Equal("dark", LogoPalette.Of(Logo((10, 10, 10, 255), clear: 0.5)).Tone);
    }

    [Fact]
    public void ALogoWithItsOwnGround_HasNoTone()
    {
        Assert.Null(LogoPalette.Of(Logo((255, 255, 255, 255), clear: 0)).Tone);
    }

    [Fact]
    public void ArtBetweenLightAndDark_HasNoTone()
    {
        Assert.Null(LogoPalette.Of(Logo((133, 133, 133, 255), clear: 0.5)).Tone);
    }

    [Fact]
    public void ALogosColor_IsItsMarks_NotItsLetterings()
    {
        // Half red, half white lettering.
        var pixels = Logo((200, 16, 46, 255), clear: 0);
        for (int at = 0; at < pixels.Length / 2; at++)
        {
            pixels[at] = 255;
        }

        Assert.Equal("#C8102E", LogoPalette.Of(pixels).Color);
    }

    [Fact]
    public void BlackAndWhiteArt_HasNoColor()
    {
        Assert.Null(LogoPalette.Of(Logo((255, 255, 255, 255), clear: 0.5)).Color);
        Assert.Null(LogoPalette.Of(Logo((0, 0, 0, 255), clear: 0.5)).Color);
    }

    [Fact]
    public void NoPixels_SayNothing()
    {
        Assert.Equal(LogoPalette.None, LogoPalette.Of([]));
        Assert.Equal(LogoPalette.None, LogoPalette.Of(new byte[Pixels * 4]));
    }

    // One color, with this part of it clear, as blue, green, red and alpha.
    private static byte[] Logo((byte Red, byte Green, byte Blue, byte Alpha) art, double clear)
    {
        byte[] pixels = new byte[Pixels * 4];
        for (int pixel = (int)(Pixels * clear); pixel < Pixels; pixel++)
        {
            (pixels[pixel * 4], pixels[(pixel * 4) + 1], pixels[(pixel * 4) + 2], pixels[(pixel * 4) + 3]) = (art.Blue, art.Green, art.Red, art.Alpha);
        }
        return pixels;
    }
}
