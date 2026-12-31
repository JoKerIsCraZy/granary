namespace Granary.App.Views;

/// <summary>
/// A page with a panel of its own over it (Live TV's program details): every way back closes that first, and only then leaves
/// the page (MainWindow.Trailer.cs). What the window shows over the page's corner steps back meanwhile, for the panel to lie over it
/// (MainWindow.Activity.cs).
/// </summary>
internal interface IPageOverlay
{
    /// <summary>A panel opened or closed.</summary>
    event EventHandler? OverlayChanged;

    /// <summary>A panel is open.</summary>
    bool IsOverlayOpen { get; }

    /// <summary>Closes the open panel; false when none is open.</summary>
    bool CloseOverlay();
}
