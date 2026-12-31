using Granary.Core.Texts;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls;

/// <summary>
/// The Navigation &amp; Cards settings' tiles, places and choices (badges, posters), for x:Bind in their templates: the chosen
/// one in the server's accent.
/// </summary>
public static class BadgeSettingsLook
{
    // A choice (SiloSettingsChoiceButtonStyle): the web's default button when chosen, its outline button when not.
    public static Brush ChoiceFill(bool isSelected) => isSelected ? Accent() : new SolidColorBrush(Colors.Transparent);

    public static Brush ChoiceRing(bool isSelected) => isSelected ? Accent() : new SolidColorBrush(Color.FromArgb(0xFF, 0x28, 0x28, 0x2E));

    public static Brush ChoiceText(bool isSelected) =>
        (Brush)Application.Current.Resources[isSelected ? "SiloOnPrimaryBrush" : "SiloForegroundBrush"];

    // A place on the small poster: outlined in the web's control edge, so only the chosen one is filled.
    public static Brush PlaceFill(bool isSelected) => isSelected ? Accent() : new SolidColorBrush(Colors.Transparent);

    public static Brush PlaceRing(bool isSelected) => isSelected ? Accent() : new SolidColorBrush(Color.FromArgb(0xFF, 0x6A, 0x6A, 0x74));

    public static Brush TileRing(bool isSelected) => isSelected ? Accent() : new SolidColorBrush(Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF));

    // The web's bg-primary/8.
    public static Brush TileFill(bool isSelected) => isSelected
        ? (Brush)Application.Current.Resources["SiloPrimaryTint15Brush"]
        : new SolidColorBrush(Colors.Transparent);

    public static Brush DefaultRing(bool isSelected) => isSelected ? Accent() : new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

    // An uploaded image in a list to pick from, 16 px high as the web's.
    public static ImageSource? Picture(Uri url) => Artwork.LoadAtHeight(url, 16);

    public static string AdjustName(string label) => AppText.Get("web.settings.cardOverlay.adjustLabel", ("badge", label));

    public static string MoveUpName(string label) => AppText.Get("web.settings.interface.moveUp", ("label", label));

    public static string MoveDownName(string label) => AppText.Get("web.settings.interface.moveDown", ("label", label));

    public static string ShowName(string label) => AppText.Get("granary.settings.show", ("label", label));

    // A category's chevron: down while folded, up while open.
    public static string Chevron(bool isExpanded) => isExpanded ? "\uE70E" : "\uE70D";

    public static string Folded(bool isExpanded) =>
        isExpanded ? AppText.Get("granary.settings.expanded") : AppText.Get("granary.settings.collapsed");

    private static Brush Accent() => (Brush)Application.Current.Resources["SiloPrimaryBrush"];
}
