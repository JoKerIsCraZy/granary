using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.Companion;

/// <summary>Lines to go back to. They are subtitle text or the AI's, and show as text, never as markup.</summary>
public sealed partial class CompanionLines : UserControl
{
    public static readonly DependencyProperty LinesProperty = DependencyProperty.Register(nameof(Lines),
        typeof(IReadOnlyList<CompanionLineRow>), typeof(CompanionLines), new PropertyMetadata(null));

    public CompanionLines() => InitializeComponent();

    public IReadOnlyList<CompanionLineRow>? Lines
    {
        get => (IReadOnlyList<CompanionLineRow>?)GetValue(LinesProperty);
        set => SetValue(LinesProperty, value);
    }

    /// <summary>The icon of a row that plays: again, or on from there.</summary>
    public string Shape { get; set; } = "RotateCcw";

    public static Visibility Hides(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    private void OnIconLoaded(object sender, RoutedEventArgs e) => ((HudIcon)sender).Shape = Shape;
}
