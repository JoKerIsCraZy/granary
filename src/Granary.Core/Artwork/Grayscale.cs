namespace Granary.Core.Artwork;

/// <summary>A picture without its colours, as CSS's <c>grayscale(1)</c>, which Silo's web gives the episodes a library lacks.</summary>
public static class Grayscale
{
    /// <summary>Takes the colours out of BGRA pixels in place, by the weights of the CSS filter; premultiplied ones stay so.</summary>
    public static void Apply(Span<byte> bgra)
    {
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            byte gray = (byte)MathF.Round(0.0722f * bgra[i] + 0.7152f * bgra[i + 1] + 0.2126f * bgra[i + 2]);
            bgra[i] = bgra[i + 1] = bgra[i + 2] = gray;
        }
    }
}
