using Granary.Core.Artwork;

namespace Granary.Tests.Artwork;

public sealed class ArtworkCacheKeyTests
{
    [Fact]
    public void From_IgnoresTheSignature_SoARenewedUrlFindsTheSameImage()
    {
        string first = ArtworkCacheKey.From(new Uri("https://nas.example/silo/api/v2/artwork/movies/949/poster/w342.ab12.webp?exp=1&sig=a"));
        string renewed = ArtworkCacheKey.From(new Uri("https://nas.example/silo/api/v2/artwork/movies/949/poster/w342.ab12.webp?exp=2&sig=b"));

        Assert.Equal(first, renewed);
        Assert.Equal("https://nas.example/silo/api/v2/artwork/movies/949/poster/w342.ab12.webp", first);
    }

    [Fact]
    public void From_IgnoresObjectStorageSignatures()
    {
        string first = ArtworkCacheKey.From(new Uri("https://cdn.example/posters/heat.webp?X-Amz-Date=1&X-Amz-Signature=a%2Bb"));
        string renewed = ArtworkCacheKey.From(new Uri("https://cdn.example/posters/heat.webp?X-Amz-Date=2&X-Amz-Signature=c"));
        string token = ArtworkCacheKey.From(new Uri("https://cdn.example/posters/heat.webp?verify=1-abc"));

        Assert.Equal(first, renewed);
        Assert.Equal("https://cdn.example/posters/heat.webp", token);
    }

    [Fact]
    public void From_IgnoresTheOrderOfTheKeptParameters()
    {
        Assert.Equal(
            ArtworkCacheKey.From(new Uri("https://images.example/p.jpg?w=342&variant=card&sig=a")),
            ArtworkCacheKey.From(new Uri("https://images.example/p.jpg?sig=b&variant=card&w=342")));
    }

    [Fact]
    public void From_KeepsOtherQueryParameters_WhichMayNameADifferentImage()
    {
        string small = ArtworkCacheKey.From(new Uri("https://images.example/p.jpg?w=342&sig=a"));
        string large = ArtworkCacheKey.From(new Uri("https://images.example/p.jpg?w=780&sig=a"));

        Assert.NotEqual(small, large);
        Assert.Equal("https://images.example/p.jpg?w=342", small);
    }

    [Theory]
    [InlineData("https://nas.example/a/poster.webp", "https://nas.example/b/poster.webp")]
    [InlineData("https://nas.example/poster.webp", "https://other.example/poster.webp")]
    [InlineData("https://nas.example/poster.webp", "https://nas.example:8443/poster.webp")]
    [InlineData("https://nas.example/Poster.webp", "https://nas.example/poster.webp")]
    public void From_TellsDifferentImagesApart(string one, string other)
    {
        Assert.NotEqual(ArtworkCacheKey.From(new Uri(one)), ArtworkCacheKey.From(new Uri(other)));
    }

    [Theory]
    [InlineData("https://nas.example/silo/api/v2/artwork/movies/949/poster/w500.ab12.webp?exp=1&sig=a")]
    [InlineData("https://nas.example/api/v2/artwork/library-posters/7/poster/original.9f86d0.jpg?exp=1&sig=a")]
    [InlineData("https://bucket.example/media/series/1/backdrop/original.ab12.webp?X-Amz-Date=1&X-Amz-Signature=a")]
    [InlineData("https://cdn.example/series/1/still/w300.r1.ab12.webp?verify=1-abc")]
    public void ASizeWithARevision_InAnImageTypesDirectory_NeverChanges(string url)
    {
        Assert.True(ArtworkCacheKey.IsRevisioned(new Uri(url)));
        Assert.Equal(ArtworkCacheKey.From(new Uri(url)), ArtworkCacheKey.IdentityOf(new Uri(url)));
    }

    [Theory]
    [InlineData("https://nas.example/api/v2/artwork/movies/949/poster/w500.webp?exp=1&sig=a")]
    [InlineData("https://nas.example/api/v2/artwork/movies/949/poster/w500..webp?exp=1&sig=a")]
    [InlineData("https://nas.example/api/v2/artwork/library-posters/7.webp?exp=1&sig=a")]
    [InlineData("https://nas.example/api/v2/artwork/profile-avatars/7.ab12.webp?exp=1&sig=a")]
    [InlineData("https://images.example/t/poster/heat.v2.jpg")]
    [InlineData("https://images.example/t/poster/wide.v2.jpg")]
    [InlineData("https://images.example/t/poster/w.v2.jpg")]
    [InlineData("https://images.example/")]
    public void AnyOtherImage_MayBeReplaced_AndIsKnownByItsWholeAddress(string url)
    {
        Assert.False(ArtworkCacheKey.IsRevisioned(new Uri(url)));
        Assert.Equal(new Uri(url).AbsoluteUri, ArtworkCacheKey.IdentityOf(new Uri(url)));
    }

    [Fact]
    public void From_RefusesRelativeUrls()
    {
        Assert.Throws<ArgumentException>(() => ArtworkCacheKey.From(new Uri("/api/v2/artwork/k.webp", UriKind.Relative)));
    }

    [Fact]
    public void AnAddressWithoutAServer_IsNotRevisioned_AndKnownAsItIs()
    {
        var url = new Uri("movies/949/poster/w342.ab12.webp", UriKind.Relative);

        Assert.False(ArtworkCacheKey.IsRevisioned(url));
        Assert.Equal("movies/949/poster/w342.ab12.webp", ArtworkCacheKey.IdentityOf(url));
    }
}
