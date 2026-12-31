using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// The buttons at the right of the player's bar, as the web's rail: side by side, with a hairline where one group ends and
/// the next begins (<see cref="SectionProperty"/>: the volume; the tracks; the settings), whatever order the profile gave
/// them. Buttons that do not show take no room and make no group. Public: markup can set an attached property of a public type
/// only.
/// </summary>
public sealed partial class PlayerRail : Panel
{
    /// <summary>The group a button belongs to.</summary>
    public static readonly DependencyProperty SectionProperty =
        DependencyProperty.RegisterAttached("Section", typeof(int), typeof(PlayerRail), new PropertyMetadata(0));

    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(nameof(IsCompact), typeof(bool),
        typeof(PlayerRail), new PropertyMetadata(false, (sender, _) => ((PlayerRail)sender).InvalidateMeasure()));

    private const double Gap = 6;
    private const double CompactGap = 4;
    private const double DividerHeight = 24;

    // The hairline with 6 pixels of its own on either side, besides the gaps.
    private const double DividerRoom = 13;

    // One fewer than there are buttons is all an order can need.
    private readonly Border[] _dividers = new Border[10];

    public PlayerRail()
    {
        var line = new SolidColorBrush(Windows.UI.Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        for (int i = 0; i < _dividers.Length; i++)
        {
            _dividers[i] = new Border { Width = 1, Height = DividerHeight, Background = line, IsHitTestVisible = false };
            Children.Add(_dividers[i]);
        }
    }

    /// <summary>The compact layout: closer together, without the hairlines.</summary>
    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    public static int GetSection(DependencyObject element) => (int)element.GetValue(SectionProperty);

    public static void SetSection(DependencyObject element, int value) => element.SetValue(SectionProperty, value);

    // Each layout pass of the player comes here: no allocations.
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0;
        double height = 0;
        UIElement? before = null;
        for (int i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            if (!IsShownButton(i))
            {
                continue;
            }
            width += Between(before, child) + child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
            before = child;
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double left = 0;
        int used = 0;
        UIElement? before = null;
        for (int i = 0; i < Children.Count; i++)
        {
            if (!IsShownButton(i))
            {
                continue;
            }
            var child = Children[i];
            double between = Between(before, child);
            if (before is not null && HasDivider(before, child) && used < _dividers.Length)
            {
                _dividers[used++].Arrange(new Rect(left + (between - 1) / 2, (finalSize.Height - DividerHeight) / 2, 1, DividerHeight));
            }
            left += between;
            child.Arrange(new Rect(left, 0, child.DesiredSize.Width, finalSize.Height));
            left += child.DesiredSize.Width;
            before = child;
        }
        for (; used < _dividers.Length; used++)
        {
            // Not needed: no room, so nothing of it shows.
            _dividers[used].Arrange(default);
        }
        return finalSize;
    }

    // The hairlines are the panel's first children; the buttons come after them.
    private bool IsShownButton(int index) => index >= _dividers.Length && Children[index].Visibility == Visibility.Visible;

    private bool HasDivider(UIElement before, UIElement after) => !IsCompact && GetSection(before) != GetSection(after);

    private double Between(UIElement? before, UIElement after) =>
        before is null ? 0
        : IsCompact ? CompactGap
        : HasDivider(before, after) ? 2 * Gap + DividerRoom
        : Gap;
}
