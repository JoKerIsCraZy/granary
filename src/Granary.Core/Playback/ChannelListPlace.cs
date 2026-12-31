namespace Granary.Core.Playback;

/// <summary>
/// The room the channel list takes in the player while it is open (the web's <c>.tv-channel-tray</c> in <c>live-tv.css</c>):
/// a strip at the right with the picture beside it, or on a small upright window a sheet with the picture above it.
/// </summary>
/// <param name="Width">How wide the list is.</param>
/// <param name="Height">How tall it is.</param>
/// <param name="IsSheet">It lies under the picture.</param>
public readonly record struct ChannelListPlace(double Width, double Height, bool IsSheet)
{
    // In the web's rem of 16 pixels: 20, 26, 42 and 48.
    private const double Narrowest = 320;
    private const double WidestUpright = 416;
    private const double Widest = 672;
    private const double SheetBelow = 768;

    /// <summary>The list's place in a player of this size.</summary>
    public static ChannelListPlace For(double width, double height)
    {
        bool isUpright = height >= width;
        if (isUpright && width < SheetBelow)
        {
            double picture = Math.Min(width * 0.5625, height * 0.36);
            return new(width, height - picture, IsSheet: true);
        }
        double room = isUpright
            ? Math.Clamp(width * 0.4, Narrowest, WidestUpright)
            : Math.Min(Widest, Math.Max(Narrowest, width * 0.48));
        return new(Math.Min(room, width), height, IsSheet: false);
    }
}
