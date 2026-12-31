using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Views.Admin;

/// <summary>
/// The place of a search box over an admin list: as wide as the box's hint, which says in each language what can be
/// searched, and no wider than the row it stands in.
/// </summary>
internal sealed partial class AdminSearchBox : Panel
{
    private const double Least = 240;

    private const double Most = 600;

    /// <summary>The box's padding, its border and the X that clears it.</summary>
    private const double Chrome = 48;

    private readonly double _wanted;

    public AdminSearchBox(TextBox box)
    {
        _wanted = WidthFor(box.PlaceholderText);
        Children.Add(box);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = Math.Min(_wanted, availableSize.Width);
        Children[0].Measure(new Size(width, availableSize.Height));
        return new Size(width, Children[0].DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Children[0].Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));
        return finalSize;
    }

    private static double WidthFor(string hint)
    {
        var text = new TextBlock { Text = hint, FontSize = 14, FontFamily = (FontFamily)Application.Current.Resources["SiloFontRegular"] };
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Clamp(Math.Ceiling(text.DesiredSize.Width) + Chrome, Least, Most);
    }
}
