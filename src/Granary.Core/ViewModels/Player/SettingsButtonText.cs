using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player;

/// <summary>
/// What screen readers and the tooltip say of the player's settings button: the web's "Playback settings" and the quality
/// the button shows (player/components/QualityMenu.tsx), then Granary's own stream method, then the speed while it is not 1×.
/// </summary>
public static class SettingsButtonText
{
    private static string Settings => AppText.Get("web.player.quality.playbackSettings");

    /// <summary>"Playback settings, 1080p, Transcode, 1.5×"; just "Playback settings" without a server stream at 1×.</summary>
    /// <param name="quality">What the button shows of the quality, "…" while it changes; empty without a choice of one.</param>
    public static string Name(string quality, string speedBadge, StreamMethod method) =>
        Join(Settings, quality, StreamMethods.Label(method), speedBadge);

    /// <summary>"Playback settings, Direct Play": the speed shows beside the gear, so the tooltip leaves it out.</summary>
    public static string Tip(StreamMethod method) => Join(Settings, StreamMethods.Label(method));

    private static string Join(params string?[] parts) => string.Join(", ", parts.Where(part => !string.IsNullOrEmpty(part)));
}
