using Granary.Core.Artwork;

namespace Granary.Tests.Artwork;

public sealed class GrayscaleTests
{
    [Fact]
    public void EachPixel_BecomesTheGrayOfItsBrightness_AndKeepsItsAlpha()
    {
        // Blue, green, red, white, and a half see-through white.
        byte[] pixels = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255, 128, 128, 128, 128];

        Grayscale.Apply(pixels);

        Assert.Equal([18, 18, 18, 255, 182, 182, 182, 255, 54, 54, 54, 255, 255, 255, 255, 255, 128, 128, 128, 128], pixels);
    }
}
