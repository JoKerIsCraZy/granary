using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls;

/// <summary>What a badge says by its colour, as the variants of the web's Badge (components/ui/badge.tsx).</summary>
public enum BadgeTone
{
    /// <summary>Filled in the server's accent: it waits for someone, such as an open issue.</summary>
    Primary,

    /// <summary>Filled in grey: settled, or only a fact.</summary>
    Secondary,

    /// <summary>A border alone.</summary>
    Outline,

    /// <summary>Filled in red: it failed.</summary>
    Destructive,

    /// <summary>Green, amber or red words on a tint of the same colour.</summary>
    Good,
    Waiting,
    Bad,
}

/// <summary>The fill, border and words of a badge in one tone, for a Border in AdminWebBadgeStyle or a pill.</summary>
public static class WebBadge
{
    private const byte TintBorder = 0x4D;
    private const byte TintFill = 0x1A;

    private static readonly Color Emerald = Color.FromArgb(0xFF, 0x34, 0xD3, 0x99);
    private static readonly Color Amber = Color.FromArgb(0xFF, 0xFB, 0xBF, 0x24);

    public static Brush Fill(BadgeTone tone) => tone switch
    {
        BadgeTone.Primary => Named("SiloPrimaryBrush"),
        BadgeTone.Secondary => new SolidColorBrush(Color.FromArgb(0xFF, 0x23, 0x23, 0x28)),
        BadgeTone.Destructive => new SolidColorBrush(Color.FromArgb(0xFF, 0xDC, 0x26, 0x26)),
        BadgeTone.Good => Tint(Emerald, TintFill),
        BadgeTone.Waiting => Tint(Amber, TintFill),
        BadgeTone.Bad => Tint(Red, TintFill),
        _ => new SolidColorBrush(Colors.Transparent),
    };

    public static Brush Border(BadgeTone tone) => tone switch
    {
        BadgeTone.Outline => Named("SiloBorderBrush"),
        BadgeTone.Good => Tint(Emerald, TintBorder),
        BadgeTone.Waiting => Tint(Amber, TintBorder),
        BadgeTone.Bad => Tint(Red, TintBorder),
        _ => new SolidColorBrush(Colors.Transparent),
    };

    public static Brush Text(BadgeTone tone) => tone switch
    {
        BadgeTone.Primary => Named("SiloOnPrimaryBrush"),
        BadgeTone.Secondary => new SolidColorBrush(Color.FromArgb(0xFF, 0xD0, 0xD0, 0xD6)),
        BadgeTone.Destructive => new SolidColorBrush(Colors.White),
        BadgeTone.Good => new SolidColorBrush(Emerald),
        BadgeTone.Waiting => new SolidColorBrush(Amber),
        BadgeTone.Bad => new SolidColorBrush(Red),
        _ => Named("SiloForegroundBrush"),
    };

    private static Color Red => ((SolidColorBrush)Named("SiloDestructiveBrush")).Color;

    private static Brush Named(string key) => (Brush)Application.Current.Resources[key];

    private static SolidColorBrush Tint(Color color, byte alpha) => new(Color.FromArgb(alpha, color.R, color.G, color.B));
}
