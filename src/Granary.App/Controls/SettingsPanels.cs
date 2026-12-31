using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// The two parts of a <see cref="SettingsGroup"/>: its title beside its rows, or above them where the page is narrow
/// (<see cref="SettingsFit"/>). It decides as it is measured, so a resized window never shows the one in the other's sizes.
/// </summary>
public sealed partial class SettingsGroupPanel : Panel
{
    private bool _isBeside;

    protected override Size MeasureOverride(Size availableSize)
    {
        var (title, rows) = (Children[0], Children[1]);
        _isBeside = SettingsFit.IsGroupBeside(availableSize.Width);
        if (_isBeside)
        {
            const double taken = SettingsFit.GroupTitleWidth + SettingsFit.GroupColumnGap;
            title.Measure(new Size(SettingsFit.GroupTitleWidth, double.PositiveInfinity));
            rows.Measure(new Size(availableSize.Width - taken, double.PositiveInfinity));
            return new Size(taken + rows.DesiredSize.Width, Math.Max(title.DesiredSize.Height, rows.DesiredSize.Height));
        }
        var full = new Size(availableSize.Width, double.PositiveInfinity);
        title.Measure(full);
        rows.Measure(full);
        return new Size(Math.Max(title.DesiredSize.Width, rows.DesiredSize.Width),
            title.DesiredSize.Height + SettingsFit.GroupRowGap + rows.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (title, rows) = (Children[0], Children[1]);
        if (_isBeside)
        {
            const double start = SettingsFit.GroupTitleWidth + SettingsFit.GroupColumnGap;
            title.Arrange(new Rect(0, 0, SettingsFit.GroupTitleWidth, finalSize.Height));
            rows.Arrange(new Rect(start, 0, Math.Max(0, finalSize.Width - start), finalSize.Height));
            return finalSize;
        }
        double top = title.DesiredSize.Height + SettingsFit.GroupRowGap;
        title.Arrange(new Rect(0, 0, finalSize.Width, title.DesiredSize.Height));
        rows.Arrange(new Rect(0, top, finalSize.Width, Math.Max(0, finalSize.Height - top)));
        return finalSize;
    }
}

/// <summary>
/// The two parts of a <see cref="SettingsRow"/>: its control at the right of its text, or under it at the left where the text
/// would be left too little room (<see cref="SettingsFit"/>).
/// </summary>
public sealed partial class SettingsRowPanel : Panel
{
    /// <summary>The control stands beside the text, as last measured, and not under it.</summary>
    public bool IsBeside { get; private set; }

    /// <summary>What the text keeps beside its control, where it holds something that gets no narrower.</summary>
    public double LeastTextWidth { get; set; } = SettingsFit.LeastTextWidth;

    protected override Size MeasureOverride(Size availableSize)
    {
        var (text, control) = (Children[0], Children[1]);
        control.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var wanted = control.DesiredSize;
        IsBeside = SettingsFit.IsRowBeside(availableSize.Width, text.DesiredSize.Width, wanted.Width, LeastTextWidth);
        if (IsBeside)
        {
            double taken = wanted.Width + SettingsFit.RowColumnGap;
            text.Measure(new Size(availableSize.Width - taken, double.PositiveInfinity));
            return new Size(text.DesiredSize.Width + taken, Math.Max(text.DesiredSize.Height, wanted.Height));
        }
        text.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        return new Size(Math.Max(text.DesiredSize.Width, wanted.Width), text.DesiredSize.Height + SettingsFit.RowGap + wanted.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (text, control) = (Children[0], Children[1]);
        var wanted = control.DesiredSize;
        if (IsBeside)
        {
            text.Arrange(new Rect(0, 0, Math.Max(0, finalSize.Width - wanted.Width - SettingsFit.RowColumnGap), finalSize.Height));
            control.Arrange(new Rect(Math.Max(0, finalSize.Width - wanted.Width), 0, wanted.Width, finalSize.Height));
            return finalSize;
        }
        text.Arrange(new Rect(0, 0, finalSize.Width, text.DesiredSize.Height));
        control.Arrange(new Rect(0, text.DesiredSize.Height + SettingsFit.RowGap, Math.Min(wanted.Width, finalSize.Width), wanted.Height));
        return finalSize;
    }
}
