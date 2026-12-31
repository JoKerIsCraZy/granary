using Granary.Core.Navigation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// The row of a <see cref="PageHeader"/>: its first child, the title, at the start and its second, the buttons, at the end,
/// their tops level. Buttons that do not fit beside the title go under it, still at the end (<see cref="PageHeaderLayout"/>).
/// </summary>
internal sealed partial class PageHeaderPanel : Panel
{
    private bool _wraps;

    /// <summary>Room kept free at the end, for the activity indicator over the page's corner.</summary>
    public double EndInset
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                InvalidateMeasure();
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (title, buttons) = (Children[0], Children[1]);
        double width = Math.Max(0, availableSize.Width - EndInset);
        buttons.Measure(new Size(width, double.PositiveInfinity));
        // On one line first, as flex-wrap decides by what each would like to have.
        title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double beside = buttons.DesiredSize.Width > 0 ? buttons.DesiredSize.Width + PageHeaderLayout.ColumnGap : 0;
        _wraps = PageHeaderLayout.Wraps(width, title.DesiredSize.Width, buttons.DesiredSize.Width);
        title.Measure(new Size(Math.Max(0, _wraps ? width : width - beside), double.PositiveInfinity));

        double used = _wraps ? Math.Max(title.DesiredSize.Width, buttons.DesiredSize.Width) : title.DesiredSize.Width + beside;
        double height = _wraps
            ? title.DesiredSize.Height + PageHeaderLayout.RowGap + buttons.DesiredSize.Height
            : Math.Max(title.DesiredSize.Height, buttons.DesiredSize.Height);
        return new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : used + EndInset, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (title, buttons) = (Children[0], Children[1]);
        double width = Math.Max(0, finalSize.Width - EndInset);
        var size = buttons.DesiredSize;
        double beside = !_wraps && size.Width > 0 ? size.Width + PageHeaderLayout.ColumnGap : 0;
        title.Arrange(new Rect(0, 0, Math.Max(0, width - beside), title.DesiredSize.Height));
        buttons.Arrange(new Rect(Math.Max(0, width - size.Width), _wraps ? title.DesiredSize.Height + PageHeaderLayout.RowGap : 0, size.Width, size.Height));
        return finalSize;
    }
}
