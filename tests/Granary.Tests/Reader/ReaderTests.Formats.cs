using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Granary.Core.Api.Catalog;
using Granary.Core.Reader;

namespace Granary.Tests.Reader;

public sealed partial class ReaderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("", "First.FB2.ZIP", "fbz")]
    [InlineData("zip", "001.CBZ", "cbz")]
    [InlineData("rar", "file.cbr", "cbr")]
    [InlineData(".EPUB", "book.dat", "epub")]
    [InlineData("pdf", null, "pdf")]
    [InlineData("mobi", "book.mobi", "mobi")]
    [InlineData("unknown", "book.epub", "unknown")]
    public void FormatFollowsTheServerContainerExceptForGenericArchives(string container, string? name, string expected) =>
        Assert.Equal(expected, ReaderFile.FormatOf(new FileVersion { Container = container, FileName = name }));

    [Fact]
    public void ExplicitFileThenResumeThenEpubAndNeverAnUnusableId()
    {
        var files = ReaderFile.Files([
            new() { FileId = "0", Container = "epub" },
            new() { FileId = "1", Container = "pdf" },
            new() { FileId = "2", Container = "cbz" },
            new() { FileId = "3", Container = "epub" },
            new() { FileId = "4", Container = "wav" },
            new() { FileId = "../1", Container = "fb2" },
            new() { FileId = "9007199254740993", Container = "fbz" }
        ]);
        Assert.Equal(["1", "2", "3", "9007199254740993"], files.Select(f => f.Id));
        Assert.Equal("1", ReaderFile.Choose(files, "1", "2")?.Id);
        Assert.Equal("2", ReaderFile.Choose(files, "other", "2")?.Id);
        Assert.Equal("3", ReaderFile.Choose(files, null, "0")?.Id);
        Assert.Null(ReaderFile.Choose([], null, null));
    }

    [Theory]
    [InlineData("fraction:0.45", 0.45)]
    [InlineData("fraction:1.5", 1)]
    [InlineData("fraction:NaN", 0.25)]
    [InlineData("page:8", 0.7)]
    [InlineData("page:0", 0.25)]
    [InlineData("page:88", 0.25)]
    [InlineData("epubcfi(/6/2!/4)", 0.25)]
    [InlineData("file:///etc", 0.25)]
    public void RestoreRecognizesWebAndAndroidPositionsAndFallsBackToStoredFraction(string location, double expected) =>
        Assert.Equal(expected, ReadingPlace.Restore(location, .25, 10), 6);

    [Fact]
    public void ReaderSettingsUseWebDefaultsClampUntrustedValuesAndKeepOtherClientsFields()
    {
        var config = JsonNode.Parse("""
            {"android":{"keep":true},"settings":{"fontSize":999,"margin":-1,"flow":"unknown","theme":"sepia","lineHeight":"bad","custom":2}}
            """)!.AsObject();
        var prefs = ReaderSettings.Read(config);
        Assert.Equal("sepia", prefs.Theme);
        Assert.Equal(180, prefs.FontSize);
        Assert.Equal(0, prefs.Margin);
        Assert.Equal(1.65, prefs.LineHeight);
        Assert.Equal("paginated", prefs.Flow);
        var changed = (prefs with { Theme = "dark" }).Merge(config);
        Assert.Equal("dark", changed["settings"]!["theme"]!.GetValue<string>());
        Assert.Equal("sepia", config["settings"]!["theme"]!.GetValue<string>());
        Assert.Equal(2, changed["settings"]!["custom"]!.GetValue<int>());
        Assert.True(changed["android"]!["keep"]!.GetValue<bool>());
        Assert.Equal(112, ReaderSettings.Read(new JsonObject()).FontSize);
    }

    private static byte[] Zip(params (string Name, string Text)[] entries)
    {
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, value) in entries)
            {
                using var output = archive.CreateEntry(name).Open();
                output.Write(Encoding.UTF8.GetBytes(value));
            }
        }
        return bytes.ToArray();
    }

    private static byte[] Epub(string second = "<p>Second chapter</p>") => Zip(
        ("META-INF/container.xml", """<container><rootfiles><rootfile full-path="OEBPS/book.opf"/></rootfiles></container>"""),
        ("OEBPS/book.opf", """
            <package xmlns="http://www.idpf.org/2007/opf">
              <manifest>
                <item id="b" href="text/b.xhtml"/>
                <item id="a" href="text/a%20one.xhtml"/>
                <item id="nav" properties="nav" href="nav.xhtml"/>
              </manifest>
              <spine><itemref idref="a"/><itemref idref="b"/></spine>
            </package>
            """),
        ("OEBPS/nav.xhtml", """<html><body><nav><ol><li><a href="text/b.xhtml#p">A turn</a></li></ol></nav></body></html>"""),
        ("OEBPS/text/a one.xhtml", """
            <!DOCTYPE html><html xmlns="http://www.w3.org/1999/xhtml"><head><title>Book</title></head>
            <body><h1>A start</h1><p>First <strong>chapter</strong> about &lt;maps&gt;</p></body></html>
            """),
        ("OEBPS/text/b.xhtml", "<html><body>" + second + "</body></html>"));

    [Fact]
    public void EpubFollowsTheSpineAndTocAndSearchesTheWholeBook()
    {
        using var book = ReaderBook.Open("epub", Epub(), Token);
        Assert.Equal(["A start", "A turn"], book.Chapters.Select(c => c.Title));
        Assert.Contains("<strong>chapter</strong>", book.Chapters[0].Html);
        Assert.Contains("&lt;maps&gt;", book.Chapters[0].Html);
        var hits = book.Search("CHAPTER", Token);
        Assert.Equal([0, 1], hits.Select(h => h.Chapter));
        Assert.Equal(1, book.Locate(hits[1].Fraction).Chapter);
        Assert.Empty(book.Search("  ", Token));
    }

    [Fact]
    public void EpubReadsNamedXhtmlEntitiesWithoutLoadingAnExternalDtd()
    {
        using var book = ReaderBook.Open("epub", Epub("""
            <p>Tea&nbsp;&amp; coffee &mdash; &ldquo;yes&rdquo;.</p>
            <p>&lt;maps&gt; &amp;copy; <![CDATA[&nbsp;]]></p>
            """), Token);
        Assert.Contains("Tea\u00A0& coffee — “yes”.", book.Chapters[1].Text);
        Assert.Contains("<maps> &copy; &nbsp;", book.Chapters[1].Text);
        Assert.Contains("&lt;maps&gt;", book.Chapters[1].Html);
    }

    [Fact]
    public void UndeclaredCustomEntitiesStillFailClosed() =>
        Assert.Throws<InvalidDataException>(() => ReaderBook.Open("epub", Epub("<p>&publisherResource;</p>"), Token));

    [Fact]
    public void ABookCannotInjectMarkupOrReferToTheNetworkOrFilesystem()
    {
        using var book = ReaderBook.Open("epub", Epub("""
            <script>evil()</script><iframe src="file:///x"/><style>body{display:none}</style>
            <img src="//tracking.invalid"/><img src="../../../escape.png"/><img src="data:text/html,foo"/>
            <a href="javascript:evil()">safe text</a><img onerror="evil()" src="missing.png"/>
            <p style="background:url(file:///x)" onclick="evil()">story</p>
            """), Token);
        string html = book.Chapters[1].Html;
        Assert.Contains("safe text", html);
        Assert.Contains("story", html);
        foreach (string denied in new[] { "evil", "src=", "href=", "style", "onclick", "iframe", "file:", "script", "tracking" })
        {
            Assert.DoesNotContain(denied, html, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("fb2")]
    [InlineData("fbz")]
    public void FictionBookReadsSectionsAndSkipsTheDescription(string format)
    {
        const string fb = """
            <FictionBook><description>Metadata</description><body>
            <section><title><p>Opening</p></title><p>Chapter one.</p></section>
            <section><title><p>Last</p></title><p>Chapter two.</p></section></body></FictionBook>
            """;
        using var book = ReaderBook.Open(format, format == "fb2" ? Encoding.UTF8.GetBytes(fb) : Zip(("novel.fb2", fb)), Token);
        Assert.Equal(["Opening", "Last"], book.Chapters.Select(c => c.Title));
        Assert.Empty(book.Search("Metadata", Token));
        Assert.Equal(2, book.Search("chapter", Token).Count);
    }

    [Theory]
    [InlineData("fb2")]
    [InlineData("fbz")]
    public void FictionBookReadsWindows1251AndKeepsTheBodyPreamble(string format)
    {
        const string xml = """
            <?xml version="1.0" encoding="windows-1251"?>
            <FictionBook><description>Hidden</description><body><title><p>Книга</p></title>
            <epigraph><p>Opening quotation</p></epigraph><section><p>История</p></section></body></FictionBook>
            """;
        var bytes = CodePagesEncodingProvider.Instance.GetEncoding(1251)!.GetBytes(xml);
        if (format == "fbz")
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                using var entry = zip.CreateEntry("novel.fb2").Open();
                entry.Write(bytes);
            }
            bytes = stream.ToArray();
        }

        using var book = ReaderBook.Open(format, bytes, Token);
        var content = string.Concat(book.Chapters.Select(chapter => chapter.Text));
        Assert.DoesNotContain("Hidden", content);
        Assert.Contains("Книга", content);
        Assert.Contains("История", content);
        Assert.True(content.IndexOf("Opening quotation", StringComparison.Ordinal) < content.IndexOf("История", StringComparison.Ordinal));
        Assert.Single(book.Search("Opening quotation", Token));
    }

    [Fact]
    public void TheHtmlParserConsumesOnlyTheExtraLineBreakInPre()
    {
        using var book = ReaderBook.Open("epub", Epub("<pre>\nCode</pre><p>Second</p>"), Token);
        Assert.StartsWith("<pre>\n\nCode", book.Chapters[1].Html);
        Assert.StartsWith("\nCode", book.Chapters[1].Text);
        Assert.Equal(1, Assert.Single(book.Search("Code", Token)).Offset);
    }

    [Fact]
    public void AComicWithAnOversizedIntermediatePageCannotSilentlyRenumberLaterPages()
    {
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var first = archive.CreateEntry("1.jpg").Open())
            {
                first.WriteByte(1);
            }
            using (var middle = archive.CreateEntry("2.jpg", CompressionLevel.Fastest).Open())
            {
                byte[] block = new byte[65536];
                for (int i = 0; i < 512; ++i)
                {
                    middle.Write(block);
                }
                middle.WriteByte(1);
            }
            using var last = archive.CreateEntry("3.jpg").Open();
            last.WriteByte(3);
        }
        Assert.Throws<InvalidDataException>(() => ReaderBook.Open("cbz", bytes.ToArray(), Token));
    }

    [Fact]
    public void ComicPagesUseNumericOrderAndSkipHiddenMetadata()
    {
        using var book = ReaderBook.Open("cbz", Zip(("META-INF/metadata.xml", ""), ("__MACOSX/1.jpg", "skip"),
            ("10.png", "ten"), ("2.png", "two"), ("1.png", "one"), ("../escape.jpg", "skip")), Token);
        Assert.Equal(3, book.PageCount);
        Assert.Equal("two", Encoding.UTF8.GetString(book.PageImage(1, Token)));
        Assert.Equal("ten", Encoding.UTF8.GetString(book.PageImage(2, Token)));
    }

    [Theory]
    [InlineData("epub")]
    [InlineData("fb2")]
    [InlineData("fbz")]
    [InlineData("cbz")]
    [InlineData("cbr")]
    public void IncompleteOrEmptyDocumentsFailClosed(string format) =>
        Assert.Throws<InvalidDataException>(() => ReaderBook.Open(format, Zip(("readme.txt", "not a book")), Token));

    [Fact]
    public void CancellationIsCheckedBeforeParsing()
    {
        Assert.Throws<OperationCanceledException>(() => ReaderBook.Open("epub", Epub(), new CancellationToken(true)));
    }

    [Fact]
    public void SearchIsBoundedAndProgressCoversTheLastChapter()
    {
        using var book = ReaderBook.Open("epub", Epub("<p>" + string.Concat(Enumerable.Repeat("match ", 1050)) + "</p>"), Token);
        Assert.Equal(1000, book.Search("match", Token).Count);
        Assert.Equal(1, book.Locate(1).Chapter);
        Assert.Equal(1, book.Fraction(1, 1));
        Assert.Equal(0, book.Fraction(0, 0));
    }
}
