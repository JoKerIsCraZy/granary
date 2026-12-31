using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views.Admin;

/// <summary>
/// The web's <c>SiloDirectBadge.tsx</c>: the stream's media travels over a direct connection between the device and the
/// server. Whoever places it shows it only for such a stream.
/// </summary>
public sealed partial class SiloDirectBadge : UserControl
{
    public SiloDirectBadge()
    {
        InitializeComponent();
    }
}
