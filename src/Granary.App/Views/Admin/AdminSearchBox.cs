using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

/// <summary>The search boxes over the admin lists: as wide as their hint, which says in each language what can be searched.</summary>
internal static class AdminSearchBox
{
    private const double Least = 240;

    /// <summary>The web's <c>max-w-md</c>.</summary>
    private const double Most = 448;

    /// <summary>The box's padding, its border and the X that clears it.</summary>
    private const double Chrome = 48;

    public static double WidthFor(string hint)
    {
        var text = new TextBlock { Text = hint, FontSize = 14, FontFamily = (FontFamily)Application.Current.Resources["SiloFontRegular"] };
        text.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Clamp(Math.Ceiling(text.DesiredSize.Width) + Chrome, Least, Most);
    }
}
