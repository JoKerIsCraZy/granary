using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>
/// The small switch the web draws in a row of the player's menus (<c>.hud-switch</c>): only a picture of the row's state. The
/// row is the button, and says the state to screen readers.
/// </summary>
internal sealed partial class HudSwitch : Grid
{
    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(nameof(IsOn), typeof(bool), typeof(HudSwitch),
        new PropertyMetadata(false, (sender, _) => ((HudSwitch)sender).Show()));

    private const float KnobTravel = 14;

    private static readonly Brush Off = new SolidColorBrush(Windows.UI.Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

    private readonly Border _knob = new()
    {
        Width = 14,
        Height = 14,
        CornerRadius = new CornerRadius(7),
        Margin = new Thickness(3, 0, 0, 0),
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
        TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(160) },
    };

    public HudSwitch()
    {
        Width = 34;
        Height = 20;
        CornerRadius = new CornerRadius(10);
        IsHitTestVisible = false;
        Children.Add(_knob);
        Show();
    }

    public bool IsOn
    {
        get => (bool)GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    private void Show()
    {
        Background = IsOn ? Theme("SiloHudLampBrush") : Off;
        _knob.Background = Theme(IsOn ? "SiloHudLampInkBrush" : "SiloHudPaperBrush");
        _knob.Translation = new Vector3(IsOn ? KnobTravel : 0, 0, 0);
    }

    private static Brush Theme(string key) => (Brush)Application.Current.Resources[key];
}
