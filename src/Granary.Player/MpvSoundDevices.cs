using Granary.Core.Playback;
using Microsoft.Extensions.Logging;

namespace Granary.Player;

/// <summary>
/// The sound devices for Settings, as mpv names them, so the chosen one is the one a title asks for. Each read has an mpv of
/// its own, for just that long and with no output: the page would otherwise start the player, which browsing alone never
/// does, and its window's thread would wait for it.
/// </summary>
internal sealed class MpvSoundDevices(ILogger<MpvSoundDevices> logger) : ISoundDevices
{
    public Task<IReadOnlyList<SoundDevice>> ReadAsync(CancellationToken cancellationToken) => Task.Run(Read, cancellationToken);

    private IReadOnlyList<SoundDevice> Read()
    {
        using var mpv = new MpvClient(logger);
        foreach (string option in new[] { "load-scripts", "osc", "ytdl", "media-controls" })
        {
            mpv.TrySetOption(option, "no");
        }
        mpv.SetOption("vo", "null");
        mpv.Initialize([]);
        return MpvSound.Devices(mpv.GetString(MpvSound.DeviceListProperty)) ?? [];
    }
}
