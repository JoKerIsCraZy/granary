namespace Granary.App.Views;

/// <summary>
/// A page with a panel of its own over it (Live TV's program details): every way back closes that first, and only then leaves
/// the page (MainWindow.Trailer.cs).
/// </summary>
internal interface IPageOverlay
{
    /// <summary>Closes the open panel; false when none is open.</summary>
    bool CloseOverlay();
}
