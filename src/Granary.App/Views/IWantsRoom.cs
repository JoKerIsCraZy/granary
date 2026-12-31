namespace Granary.App.Views;

/// <summary>
/// A page that wants the room the sidebar takes, by what it shows (Live TV's guide, not its On Now): while it does, the sidebar is the
/// narrow rail it is beside a title's page, as the web's <c>lib/sidebarImmersion.ts</c> has it.
/// </summary>
internal interface IWantsRoom
{
    event EventHandler? WantsRoomChanged;

    bool WantsRoom { get; }
}
