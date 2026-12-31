using System.Globalization;
using System.Text.Json.Nodes;
using Granary.Core.Api.Ebooks;

namespace Granary.Core.Reader;

/// <summary>The private document has one fixed address, a bundled typesetter and numbered images from the book.</summary>
public static class ReaderSurface
{
    public const string Url = "https://reader.granary.invalid/";
    public const string Script = Url + "surface.js";
    public const string Headers = "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n" +
        "Referrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\n" +
        "Content-Security-Policy: default-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'; " +
        "script-src 'self'; img-src 'self'; style-src 'unsafe-inline'";

    public const string Html = """
        <!doctype html><html><head><meta charset="utf-8">
        <style>
        *{box-sizing:border-box} html,body{height:100%;margin:0;overflow:hidden;background:#111827}
        body{display:grid;place-items:center}
        main{max-width:100%;height:100%;overflow:hidden;overflow-wrap:anywhere;outline:none;overscroll-behavior:contain}
        main.scroll{overflow:auto;scrollbar-width:thin}
        main.pad::after{content:"";display:block;break-before:column;height:1px}
        img{display:block;max-width:100%;max-height:100%;object-fit:contain;margin:auto;break-inside:avoid}
        p,li,blockquote{orphans:2;widows:2} h1,h2,h3,h4,h5,h6{break-after:avoid}
        h1:first-child,h2:first-child,p:first-child{margin-block-start:0}
        pre{white-space:pre-wrap} table{border-collapse:collapse} td,th{padding:4px}
        a{color:var(--link)} ::highlight(notes){background:#facc1588;color:inherit}
        ::highlight(found){background:#fb923ccc;color:#171717}
        </style></head><body><main tabindex="0"></main><script src="/surface.js"></script></body></html>
        """;

    public static int? Image(string uri, int count)
    {
        const string prefix = Url + "image/";
        return uri.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(uri.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int index) &&
            index >= 0 && index < count ? index : null;
    }

    public static (int Start, int Length)? Highlight(EbookNote note, ReaderFile file, ReaderBook book, int chapter)
    {
        if (note.Kind != "highlight" || string.IsNullOrEmpty(note.SelectedText) || note.SelectedText.Length > 8192 ||
            chapter < 0 || chapter >= book.Chapters.Count)
        {
            return null;
        }
        var meta = note.Metadata;
        if ((meta?["format"] is JsonValue f && f.TryGetValue<string>(out var format) && format != file.Format) ||
            (meta?["file_id"] is JsonValue i && i.TryGetValue<string>(out var id) && id != file.Id))
        {
            return null;
        }

        string text = book.Chapters[chapter].Text;
        if (meta?["chapter"] is JsonValue c && c.TryGetValue<int>(out int saved))
        {
            if (saved != chapter || meta["offset"] is not JsonValue p || !p.TryGetValue<int>(out int start) ||
                start < 0 || start > text.Length || !text.AsSpan(start).StartsWith(note.SelectedText, StringComparison.Ordinal))
            {
                return null;
            }
            return (start, note.SelectedText.Length);
        }
        // Foreign CFI ranges do not address our sanitized tree. Display only an unambiguous text match.
        int first = text.IndexOf(note.SelectedText, StringComparison.Ordinal);
        if (first < 0 || first != text.LastIndexOf(note.SelectedText, StringComparison.Ordinal) ||
            book.Chapters.Where((_, index) => index != chapter).Any(ch => ch.Text.Contains(note.SelectedText, StringComparison.Ordinal)))
        {
            return null;
        }
        return (first, note.SelectedText.Length);
    }
}
