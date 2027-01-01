using Granary.Core.Artwork;

namespace Granary.Tests.Artwork;

/// <summary>The pictures cards showed last, kept decoded so a page opened again shows them sharp at once.</summary>
public sealed class ReadyPicturesTests
{
    private const long Size = 100;

    private static Uri Poster(string name, string signature = "a") =>
        new($"https://silo.test/media/api/v2/artwork/movies/{name}/poster/w500.ab12.webp?exp=1&sig={signature}");

    private static ReadyPicture<string> Ready(string picture, double width = 200) => new(picture, width);

    [Fact]
    public void APictureShownBefore_IsFound_AlsoUnderARenewedSignature()
    {
        var pictures = new ReadyPictures<string>(10 * Size);

        pictures.Add(Poster("1"), isWide: false, Ready("one"), Size);

        Assert.Equal("one", pictures.Find(Poster("1", signature: "b"), isWide: false)?.Picture);
        Assert.Null(pictures.Find(Poster("2"), isWide: false));
    }

    [Fact]
    public void APictureThatCanBeReplacedInPlace_IsFoundOnlyUnderItsWholeAddress()
    {
        var pictures = new ReadyPictures<string>(10 * Size);
        var first = new Uri("https://silo.test/api/v2/artwork/library-posters/7.webp?exp=1&sig=a");

        pictures.Add(first, isWide: false, Ready("one"), Size);

        Assert.NotNull(pictures.Find(first, isWide: false));
        Assert.Null(pictures.Find(new Uri("https://silo.test/api/v2/artwork/library-posters/7.webp?exp=2&sig=b"), isWide: false));
    }

    [Fact]
    public void APosterAndAWidePictureOfOneAddress_AreKeptApart()
    {
        var pictures = new ReadyPictures<string>(10 * Size);

        pictures.Add(Poster("1"), isWide: true, Ready("wide"), Size);
        Assert.Null(pictures.Find(Poster("1"), isWide: false));
        pictures.Add(Poster("1"), isWide: false, Ready("poster"), Size);

        Assert.Equal("wide", pictures.Find(Poster("1"), isWide: true)?.Picture);
        Assert.Equal("poster", pictures.Find(Poster("1"), isWide: false)?.Picture);
    }

    [Fact]
    public void PastTheBudget_TheLeastRecentlyShownGoes()
    {
        var pictures = new ReadyPictures<string>(2 * Size);
        pictures.Add(Poster("1"), isWide: false, Ready("one"), Size);
        pictures.Add(Poster("2"), isWide: false, Ready("two"), Size);
        Assert.NotNull(pictures.Find(Poster("1"), isWide: false));

        pictures.Add(Poster("3"), isWide: false, Ready("three"), Size);

        Assert.NotNull(pictures.Find(Poster("1"), isWide: false));
        Assert.Null(pictures.Find(Poster("2"), isWide: false));
        Assert.NotNull(pictures.Find(Poster("3"), isWide: false));
    }

    [Fact]
    public void APictureMadeAgainAtAnotherSize_TakesThePlaceOfTheOneBefore()
    {
        var pictures = new ReadyPictures<string>(2 * Size);
        pictures.Add(Poster("1"), isWide: false, Ready("small", 100), Size);
        pictures.Add(Poster("1"), isWide: false, Ready("large", 300), Size);
        pictures.Add(Poster("2"), isWide: false, Ready("two"), Size);

        // Were the first still counted, the budget would be used up.
        Assert.Equal("large", pictures.Find(Poster("1"), isWide: false)?.Picture);
        Assert.NotNull(pictures.Find(Poster("2"), isWide: false));
    }

    [Fact]
    public void APictureLargerThanTheBudget_IsNotKept()
    {
        var pictures = new ReadyPictures<string>(Size);

        pictures.Add(Poster("1"), isWide: false, Ready("one"), 2 * Size);

        Assert.Null(pictures.Find(Poster("1"), isWide: false));
    }

    [Fact]
    public void Cleared_ItHoldsNothing_AndHasItsWholeBudgetAgain()
    {
        var pictures = new ReadyPictures<string>(Size);
        pictures.Add(Poster("1"), isWide: false, Ready("one"), Size);

        pictures.Clear();

        Assert.Null(pictures.Find(Poster("1"), isWide: false));
        pictures.Add(Poster("2"), isWide: false, Ready("two"), Size);
        Assert.NotNull(pictures.Find(Poster("2"), isWide: false));
    }

    [Theory]
    [InlineData(500, 750, 300, false, 1, 200 * 300 * 4)]
    [InlineData(500, 750, 300, false, 2, 400 * 600 * 4)]
    [InlineData(1280, 720, 320, true, 1, 320 * 180 * 4)]
    [InlineData(0, 0, 300, false, 1, 0)]
    public void ADecodedPicture_TakesTheMemoryOfTheSizeItIsShownAt(int width, int height, int side, bool byWidth, double scale, long bytes) =>
        Assert.Equal(bytes, DecodedPicture.Bytes(width, height, side, byWidth, scale));

    [Theory]
    [InlineData(200, true)]
    [InlineData(219, true)]
    [InlineData(221, false)]
    [InlineData(101, true)]
    [InlineData(99, false)]
    public void APicture_ServesCardsUpToATenthWider_AndDownToHalfAsWide(double width, bool serves) =>
        Assert.Equal(serves, Ready("one", 200).Serves(width));

    [Fact]
    public void ANegativeBudget_IsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReadyPictures<object>(-1));
}
