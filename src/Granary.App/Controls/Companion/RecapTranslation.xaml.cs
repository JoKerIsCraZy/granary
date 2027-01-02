using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.Companion;

/// <summary>A recap's translation: how it stands, and "Show original" or "Show translation".</summary>
public sealed partial class RecapTranslation : UserControl
{
    public RecapTranslation() => InitializeComponent();

    public RecapTranslationViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    public Visibility Shows(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility ShowsRow(string? status, string? toggle) => Shows(status + toggle);
}
