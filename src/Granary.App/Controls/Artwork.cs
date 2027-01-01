using Granary.Core.Artwork;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace Granary.App.Controls;

/// <summary>Loads catalog artwork through the app's artwork cache (<see cref="ArtworkLoader"/>).</summary>
internal static class Artwork
{
    private static ArtworkLoader Loader => field ??= App.Services.GetRequiredService<ArtworkLoader>();

    // Posters for about four screens of a wide window, at 272 KB each (213 × 320); four times as much on a display at 200 %.
    private const long ReadyBytes = 96L * 1024 * 1024;

    // UI thread only.
    private static readonly ReadyPictures<BitmapImage> Ready = new(ReadyBytes);
    // Counts the times they were let go, so artwork still decoding then is not kept after it.
    private static int _readyRound;

    private static ILogger Logger => field ??= App.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Artwork));

    /// <summary>
    /// A bitmap of <paramref name="url"/>, decoded only as wide as the view shows it, filled when the cache has the
    /// image; it raises ImageOpened then. When the cache cannot get the image, the bitmap loads the URL itself,
    /// so a broken image still raises ImageFailed. Cancelling (the view moved on to another item) leaves it empty.
    /// </summary>
    public static BitmapImage? Load(Uri? url, int decodeWidth, CancellationToken cancellationToken = default) =>
        url is { IsAbsoluteUri: true }
            ? Filled(new BitmapImage { DecodePixelWidth = decodeWidth, DecodePixelType = DecodePixelType.Logical }, url, cancellationToken)
            : null;

    /// <summary>
    /// As <see cref="Load(Uri?, int, CancellationToken)"/>, decoded as high as the view shows it: a picture of another
    /// shape than its box (a backdrop on a poster card) then still fills it sharply.
    /// </summary>
    public static BitmapImage? LoadAtHeight(Uri? url, int decodeHeight, CancellationToken cancellationToken = default) =>
        url is { IsAbsoluteUri: true }
            ? Filled(new BitmapImage { DecodePixelHeight = decodeHeight, DecodePixelType = DecodePixelType.Logical }, url, cancellationToken)
            : null;

    /// <summary>
    /// A card's artwork, as <see cref="Load(Uri?, int, CancellationToken)"/> for a wide card <paramref name="shownWidth"/> wide
    /// and as <see cref="LoadAtHeight"/> for a poster; once decoded it is kept for the next card that shows it
    /// (<see cref="FindReady"/>).
    /// </summary>
    public static CardArtwork LoadForCard(
        Uri url, bool isWide, double shownWidth, int decodeSize, double scale, CancellationToken cancellationToken)
    {
        var bitmap = new BitmapImage { DecodePixelType = DecodePixelType.Logical };
        if (isWide)
        {
            bitmap.DecodePixelWidth = decodeSize;
        }
        else
        {
            bitmap.DecodePixelHeight = decodeSize;
        }
        var artwork = new CardArtwork(bitmap);
        int round = _readyRound;
        Fill(bitmap, url, cancellationToken, artwork, () =>
        {
            if (round == _readyRound)
            {
                // A bitmap's own pixel size is the image's, not the decode's.
                Ready.Add(url, isWide, new ReadyPicture<BitmapImage>(bitmap, shownWidth),
                    DecodedPicture.Bytes(bitmap.PixelWidth, bitmap.PixelHeight, decodeSize, isWide, scale));
            }
        });
        return artwork;
    }

    /// <summary>The artwork of <paramref name="url"/> a card showed a while ago, still decoded; null when it is not kept.</summary>
    public static ReadyPicture<BitmapImage>? FindReady(Uri url, bool isWide) => Ready.Find(url, isWide);

    /// <summary>Lets go of the kept artwork: it was decoded for another display scale, or the graphics card lost it.</summary>
    public static void ForgetReady()
    {
        _readyRound++;
        Ready.Clear();
    }

    /// <summary>
    /// A picture of <paramref name="url"/> from the cache, decoded as wide as the view shows it, once it is decoded: for a view
    /// that keeps what it shows until the next one is ready (a profile's avatar). With <paramref name="mayBeSvg"/>, for one of
    /// the server's own preset avatars only, markup the server labels SVG is drawn as SVG at that size, whatever size it
    /// declares, when <see cref="AvatarSvg"/> lets it; any other image is decoded as a bitmap. Null when the cache cannot get
    /// the image, it does not decode, its markup is refused, or the wait was cancelled.
    /// </summary>
    public static async Task<ImageSource?> PictureAsync(Uri url, int decodeWidth, bool mayBeSvg, CancellationToken cancellationToken)
    {
        InMemoryRandomAccessStream? stream;
        AvatarSvgCheck svg;
        try
        {
            (stream, svg) = await CopyCheckingSvgAsync(url, mayBeSvg, cancellationToken);
        }
        catch (Exception ex)
        {
            Loader.Invalidate(url);
            Logger.LogWarning("Artwork {Path} could not be copied for decoding: {Failure}", url.AbsolutePath, ex.Message);
            return null;
        }
        if (svg == AvatarSvgCheck.Refused)
        {
            Logger.LogWarning("Artwork {Path} is SVG that is not drawn", url.AbsolutePath);
            return null;
        }
        if (stream is null || cancellationToken.IsCancellationRequested)
        {
            stream?.Dispose();
            return null;
        }
        using (stream)
        {
            try
            {
                if (svg == AvatarSvgCheck.Drawable)
                {
                    return await SvgAsync(url, stream, decodeWidth);
                }
                var bitmap = new BitmapImage { DecodePixelWidth = decodeWidth, DecodePixelType = DecodePixelType.Logical };
                await bitmap.SetSourceAsync(stream);
                return bitmap;
            }
            catch (Exception ex)
            {
                Loader.Invalidate(url);
                Logger.LogWarning("Artwork {Path} could not be decoded: {Failure}", url.AbsolutePath, ex.Message);
                return null;
            }
        }
    }

    // Drawn by Direct2D, which knows only part of SVG: a shape styled only through a <style> sheet is drawn black (AGENTS.md),
    // and markup it cannot read fails here, so the letter shows. Its surface is the view's size in logical pixels, set before
    // the markup is read, so a drawing that declares itself huge takes no more memory than one that fits.
    private static async Task<ImageSource?> SvgAsync(Uri url, InMemoryRandomAccessStream stream, int size)
    {
        var svg = new SvgImageSource { RasterizePixelWidth = size, RasterizePixelHeight = size };
        var status = await svg.SetSourceAsync(stream);
        if (status == SvgImageSourceLoadStatus.Success)
        {
            return svg;
        }
        Loader.Invalidate(url);
        Logger.LogWarning("Artwork {Path} could not be drawn as SVG: {Status}", url.AbsolutePath, status);
        return null;
    }

    /// <summary>
    /// The bytes of <paramref name="url"/> from the cache, as a stream for Windows to read itself (Windows' media controls):
    /// the presigned address stays in the app. Null when the cache cannot get the image or the wait was cancelled.
    /// </summary>
    public static Task<InMemoryRandomAccessStream?> StreamAsync(Uri url, CancellationToken cancellationToken) => CopyAsync(url, cancellationToken);

    private static BitmapImage Filled(BitmapImage bitmap, Uri url, CancellationToken cancellationToken)
    {
        Fill(bitmap, url, cancellationToken);
        return bitmap;
    }

    // async void: whatever escapes would end the app over one image.
    private static async void Fill(
        BitmapImage bitmap, Uri url, CancellationToken cancellationToken, CardArtwork? card = null, Action? decoded = null)
    {
        try
        {
            if (await FillAsync(bitmap, url, card, cancellationToken))
            {
                decoded?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Artwork {Path} could not be shown", url.AbsolutePath);
        }
    }

    // Runs on the UI thread, which a bitmap needs: only the loader's own work and the copy leave it. True once the cache's
    // bytes are decoded.
    private static async Task<bool> FillAsync(BitmapImage bitmap, Uri url, CardArtwork? card, CancellationToken cancellationToken)
    {
        InMemoryRandomAccessStream? stream = null;
        try
        {
            stream = await CopyAsync(url, cancellationToken, card);
        }
        catch (Exception ex)
        {
            // The bytes would not copy: as an image that does not decode.
            Loader.Invalidate(url);
            Logger.LogWarning("Artwork {Path} could not be copied for decoding: {Failure}", url.AbsolutePath, ex.Message);
        }
        if (cancellationToken.IsCancellationRequested)
        {
            stream?.Dispose();
            return false;
        }
        if (stream is not null)
        {
            using (stream)
            {
                try
                {
                    await bitmap.SetSourceAsync(stream);
                    return true;
                }
                catch (Exception ex)
                {
                    // The bytes do not decode: drop them from the cache, and let the bitmap try the URL.
                    Loader.Invalidate(url);
                    Logger.LogWarning("Artwork {Path} could not be decoded: {Failure}", url.AbsolutePath, ex.Message);
                }
            }
        }
        if (!cancellationToken.IsCancellationRequested)
        {
            bitmap.UriSource = url;
        }
        return false;
    }

    // The image copied out of the cache into native memory, which the decoder reads; the lease ends with the copy, so the
    // image's chunks can go to the next one. The wait is not cancelled but checked afterwards: a recycled card would
    // otherwise throw an exception per image while the user scrolls, and the download goes on for the cache anyway.
    private static async Task<InMemoryRandomAccessStream?> CopyAsync(Uri url, CancellationToken cancellationToken, CardArtwork? card = null)
    {
        using var lease = await Loader.GetAsync(url, CancellationToken.None);
        if (lease is null || cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        card?.WasKept = lease.WasKept;
        // Off the UI thread: the stream is agile, and a write per chunk would each come back to it.
        return await Task.Run(() => NativeStreamAsync(lease.Bytes));
    }

    // As CopyAsync, for a picture that may be one of the server's preset drawings: its markup is checked (AvatarSvg) while the
    // lease holds its bytes, off the UI thread, and markup that is refused is not copied. Apart, so the cards' images take no
    // extra step.
    private static async Task<(InMemoryRandomAccessStream? Stream, AvatarSvgCheck Svg)> CopyCheckingSvgAsync(
        Uri url, bool mayBeSvg, CancellationToken cancellationToken)
    {
        using var lease = await Loader.GetAsync(url, CancellationToken.None);
        if (lease is null || cancellationToken.IsCancellationRequested)
        {
            return (null, AvatarSvgCheck.NotSvg);
        }
        return await Task.Run<(InMemoryRandomAccessStream?, AvatarSvgCheck)>(async () =>
        {
            var svg = mayBeSvg ? AvatarSvg.Check(lease.Bytes) : AvatarSvgCheck.NotSvg;
            return svg == AvatarSvgCheck.Refused ? (null, svg) : (await NativeStreamAsync(lease.Bytes), svg);
        });
    }

    // One native buffer the size of the image, filled chunk by chunk, and one write: every WinRT object .NET holds adds to
    // the collector's memory pressure (CsWinRT), and enough of it starts full collections. The stream adapter of a .NET
    // stream (AsRandomAccessStream) would also make a managed buffer as large as each read of the decoder.
    private static async Task<InMemoryRandomAccessStream> NativeStreamAsync(ArtworkBytes artwork)
    {
        var buffer = new Windows.Storage.Streams.Buffer((uint)artwork.Length);
        if (!WindowsRuntimeMarshal.TryGetDataUnsafe(buffer, out nint data))
        {
            throw new InvalidOperationException("The native buffer has no memory to copy into.");
        }
        int at = 0;
        foreach (var chunk in artwork.Chunks)
        {
            if (!MemoryMarshal.TryGetArray(chunk, out var segment))
            {
                throw new InvalidOperationException("An artwork chunk is not an array.");
            }
            Marshal.Copy(segment.Array!, segment.Offset, data + at, segment.Count);
            at += segment.Count;
        }
        buffer.Length = (uint)at;
        var stream = new InMemoryRandomAccessStream();
        try
        {
            await stream.WriteAsync(buffer);
            stream.Seek(0);
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }
}

/// <summary>A card's artwork on its way.</summary>
internal sealed class CardArtwork(BitmapImage bitmap)
{
    public BitmapImage Bitmap { get; } = bitmap;

    /// <summary>It came from this PC, known before <see cref="Bitmap"/> opens.</summary>
    public bool WasKept { get; set; }
}
