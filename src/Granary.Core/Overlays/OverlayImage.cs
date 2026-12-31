namespace Granary.Core.Overlays;

/// <summary>
/// An image an administrator uploaded for badges, as the server's overlay config lists it. The reference is made from the
/// image's content, so its address never changes what it shows, and anyone may read it.
/// </summary>
/// <param name="Ref">What a badge names it by: 64 hex digits and ".webp".</param>
public sealed record OverlayImage(string Ref, string Name, Uri Url, int Width, int Height)
{
    private const int DigestLength = 64;
    private const string Extension = ".webp";

    /// <summary>Its width over its height, known before it is read: a badge is laid out once.</summary>
    public double AspectRatio => Width > 0 && Height > 0 ? (double)Width / Height : 1;

    /// <summary>The form of every reference; a badge's document can hold anything.</summary>
    public static bool IsRef(string? value) =>
        value?.Length == DigestLength + Extension.Length && value.EndsWith(Extension, StringComparison.Ordinal)
        && value.AsSpan(0, DigestLength).IndexOfAnyExcept("0123456789abcdef") < 0;
}
