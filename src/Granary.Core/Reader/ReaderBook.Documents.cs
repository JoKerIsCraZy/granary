using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Granary.Core.Texts;

namespace Granary.Core.Reader;

public sealed partial class ReaderBook
{
    // FictionBook documents often declare a legacy encoding such as Windows-1251.
    static ReaderBook() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static string? Attribute(XElement node, string key) => node.Attributes().FirstOrDefault(a => a.Name.LocalName == key)?.Value;
    private static IEnumerable<XElement> Elements(XContainer node, string name) => node.Descendants().Where(n => n.Name.LocalName == name);

    // Resolve internal references only. The result can identify an archive entry, never a local path or a URL.
    private static string? Resolve(string source, string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 2048)
        {
            return null;
        }
        string path = Uri.UnescapeDataString(reference.Split('#', '?')[0]).Replace('\\', '/');
        if (path.StartsWith('/') || path.Contains(':'))
        {
            return null;
        }
        var parts = source.Split('/').SkipLast(1).ToList();
        foreach (string part in path.Split('/'))
        {
            if (part == "..")
            {
                if (parts.Count == 0)
                {
                    return null;
                }
                parts.RemoveAt(parts.Count - 1);
            }
            else if (part is not ("" or "."))
            {
                parts.Add(part);
            }
        }
        return Name(string.Join('/', parts));
    }

    private XDocument Document(string name, CancellationToken ct) =>
        _members.TryGetValue(name, out var entry) ? Parse(Read(entry, Math.Min(_remaining, DocumentBytes), ct), ct) : throw new InvalidDataException();

    private XDocument Parse(byte[] bytes, CancellationToken ct)
    {
        if (bytes.Length > _remaining || bytes.Length > DocumentBytes)
        {
            throw new InvalidDataException();
        }
        _remaining -= bytes.Length;
        var options = new XmlReaderSettings
        {
            CloseInput = true,
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            MaxCharactersInDocument = DocumentBytes,
            MaxCharactersFromEntities = 1024,
        };
        try
        {
            return ReadXml(() => XmlReader.Create(new MemoryStream(bytes, writable: false), options), ct);
        }
        catch (XmlException) when (Format == "epub" && bytes.AsSpan().Contains((byte)'&'))
        {
            // Older XHTML chapters use named characters from an external DTD. Keep DTDs disabled.
            ct.ThrowIfCancellationRequested();
            using var source = new StreamReader(new MemoryStream(bytes, writable: false), new UTF8Encoding(false, true));
            string document = source.ReadToEnd();
            string fixedText = XhtmlEntity().Replace(document, match =>
            {
                if (match.ValueSpan[0] != '&')
                {
                    return match.Value;
                }
                string value = WebUtility.HtmlDecode(match.Value);
                // Leave XML's own entities and unknown names to the XML reader.
                return value.Length == 1 && value[0] > 127 ? value : match.Value;
            });
            if (document == fixedText)
            {
                throw;
            }
            return ReadXml(() => XmlReader.Create(new StringReader(fixedText), options), ct);
        }
    }

    [GeneratedRegex(@"<!\[CDATA\[.*?\]\]>|<!--.*?-->|&[A-Za-z][A-Za-z0-9]{1,30};", RegexOptions.Singleline, 2000)]
    private static partial Regex XhtmlEntity();

    private static XDocument ReadXml(Func<XmlReader> open, CancellationToken ct)
    {
        // Limit depth and object count before constructing the tree.
        using (var scan = open())
        {
            int count = 0;
            while (scan.Read())
            {
                ct.ThrowIfCancellationRequested();
                if (scan.Depth > 80 || ++count > 200000 || scan.AttributeCount > 256)
                {
                    throw new InvalidDataException();
                }
            }
        }
        using var reader = open();
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    private void LoadEpub(CancellationToken ct)
    {
        var container = Document("META-INF/container.xml", ct);
        string opf = Resolve("", Elements(container, "rootfile").FirstOrDefault()?.Attribute("full-path")?.Value) ?? throw new InvalidDataException();
        var package = Document(opf, ct);
        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        string? nav = null;
        string? ncx = null;
        foreach (var item in Elements(package, "item"))
        {
            if (Attribute(item, "id") is not { } id || Resolve(opf, Attribute(item, "href")) is not { } key)
            {
                continue;
            }
            manifest.TryAdd(id, key);
            if (Attribute(item, "properties")?.Split(' ').Contains("nav") == true)
            {
                nav = key;
            }
            if (Attribute(item, "media-type") == "application/x-dtbncx+xml")
            {
                ncx = key;
            }
        }

        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        if (nav is not null && _members.ContainsKey(nav))
        {
            var document = Document(nav, ct);
            var menus = Elements(document, "nav").ToList();
            var menu = menus.FirstOrDefault(n => Attribute(n, "type") == "toc") ?? menus.FirstOrDefault();
            if (menu is not null)
            {
                foreach (var link in Elements(menu, "a"))
                {
                    if (Resolve(nav, Attribute(link, "href")) is { } key)
                    {
                        titles.TryAdd(key, link.Value.Trim());
                    }
                }
            }
        }
        else if (ncx is not null && _members.ContainsKey(ncx))
        {
            foreach (var point in Elements(Document(ncx, ct), "navPoint"))
            {
                var content = point.Elements().FirstOrDefault(e => e.Name.LocalName == "content");
                var label = point.Elements().FirstOrDefault(e => e.Name.LocalName == "navLabel");
                if (content is not null && label is not null && Resolve(ncx, Attribute(content, "src")) is { } key)
                {
                    titles.TryAdd(key, label.Value.Trim());
                }
            }
        }

        var spine = new List<string>();
        var targets = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in Elements(package, "itemref"))
        {
            if (Attribute(item, "linear") == "no" || !manifest.TryGetValue(Attribute(item, "idref") ?? "", out var key))
            {
                continue;
            }
            targets.TryAdd(key, spine.Count);
            spine.Add(key);
            if (spine.Count > ChapterLimit)
            {
                throw new InvalidDataException();
            }
        }
        foreach (string key in spine)
        {
            var chapter = Document(key, ct);
            var body = Elements(chapter, "body").FirstOrDefault() ?? throw new InvalidDataException();
            string? title = titles.GetValueOrDefault(key);
            if (string.IsNullOrWhiteSpace(title))
            {
                title = body.Descendants().FirstOrDefault(e => e.Name.LocalName is "h1" or "h2" or "h3")?.Value;
            }
            AddChapter(body, title, key, targets, ct);
        }
    }

    private void LoadFictionBook(CancellationToken ct)
    {
        var book = Format == "fb2" ? Parse(_bytes, ct) :
            Document(_members.Keys.FirstOrDefault(k => k.EndsWith(".fb2", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException(), ct);
        if (book.Root?.Name.LocalName != "FictionBook")
        {
            throw new InvalidDataException();
        }
        foreach (var node in Elements(book, "binary"))
        {
            ct.ThrowIfCancellationRequested();
            if (Attribute(node, "id") is { Length: > 0 and <= 512 } id && Attribute(node, "content-type") is
                "image/png" or "image/jpeg" or "image/gif" or "image/webp")
            {
                byte[] bytes = Convert.FromBase64String(node.Value);
                _members.TryAdd("#" + id, new(bytes.Length, () => new MemoryStream(bytes, writable: false)));
            }
        }

        foreach (var body in book.Root.Elements().Where(n => n.Name.LocalName == "body"))
        {
            var sections = body.Elements().Where(n => n.Name.LocalName == "section").ToList();
            // Keep body-level titles, art and epigraphs with the first section so chapter indices stay stable.
            var preamble = sections.Count == 0 ? null : body.Elements().TakeWhile(n => n.Name.LocalName != "section");
            if (sections.Count == 0)
            {
                sections.Add(body);
            }
            foreach (var section in sections)
            {
                string? title = section.Elements().FirstOrDefault(n => n.Name.LocalName == "title")?.Value;
                AddChapter(section, title, "", null, ct, preamble);
                preamble = null;
            }
        }
    }

    private void AddChapter(XElement body, string? title, string path, Dictionary<string, int>? targets, CancellationToken ct,
        IEnumerable<XElement>? preamble = null)
    {
        if (_chapters.Count >= ChapterLimit)
        {
            throw new InvalidDataException();
        }
        var html = new StringBuilder();
        var text = new StringBuilder();
        foreach (var element in preamble ?? [])
        {
            Write(element);
        }
        Write(body);
        if (string.IsNullOrWhiteSpace(title))
        {
            title = AppText.Get("web.reader.document.fallbackTitle") + " " + (_chapters.Count + 1).ToString(CultureInfo.CurrentCulture);
        }
        title = title.Trim();
        _chapters.Add(new(title[..Math.Min(title.Length, 400)], text.ToString(), html.ToString()));

        void Write(XNode node)
        {
            ct.ThrowIfCancellationRequested();
            if (node is XText run)
            {
                text.Append(run.Value);
                html.Append(WebUtility.HtmlEncode(run.Value));
                return;
            }
            if (node is not XElement element)
            {
                return;
            }
            string name = element.Name.LocalName.ToLowerInvariant();
            if (name is "script" or "style" or "iframe" or "head" or "object" or "embed" or "audio" or "video" or "form" or "math" or "foreignobject")
            {
                return;
            }
            if (name is "img" or "image")
            {
                string? reference = Attribute(element, "src") ?? Attribute(element, "href");
                string? key = path.Length == 0 ? reference : Resolve(path, reference);
                if (key is not null && (path.Length == 0 || IsImage(key)) && RegisterImage(key) is int index)
                {
                    html.Append("<img src=\"/image/").Append(index.ToString(CultureInfo.InvariantCulture)).Append("\">");
                }
                return;
            }
            if (name is "br" or "empty-line" or "hr")
            {
                html.Append(name == "hr" ? "<hr>" : "<br>");
                Break();
                return;
            }
            string? tag = name switch
            {
                "title" when path.Length == 0 => "h2",
                "subtitle" => "h3",
                "emphasis" => "em",
                "v" => "p",
                "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "div" or "b" or "em" or "strong" or "i" or "blockquote" or
                "sup" or "sub" or "u" or "del" or "s" or "small" or "pre" or "code" or "ul" or "li" or "ol" or "table" or "tr" or "td" or
                "th" or "ruby" or "rt" or "figure" or "figcaption" => name,
                _ => null,
            };
            if (name == "a" && targets is not null && Resolve(path, Attribute(element, "href")) is { } keyTo &&
                targets.TryGetValue(keyTo, out int chapter))
            {
                tag = "a";
                html.Append("<a href=\"#\" data-to=\"").Append(chapter.ToString(CultureInfo.InvariantCulture)).Append("\">");
            }
            else if (tag is not null)
            {
                html.Append('<').Append(tag).Append('>');
                if (tag == "pre")
                {
                    // HTML drops the first LF in a pre. Give it a sacrificial LF to keep source offsets intact.
                    html.Append('\n');
                }
            }
            foreach (var child in element.Nodes())
            {
                Write(child);
            }
            if (tag is not null)
            {
                html.Append("</").Append(tag).Append('>');
            }
            if (tag is "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "div" or "li" or "tr" or "blockquote" or "pre")
            {
                Break();
            }
        }

        void Break()
        {
            // Keep offsets in the searchable text aligned with the displayed document's text nodes.
            html.Append('\n');
            text.Append('\n');
        }
    }
}
