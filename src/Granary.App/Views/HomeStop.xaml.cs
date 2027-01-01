using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views;

/// <summary>Where the frame stops for <see cref="HomePage"/>.</summary>
public sealed partial class HomeStop : PageStop
{
    public HomeStop() => InitializeComponent();

    protected override Page Make() => new HomePage();
}
