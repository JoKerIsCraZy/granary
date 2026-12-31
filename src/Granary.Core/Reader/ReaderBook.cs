using System.Globalization;
using System.IO.Compression;
using SharpCompress.Archives.Rar;

namespace Granary.Core.Reader;

public sealed record ReaderChapter(string Title, string Text, string Html);
public sealed record ReaderHit(int Chapter, double Fraction, string Excerpt, int Offset);
public readonly record struct ReaderTarget(int Chapter, double Offset);

/// <summary>
/// A private, in-memory book. Archive members are never extracted to the device. Comics decode one page at a time.
/// Reflowable chapters expose text and a small vocabulary of markup created here, never the publisher's HTML.
/// </summary>
public sealed partial class ReaderBook : IDisposable
{
    private const int MemberLimit = 16384;
    private const int ChapterLimit = 4096;
    private const int ImageBytes = 32 * 1024 * 1024;
    private const int DocumentBytes = 12 * 1024 * 1024;
    private const int TextBudget = 48 * 1024 * 1024;
    private const int SearchLimit = 1000;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Member> _members = new(StringComparer.Ordinal);
    private readonly List<ReaderChapter> _chapters = [];
    private readonly List<long> _starts = [];
    private readonly List<Member> _images = [];
    private readonly Dictionary<string, int> _imageIds = new(StringComparer.Ordinal);
    private readonly byte[] _bytes;
    private IDisposable? _archive;
    private int _remaining = TextBudget;
    private long _length;
    private bool _closed;

    private sealed record Member(long Size, Func<Stream> Open);

    private ReaderBook(string format, byte[] bytes)
    {
        Format = format;
        _bytes = bytes;
    }

    public string Format { get; }
    public IReadOnlyList<ReaderChapter> Chapters => _chapters;
    public int PageCount => _images.Count;
    public bool IsText => _chapters.Count != 0;
    public Stream OpenStream() => new MemoryStream(_bytes, writable: false);

    internal static ReaderBook Open(string format, byte[] bytes, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var book = new ReaderBook(format, bytes);
        try
        {
            book.Load(ct);
            return book;
        }
        catch (OperationCanceledException)
        {
            book.Dispose();
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Readers for malformed ZIP, RAR and XML data report different exception types.
            book.Dispose();
            throw new InvalidDataException(null, ex);
        }
    }

    private void Load(CancellationToken ct)
    {
        switch (Format)
        {
            case "pdf":
                if (_bytes.AsSpan(0, Math.Min(_bytes.Length, 1024)).IndexOf("%PDF-"u8) < 0)
                {
                    throw new InvalidDataException();
                }
                return;
            case "epub":
                IndexZip(ct);
                LoadEpub(ct);
                break;
            case "fb2":
            case "fbz":
                if (Format == "fbz")
                {
                    IndexZip(ct);
                }
                LoadFictionBook(ct);
                break;
            case "cbz":
            case "cbr":
                if (Format == "cbr")
                {
                    IndexRar(ct);
                }
                else
                {
                    IndexZip(ct);
                }

                var natural = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);
                foreach (var key in _members.Keys.Where(IsImage).Order(natural))
                {
                    ct.ThrowIfCancellationRequested();
                    if (RegisterImage(key) is null)
                    {
                        // Skipping a page would invalidate all saved positions after it.
                        throw new InvalidDataException();
                    }
                }
                if (_images.Count == 0)
                {
                    throw new InvalidDataException();
                }
                return;
            default:
                throw new InvalidDataException();
        }

