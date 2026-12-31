using Granary.Core.Reader;

namespace Granary.Tests.Reader;

public sealed partial class ReaderTests
{
    [Theory]
    [InlineData("https://reader.granary.invalid/image/1", 1)]
    [InlineData("https://reader.granary.invalid/image/42", null)]
    [InlineData("https://reader.granary.invalid/image/../1", null)]
    [InlineData("https://reader.granary.invalid/image/1?x", null)]
    [InlineData("https://reader.granary.invalid.example/image/0", null)]
    [InlineData("file:///image/0", null)]
    public void OnlyAnIndexedLocalImageCanReachTheTypesetter(string url, int? index) =>
        Assert.Equal(index, ReaderSurface.Image(url, 42));

    [Fact]
    public void TypesettingHasNoNetworkOrFramePrivileges()
    {
        Assert.Contains("default-src 'none'", ReaderSurface.Headers);
        Assert.Contains("frame-ancestors 'none'", ReaderSurface.Headers);
        Assert.Contains("img-src 'self'", ReaderSurface.Headers);
        Assert.Contains("script-src 'self'", ReaderSurface.Headers);
        Assert.Contains("Cache-Control: no-store", ReaderSurface.Headers);
        Assert.DoesNotContain("http://", ReaderSurface.Html);
    }

    [Fact]
    public void AnAndroidReflowPositionRestoresWithinTheOriginalSection()
    {
        using var book = ReaderBook.Open("epub", Epub(), Token);
        var normalized = ReadingPlace.Reflow("""{"sectionIndex":1,"pageProgression":0.4,"bookProgression":0.8}""", .8, book);
        Assert.Equal(.4, book.Locate(normalized).Offset, 6);
        Assert.Equal(1, book.Locate(normalized).Chapter);
        Assert.Equal(.8, ReadingPlace.Reflow("""{"sectionIndex":99,"pageProgression":0.4}""", .8, book));
    }

    [Fact]
    public void OnlyHighlightsForThisFileAndMatchingTextAreApplied()
    {
        using var book = ReaderBook.Open("epub", Epub(), Token);
        var meta = System.Text.Json.Nodes.JsonNode.Parse("""{"chapter":0,"offset":8,"format":"epub","file_id":"1"}""")!.AsObject();
        var note = new Granary.Core.Api.Ebooks.EbookNote("id", "book", "highlight", "fraction:0.2", null, "First", null, null, null, null, meta);
        var file = new ReaderFile("1", "book.epub", "epub");
        Assert.True(ReaderSurface.Highlight(note, file, book, 0) is { Start: 8, Length: 5 });
        Assert.Null(ReaderSurface.Highlight(note with { SelectedText = "Other" }, file, book, 0));
        Assert.Null(ReaderSurface.Highlight(note, file with { Id = "2" }, book, 0));
        Assert.Null(ReaderSurface.Highlight(note, file, book, 1));
    }
}
