using Granary.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>A season's poster, overview, actions, cast and crew over its episodes.</summary>
public sealed partial class SeasonDetailsPanel : UserControl
{
    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(nameof(ViewModel), typeof(ItemDetailViewModel), typeof(SeasonDetailsPanel), new PropertyMetadata(null));

    public SeasonDetailsPanel() => InitializeComponent();

    /// <summary>The season.</summary>
    public ItemDetailViewModel? ViewModel
    {
        get => (ItemDetailViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    // Static because x:Bind functions in markup call it: a read under way, or one that failed, before there is anything to show.
    public static Visibility IsWaiting(bool state, bool showsDetails) => state && !showsDetails ? Visibility.Visible : Visibility.Collapsed;

    private void OnActionErrorClosed(InfoBar sender, object args) => ViewModel?.DismissActionError();
}
