using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.Companion;

/// <summary>The companion's "So far": the moments of the episode, each to play on from.</summary>
public sealed partial class SoFarView : UserControl
{
    public SoFarView() => InitializeComponent();

    public SoFarViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    public Visibility Shows(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    public bool IsEmpty(IReadOnlyList<CompanionLineRow>? events) => events is not { Count: > 0 };
}
