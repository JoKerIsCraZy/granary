namespace Granary.Core.Artwork;

/// <summary>A picture ready to draw, and how wide the card was it was made ready for.</summary>
public sealed record ReadyPicture<TPicture>(TPicture Picture, double ShownWidth)
    where TPicture : class
{
    // A card a little wider still shows it sharp; for one less than half as wide it would be scaled down too far to look well.
    private const double MostGrowth = 1.1;
    private const double LeastShare = 0.5;

    /// <summary>Whether it looks right on a card <paramref name="width"/> wide, or is better made again at that size.</summary>
    public bool Serves(double width) => width <= ShownWidth * MostGrowth && width >= ShownWidth * LeastShare;
}

/// <summary>What a decoded picture takes.</summary>
public static class DecodedPicture
{
    private const int BytesPerPixel = 4;

    /// <summary>
    /// The memory of an image of <paramref name="width"/> × <paramref name="height"/> pixels decoded <paramref name="side"/> units
    /// wide or high (<paramref name="byWidth"/>), its shape kept, on a display at <paramref name="scale"/>.
    /// </summary>
    public static long Bytes(int width, int height, int side, bool byWidth, double scale)
    {
        if (width <= 0 || height <= 0)
        {
            return 0;
        }
        double pixels = side * scale;
        double other = byWidth ? pixels * height / width : pixels * width / height;
        return (long)Math.Ceiling(pixels * other * BytesPerPixel);
    }
}

/// <summary>
/// The pictures cards showed last, decoded, up to a budget of memory, so a page seen a moment ago shows its posters sharp at
/// once, as the Android app's memory cache does; the least recently shown goes first. A picture is known by what its address
/// names (<see cref="ArtworkCacheKey.IdentityOf"/>), posters and wide pictures apart, and kept at the size shown last. Not safe
/// for several threads: bitmaps belong to the UI thread.
/// </summary>
public sealed class ReadyPictures<TPicture>(long capacityBytes)
    where TPicture : class
{
    private readonly Dictionary<(string Identity, bool IsWide), LinkedListNode<Entry>> _entries = [];
    private readonly LinkedList<Entry> _recent = new();
    private readonly long _capacity = capacityBytes >= 0
        ? capacityBytes
        : throw new ArgumentOutOfRangeException(nameof(capacityBytes), capacityBytes, "A budget of memory is not negative.");
    private long _size;

    /// <summary>The picture of <paramref name="url"/>, whatever its size (<see cref="ReadyPicture{TPicture}.Serves"/>), or null.</summary>
    public ReadyPicture<TPicture>? Find(Uri url, bool isWide)
    {
        if (!_entries.TryGetValue((ArtworkCacheKey.IdentityOf(url), isWide), out var node))
        {
            return null;
        }
        _recent.Remove(node);
        _recent.AddFirst(node);
        return node.Value.Ready;
    }

    /// <summary>Keeps <paramref name="ready"/>, which takes <paramref name="bytes"/>, in place of the one at another size.</summary>
    public void Add(Uri url, bool isWide, ReadyPicture<TPicture> ready, long bytes)
    {
        ArgumentNullException.ThrowIfNull(ready);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        var key = (ArtworkCacheKey.IdentityOf(url), isWide);
        if (_entries.TryGetValue(key, out var known))
        {
            Remove(known);
        }
        _entries[key] = _recent.AddFirst(new Entry(key, ready, bytes));
        _size += bytes;
        while (_size > _capacity)
        {
            Remove(_recent.Last!);
        }
    }

    /// <summary>Forgets them all, as when the display's scale changed: each was decoded for the old one.</summary>
    public void Clear()
    {
        _entries.Clear();
        _recent.Clear();
        _size = 0;
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        _entries.Remove(node.Value.Key);
        _recent.Remove(node);
        _size -= node.Value.Bytes;
    }

    private sealed record Entry((string Identity, bool IsWide) Key, ReadyPicture<TPicture> Ready, long Bytes);
}
