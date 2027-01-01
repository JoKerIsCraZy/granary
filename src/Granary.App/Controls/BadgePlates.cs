using System.Runtime.InteropServices.WindowsRuntime;
using Granary.Core.Overlays;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Granary.App.Controls;

/// <summary>The badges' shapes as pictures, each made once and shown by every badge of that shape. UI thread only.</summary>
internal static class BadgePlates
{
    // A profile's badges come in a few colours and one size; a grid's width changes their size as it is dragged.
    private const int MostPictures = 300;

    private static readonly Dictionary<BadgePlate, WriteableBitmap> Pictures = [];
    private static readonly Dictionary<double, ScaleTransform> Transforms = [];

    public static WriteableBitmap Picture(BadgePlate plate)
    {
        if (Pictures.TryGetValue(plate, out var known))
        {
            return known;
        }
        if (Pictures.Count >= MostPictures)
        {
            Pictures.Clear();
            Transforms.Clear();
        }
        var picture = new WriteableBitmap(plate.PixelWidth, plate.PixelHeight);
        using (var pixels = picture.PixelBuffer.AsStream())
        {
            pixels.Write(plate.Draw());
        }
        Pictures[plate] = picture;
        return picture;
    }

    /// <summary>Draws a picture laid out at its own size so that each of its pixels is one of the screen's.</summary>
    public static ScaleTransform PixelForPixel(double density)
    {
        if (!Transforms.TryGetValue(density, out var transform))
        {
            transform = new ScaleTransform { ScaleX = 1 / density, ScaleY = 1 / density };
            Transforms[density] = transform;
        }
        return transform;
    }
}
