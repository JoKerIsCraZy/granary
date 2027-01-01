using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views;

/// <summary>Where the frame stops for <see cref="LibraryPage"/>.</summary>
public sealed partial class LibraryStop : PageStop
{
    public LibraryStop() => InitializeComponent();

    protected override Page Make() => new LibraryPage();
}
