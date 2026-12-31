namespace Granary.Core.Playback;

/// <summary>
/// How the player's controls sit at a width of the player, in the web's steps (<c>player-hud.css</c> and the container
/// queries of <c>PlayerControls.tsx</c>). A wide player has the title, the transport and the labelled buttons on one line
/// under the seek bar; a narrower one drops the labels, then the volume slider, then changes to the compact layout, whose
/// More menu holds what no longer fits. Two widths of the same step are equal.
/// </summary>
public sealed record PlayerHudLayout
{
    // The web's breakpoints, in rem of 16 pixels: 40, 48, 60, 64, 80, 96 and 100.
    private const double ChapterCutsFrom = 640;
    private const double TransportInRowFrom = 768;
    private const double CompactSettingsLabelFrom = 960;
    private const double FullFrom = 1024;
    private const double SliderFrom = 1280;
    private const double RailLabelsFrom = 1536;
    private const double WideSliderFrom = 1600;

    // What a live channel's row takes with everything in it: the phone remote's icon and a running sleep timer are Granary's own.
    private const double LiveRowFrom = 560;

    private PlayerHudLayout(double width, bool isLive)
    {
        IsLive = isLive;
        IsNarrow = width < TransportInRowFrom;
        VolumeSliderWidth = width is >= SliderFrom and < WideSliderFrom ? 72 : 96;
        CutsAtChapters = width >= ChapterCutsFrom;
        ShowsVolumeSlider = width >= SliderFrom;
        IsCompact = width < (isLive ? LiveRowFrom : FullFrom);
        if (isLive)
        {
            return;
        }
        IsTransportOverPicture = IsNarrow;
        ShowsRailLabels = width >= RailLabelsFrom;
        ShowsSettingsLabel = ShowsVolumeSlider || (IsCompact && width >= CompactSettingsLabelFrom);
    }

    /// <summary>
    /// A live channel's controls (the web's <c>LiveControls.tsx</c>): Play and the skips at the left, the few buttons at the
    /// right, in one row at every width. In the compact layout the volume and the sleep timer are in More.
    /// </summary>
    public bool IsLive { get; }

    /// <summary>Below 768 pixels: a channel's Exit loses its word.</summary>
    public bool IsNarrow { get; }

    /// <summary>The compact layout: the times beside the seek bar, and Volume, Audio and Chapters in More.</summary>
    public bool IsCompact { get; }

    /// <summary>The transport stands in the middle of the picture instead of between the title and the buttons.</summary>
    public bool IsTransportOverPicture { get; }

    /// <summary>Audio, Subtitles and Chapters say what is on: "English 5.1", "Off", "Chapters".</summary>
    public bool ShowsRailLabels { get; }

    /// <summary>The settings gear says the quality.</summary>
    public bool ShowsSettingsLabel { get; }

    /// <summary>The volume slider stands beside Mute; without room it rises above Mute under the pointer or focus.</summary>
    public bool ShowsVolumeSlider { get; }

    /// <summary>The slider's width in pixels.</summary>
    public double VolumeSliderWidth { get; }

    /// <summary>The seek bar is cut where chapters start.</summary>
    public bool CutsAtChapters { get; }

    /// <summary>The narrowest step: less room around the controls and between them.</summary>
    public bool IsTight => !CutsAtChapters;

    /// <summary>
    /// Where the transport starts in the compact row: in the middle, or as far left of it as the buttons at the right need.
    /// Every width is in pixels; <paramref name="gap"/> stays free before the buttons.
    /// </summary>
    public static double CompactTransportLeft(double width, double transport, double buttons, double gap) =>
        Math.Max(0, Math.Min((width - transport) / 2, width - buttons - gap - transport));

    /// <summary>The layout of a player <paramref name="width"/> pixels wide.</summary>
    public static PlayerHudLayout For(double width, bool isLive = false) => new(width, isLive);
}
