namespace Granary.App.Controls.LiveTv;

/// <summary>
/// A channel's card or row inside its list's button. The arrow keys treat the button as any other card's
/// (MainWindow.Remote.cs), and a remote's Menu key opens its menu.
/// </summary>
internal interface ITvCard
{
    bool ShowMenuFromKey();

    /// <summary>A remote's Play watches the channel, as OK does.</summary>
    bool WatchFromKey();
}
