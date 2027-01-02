using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>A title's facts in chips, on title pages and in a season's panel.</summary>
public sealed partial class FactChips : UserControl
{
    public static readonly DependencyProperty FactsProperty =
        DependencyProperty.Register(nameof(Facts), typeof(IReadOnlyList<DetailChip>), typeof(FactChips), new PropertyMetadata(null));

    public FactChips() => InitializeComponent();

    public IReadOnlyList<DetailChip>? Facts
    {
        get => (IReadOnlyList<DetailChip>?)GetValue(FactsProperty);
        set => SetValue(FactsProperty, value);
    }

    // Static because x:Bind functions in a template call them.
    public static Style ChipStyle(bool isAccent) => Resource(isAccent ? "SiloAccentChipStyle" : "SiloChipStyle");

    public static Style TextStyle(bool isAccent) => Resource(isAccent ? "SiloAccentChipTextStyle" : "SiloChipTextStyle");

    private static Style Resource(string key) => (Style)Application.Current.Resources[key];
}
