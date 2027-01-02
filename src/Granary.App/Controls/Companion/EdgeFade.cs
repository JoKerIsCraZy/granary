using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace Granary.App.Controls.Companion;

internal enum FadeSide
{
    Left,
    Top,
    Right,
    Bottom,
}

/// <summary>An edge past which more lies: what scrolls runs out into the colour behind it, as the web's masks have it.</summary>
internal static class EdgeFade
{
    /// <summary>How far the web's fades reach.</summary>
    public const double Depth = 24;

    /// <summary>A strip at <paramref name="side"/> of <paramref name="behind"/>, unseen until it is given an opacity.</summary>
    public static Border Make(FadeSide side, Color behind)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(side == FadeSide.Right ? 1 : 0, side == FadeSide.Bottom ? 1 : 0),
            EndPoint = new Point(side == FadeSide.Left ? 1 : 0, side == FadeSide.Top ? 1 : 0),
        };
        brush.GradientStops.Add(new GradientStop { Offset = 0, Color = behind });
        brush.GradientStops.Add(new GradientStop { Offset = 1, Color = Color.FromArgb(0, behind.R, behind.G, behind.B) });
        bool isUpright = side is FadeSide.Left or FadeSide.Right;
        return new Border
        {
            Width = isUpright ? Depth : double.NaN,
            Height = isUpright ? double.NaN : Depth,
            HorizontalAlignment = side switch { FadeSide.Left => HorizontalAlignment.Left, FadeSide.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch },
            VerticalAlignment = side switch { FadeSide.Top => VerticalAlignment.Top, FadeSide.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Stretch },
            Background = brush,
            IsHitTestVisible = false,
            Opacity = 0,
        };
    }

    public static Color ColorOf(string brush) => ((SolidColorBrush)Application.Current.Resources[brush]).Color;

    /// <summary>The colour that <paramref name="over"/> makes where it lies on <paramref name="under"/>.</summary>
    public static Color Blend(Color over, Color under)
    {
        return Color.FromArgb(under.A, Mix(over.R, under.R), Mix(over.G, under.G), Mix(over.B, under.B));

        byte Mix(byte top, byte bottom) => (byte)(bottom + (top - bottom) * over.A / 255);
    }
}
