using Granary.Core.Artwork;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics.Imaging;

namespace Granary.App.Controls;

/// <summary>
/// The pictures of the episodes a library lacks, without their colours (<see cref="Grayscale"/>): decoded at the size shown and
/// changed off the UI thread. The latest are kept, as the cards of a season mostly show the same poster.
/// </summary>
internal static class GrayArtwork
{
    private static readonly BlurredStills Sharp = new(capacity: 8);
    private static readonly BlurredStills Blurred = new(capacity: 16);

    private static ILogger Logger => field ??= App.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(GrayArtwork));

    /// <summary>The picture for <paramref name="pixels"/> pixels across; null when it cannot be had.</summary>
    public static Task<ImageSource?> LoadAsync(Uri url, double pixels, CancellationToken cancellationToken) =>
        LoadAsync(Sharp, url, pixels, decoder => DecodeAsync(decoder, pixels), cancellationToken);

    /// <summary>The picture blurred as the web's <c>blur-xl</c>, for a box <paramref name="shownWidth"/> wide; null when it cannot be had.</summary>
    public static Task<ImageSource?> LoadBlurredAsync(Uri url, double shownWidth, CancellationToken cancellationToken) =>
        LoadAsync(Blurred, url, shownWidth, decoder => DecodeBlurredAsync(decoder, shownWidth), cancellationToken);

    private static async Task<ImageSource?> LoadAsync(BlurredStills kept, Uri url, double width, Func<BitmapDecoder, Task<BlurredPicture?>> decode,
        CancellationToken cancellationToken)
    {
        try
        {
            var picture = kept.Find(url, width);
            if (picture is null)
            {
                using var stream = await Artwork.StreamAsync(url, cancellationToken);
                if (stream is null || cancellationToken.IsCancellationRequested)
                {
                    return null;
                }
                picture = await Task.Run(async () => await decode(await BitmapDecoder.CreateAsync(stream)), CancellationToken.None);
                if (picture is null)
                {
                    return null;
                }
                kept.Add(url, width, picture);
            }
            return cancellationToken.IsCancellationRequested ? null : PixelArtwork.Bitmap(picture);
        }
        catch (Exception ex)
        {
            // The card shows its next picture, or none.
            Logger.LogWarning("The picture {Path} of a missing or upcoming episode could not be shown: {Failure}", url.AbsolutePath, ex.GetType().Name);
            return null;
        }
    }

    private static async Task<BlurredPicture?> DecodeAsync(BitmapDecoder decoder, double pixels)
    {
        int width = Math.Clamp((int)Math.Ceiling(pixels), 1, (int)decoder.PixelWidth);
        int height = Math.Max(1, (int)Math.Round(width * (double)decoder.PixelHeight / decoder.PixelWidth));
        var picture = await PixelArtwork.DecodeAsync(decoder, width, height);
        Grayscale.Apply(picture?.Bgra);
        return picture;
    }

    private static async Task<BlurredPicture?> DecodeBlurredAsync(BitmapDecoder decoder, double shownWidth)
    {
        var plan = SpoilerBlur.Plan(shownWidth, (int)decoder.PixelWidth, (int)decoder.PixelHeight);
        if (await PixelArtwork.DecodeAsync(decoder, plan.Width, plan.Height) is not { } picture)
        {
            return null;
        }
        Grayscale.Apply(picture.Bgra);
        SpoilerBlur.Blur(picture.Bgra, plan.Width, plan.Height, plan.Sigma);
        return picture;
    }
}
