using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>A setting's choices as buttons, under its name.</summary>
public sealed partial class SettingsChoices : UserControl
{
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(SettingsChoices), new PropertyMetadata(""));

    public static readonly DependencyProperty ShowsLabelProperty =
        DependencyProperty.Register(nameof(ShowsLabel), typeof(bool), typeof(SettingsChoices), new PropertyMetadata(true));

    public static readonly DependencyProperty ChoicesProperty =
        DependencyProperty.Register(nameof(Choices), typeof(IReadOnlyList<SettingsChoice>), typeof(SettingsChoices), new PropertyMetadata(null));

    public SettingsChoices() => InitializeComponent();

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>False where the words around the choices name them already; screen readers hear the name all the same.</summary>
    public bool ShowsLabel
    {
        get => (bool)GetValue(ShowsLabelProperty);
        set => SetValue(ShowsLabelProperty, value);
    }

    public IReadOnlyList<SettingsChoice>? Choices
    {
        get => (IReadOnlyList<SettingsChoice>?)GetValue(ChoicesProperty);
        set => SetValue(ChoicesProperty, value);
    }
}
