using Granary.Core.Artwork;
using Granary.Core.LiveTv;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Windows.Graphics.Imaging;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// The palettes of the channel logos drawn so far (<see cref="LogoPalette"/>), each read once from a small copy of the logo:
/// a tile drawn again does not flicker, and a lineup of thousands reads only the logos it shows. UI thread only.
/// </summary>
internal static class LogoPalettes
{
    private const int MostKept = 1000;

    private static readonly Dictionary<string, Task<LogoPalette>> Known = new(StringComparer.Ordinal);

    private static ILogger Logger => field ??= App.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(LogoPalettes));

    /// <summary>The logo's palette; <see cref="LogoPalette.None"/> for one whose pixels cannot be read.</summary>
    public static Task<LogoPalette> GetAsync(Uri logo)
    {
        string key = ArtworkCacheKey.From(logo);
        if (!Known.TryGetValue(key, out var palette))
        {
            if (Known.Count >= MostKept)
            {
                Known.Clear();
            }
            Known[key] = palette = ReadAsync(logo);
        }
        return palette;
    }

    private static async Task<LogoPalette> ReadAsync(Uri logo)
    {
        try
        {
            using var stream = await Artwork.StreamAsync(logo, CancellationToken.None);
            return stream is null ? LogoPalette.None : await Task.Run(async () =>
            {
                var decoder = await BitmapDecoder.CreateAsync(stream);
                var transform = new BitmapTransform
                {
                    ScaledWidth = LogoPalette.Sample, ScaledHeight = LogoPalette.Sample, InterpolationMode = BitmapInterpolationMode.Fant,
                };
                var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, transform,
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
                return LogoPalette.Of(data.DetachPixelData());
            });
        }
        catch (Exception ex)
        {
            // The tile keeps its plain ground.
            Logger.LogInformation("A channel logo's colors could not be read: {Failure}", ex.GetType().Name);
            return LogoPalette.None;
        }
    }
}
