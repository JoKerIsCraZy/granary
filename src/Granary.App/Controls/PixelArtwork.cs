using System.Runtime.InteropServices.WindowsRuntime;
using Granary.Core.Artwork;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;

namespace Granary.App.Controls;

/// <summary>Pictures whose pixels Granary changes before they show: a hidden still's blur, the grey of an episode the library lacks.</summary>
internal static class PixelArtwork
{
    /// <summary>The picture's pixels at the size asked for, on the thread pool: the decoder is agile. Null when it gives too few.</summary>
    public static async Task<BlurredPicture?> DecodeAsync(BitmapDecoder decoder, int width, int height)
    {
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)width,
            ScaledHeight = (uint)height,
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        byte[] bgra = data.DetachPixelData();
        return bgra.Length < width * height * 4 ? null : new BlurredPicture(width, height, bgra);
    }

    /// <summary>On the UI thread, which a bitmap needs.</summary>
    public static WriteableBitmap Bitmap(BlurredPicture pixels)
    {
        var bitmap = new WriteableBitmap(pixels.Width, pixels.Height);
        using (var target = bitmap.PixelBuffer.AsStream())
        {
            target.Write(pixels.Bgra);
        }
        bitmap.Invalidate();
        return bitmap;
    }
}
