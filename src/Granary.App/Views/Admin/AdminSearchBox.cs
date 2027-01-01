using Granary.App.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Views.Admin;

/// <summary>
/// The place of a search box over an admin list: as wide as the box's hint, which says in each language what can be
/// searched, and no wider than the row it stands in. A magnifier stands at its start, as on the web.
/// </summary>
internal sealed partial class AdminSearchBox : Panel
{
    private const double Least = 240;

    private const double Most = 600;

    /// <summary>The box's padding at its end, its border and the X that clears it.</summary>
    private const double Chrome = 36;

    /// <summary>The room the magnifier takes: its place at the start, its width and the gap to the text.</summary>
    private const double IconRoom = IconStart + IconSize + 8;

    private const double IconStart = 12;

    private const double IconSize = 14;

    private readonly HudIcon _icon = AdminIcon.Draw("Search", IconSize, (Brush)Application.Current.Resources["SiloMutedBrush"]);

    private readonly double _wanted;

    public AdminSearchBox(TextBox box)
    {
        _wanted = WidthFor(box.PlaceholderText);
        // A box that takes the app's own look has no padding before it is on screen.
        var own = box.Padding == default ? (Thickness)Application.Current.Resources["TextControlThemePadding"] : box.Padding;
        box.Padding = new Thickness(IconRoom, own.Top, own.Right, own.Bottom);
        _icon.IsHitTestVisible = false;
        Children.Add(box);
        Children.Add(_icon);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = Math.Min(_wanted, availableSize.Width);
        Children[0].Measure(new Size(width, availableSize.Height));
        _icon.Measure(new Size(IconSize, IconSize));
        return new Size(width, Children[0].DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Children[0].Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));
        _icon.Arrange(new Rect(IconStart, (finalSize.Height - IconSize) / 2, IconSize, IconSize));
        return finalSize;
    }

    private static double WidthFor(string hint)
    {
        var text = new TextBlock { Text = hint, FontSize = 14, FontFamily = (FontFamily)Application.Current.Resources["SiloFontRegular"] };
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Clamp(Math.Ceiling(text.DesiredSize.Width) + Chrome + IconRoom, Least, Most);
    }
}
