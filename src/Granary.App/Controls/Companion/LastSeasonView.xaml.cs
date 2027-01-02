using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.Companion;

/// <summary>The group of last season in "Previously on".</summary>
public sealed partial class LastSeasonView : UserControl
{
    public LastSeasonView() => InitializeComponent();

    public LastSeasonViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }
}
