using System.Globalization;
using Granary.Core.Overlays;
using Granary.Core.Texts;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls;

/// <summary>The colour swatches of the subtitle look and of the badges, for x:Bind in their templates.</summary>
public static class SettingsSwatches
{
    public static Brush Fill(string hex)
    {
        uint rgb = uint.Parse(hex.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new SolidColorBrush(Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }

    // "#RRGGBB", or "#RRGGBBAA" for one that lets show through.
    public static Brush FillWithAlpha(string hex) =>
        CardBadgeViews.Brush(BadgeColor.FromHexWithAlpha(hex) ?? BadgeColor.FromHex(hex) ?? BadgeColor.Transparent);

    // The chosen colour has a white ring, the others none.
    public static Brush Ring(bool isSelected) => new SolidColorBrush(isSelected ? Colors.White : Colors.Transparent);

    // As the web's swatches of the badges' look: a ring in the accent.
    public static Brush AccentRing(bool isSelected) =>
        isSelected ? (Brush)Application.Current.Resources["SiloPrimaryBrush"] : new SolidColorBrush(Colors.Transparent);

    // "Style default" beside the swatches: muted until it is the choice.
    public static Brush DefaultText(bool isSelected) =>
        (Brush)Application.Current.Resources[isSelected ? "SiloForegroundBrush" : "SiloMutedBrush"];

    // What a screen reader adds to the chosen one.
    public static string Status(bool isSelected) => isSelected ? AppText.Get("granary.settings.selected") : "";
}