        if (_chapters.Count == 0)
        {
            throw new InvalidDataException();
        }
        foreach (var chapter in _chapters)
        {
            _starts.Add(_length);
            _length += Weight(chapter);
        }
    }

    private void IndexZip(CancellationToken ct)
    {
        var zip = new ZipArchive(OpenStream(), ZipArchiveMode.Read);
        _archive = zip;
        if (zip.Entries.Count > MemberLimit)
        {
            throw new InvalidDataException();
        }
        foreach (var entry in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (Name(entry.FullName) is { } name)
            {
                _members.TryAdd(name, new(entry.Length, entry.Open));
            }
        }
    }

    private void IndexRar(CancellationToken ct)
    {
        var rar = RarArchive.OpenArchive(OpenStream());
        _archive = rar;
        if (rar.Entries.Skip(MemberLimit).Any() || rar.IsEncrypted)
        {
            throw new InvalidDataException();
        }
        if (rar.IsSolid)
        {
            // Solid members depend on the previous members. Walk the stream once under a separate memory budget.
            using var reader = rar.ExtractAllEntries();
            int budget = 192 * 1024 * 1024;
            while (reader.MoveToNextEntry())
            {
                ct.ThrowIfCancellationRequested();
                var entry = reader.Entry;
                if (!entry.IsDirectory && Name(entry.Key) is { } key && IsImage(key))
                {
                    byte[] image = Read(new(entry.Size, reader.OpenEntryStream), Math.Min(budget, ImageBytes), ct);
                    budget -= image.Length;
                    _members.TryAdd(key, new(image.Length, () => new MemoryStream(image, writable: false)));
                }
            }
            return;
        }

        foreach (var entry in rar.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (!entry.IsDirectory && !entry.IsEncrypted && Name(entry.Key) is { } key)
            {
                _members.TryAdd(key, new(entry.Size, entry.OpenEntryStream));
            }
        }
    }

    private static string? Name(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 2048 || key.Contains(':') || key.Contains('\0'))
        {
            return null;
        }
        key = key.Replace('\\', '/');
        return key.Split('/').Any(p => p.Length == 0 || p.StartsWith('.') || p == "__MACOSX") ? null : key;
    }

    private static bool IsImage(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".bmp" or ".avif";

    private int? RegisterImage(string key)
    {
        if (_imageIds.TryGetValue(key, out int id))
        {
            return id;
        }
        if (!_members.TryGetValue(key, out var member) || member.Size is <= 0 or > ImageBytes)
        {
            return null;
        }
        id = _images.Count;
        _images.Add(member);
        _imageIds.Add(key, id);
        return id;
    }

    private static byte[] Read(Member member, int limit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (member.Size <= 0 || member.Size > limit)
        {
            throw new InvalidDataException();
        }
        using var input = member.Open();
        byte[] buffer = new byte[(int)member.Size];
        int offset = 0;
        while (offset < buffer.Length)
        {
            ct.ThrowIfCancellationRequested();
            int n = input.Read(buffer, offset, Math.Min(81920, buffer.Length - offset));
            if (n == 0)
            {
                throw new InvalidDataException();
            }
            offset += n;
        }
        if (input.ReadByte() != -1)
        {
            throw new InvalidDataException();
        }
        return buffer;
    }

    public byte[] PageImage(int index, CancellationToken ct)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            try
            {
                return Read(_images[index], ImageBytes, ct);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                throw new InvalidDataException(null, ex);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _closed = true;
            _archive?.Dispose();
            _archive = null;
        }
    }

    private static long Weight(ReaderChapter chapter) => Math.Max(1, chapter.Text.Length);

    public double Fraction(int chapter, double offset) =>
        (_starts[chapter] + ReadingPlace.Clamp(offset) * Weight(_chapters[chapter])) / _length;

    public ReaderTarget Locate(double fraction)
    {
        double offset = ReadingPlace.Clamp(fraction) * _length;
        int index = _starts.BinarySearch((long)Math.Floor(offset + 1e-8));
        if (index < 0)
        {
            index = Math.Max(0, ~index - 1);
        }
        return new ReaderTarget(index, ReadingPlace.Clamp((offset - _starts[index]) / Weight(_chapters[index])));
    }

    public IReadOnlyList<ReaderHit> Search(string query, CancellationToken ct)
    {
        query = query.Trim();
        var hits = new List<ReaderHit>();
        if (query.Length == 0)
        {
            return hits;
        }
        for (int i = 0; i < _chapters.Count; i++)
        {
            string text = _chapters[i].Text;
            int offset = 0;
            while (offset < text.Length)
            {
                ct.ThrowIfCancellationRequested();
                int match = text.IndexOf(query, offset, StringComparison.OrdinalIgnoreCase);
                if (match < 0)
                {
                    break;
                }
                int start = Math.Max(0, match - 40);
                string snippet = text.Substring(start, Math.Min(120, text.Length - start)).Replace('\n', ' ').Trim();
                hits.Add(new(i, Fraction(i, (double)match / text.Length), snippet, match));
                if (hits.Count == SearchLimit)
                {
                    return hits;
                }
                offset = match + query.Length;
            }
        }
        return hits;
    }
}
