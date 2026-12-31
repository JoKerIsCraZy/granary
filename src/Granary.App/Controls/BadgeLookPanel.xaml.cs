using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>Size, shape, weight, letters, shadow, colours and border of the profile's badges, on top of their style.</summary>
public sealed partial class BadgeLookPanel : UserControl
{
    public static readonly DependencyProperty LookProperty =
        DependencyProperty.Register(nameof(Look), typeof(BadgeLookViewModel), typeof(BadgeLookPanel), new PropertyMetadata(null));

    public BadgeLookPanel() => InitializeComponent();

    public BadgeLookViewModel? Look
    {
        get => (BadgeLookViewModel?)GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }
}
