namespace Granary.Core.Playback;

/// <summary>The devices this PC can play sound on, for Settings → Playback → Output device.</summary>
public interface ISoundDevices
{
    /// <summary>
    /// The devices that are connected now, in Windows' order, without the default as a choice of its own. Asked off the
    /// caller's thread; empty when Windows has none or does not answer.
    /// </summary>
    Task<IReadOnlyList<SoundDevice>> ReadAsync(CancellationToken cancellationToken);
}
