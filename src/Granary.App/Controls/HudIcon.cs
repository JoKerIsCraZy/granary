using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>
/// One of <see cref="HudIcons"/> in markup, in the colour of its foreground. It draws a shape of its own: a binding to
/// <see cref="HudIcons.Draw"/> gives every icon with the same name and size one shape, and a shape in two icons fails as the
/// page opens.
/// </summary>
public sealed partial class HudIcon : PathIcon
{
    public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register(nameof(Shape), typeof(string),
        typeof(HudIcon), new PropertyMetadata("", (sender, _) => ((HudIcon)sender).Draw()));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(nameof(Size), typeof(double),
        typeof(HudIcon), new PropertyMetadata(0d, (sender, _) => ((HudIcon)sender).Draw()));

    /// <summary>A screen reader passes it by: what it stands for is said by the text beside it or its button's name.</summary>
    public HudIcon() => AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);

    /// <summary>The icon's name in <see cref="HudIcons"/>.</summary>
    public string Shape
    {
        get => (string)GetValue(ShapeProperty);
        set => SetValue(ShapeProperty, value);
    }

    /// <summary>Its width and height.</summary>
    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    private void Draw()
    {
        if (string.IsNullOrEmpty(Shape) || Size <= 0)
        {
            return;
        }
        Width = Height = Size;
        Data = HudIcons.Draw(Shape, Size);
    }
}
