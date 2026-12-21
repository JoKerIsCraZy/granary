namespace Granary.Core.Playback;

/// <summary>
/// How much of a title the player reads ahead of the picture, and keeps behind it for a step back (Settings → Playback →
/// This PC). More rides out a slow or unsteady network or NAS, and takes as much more memory while a title plays.
/// </summary>
public enum ReadAheadBuffer
{
    /// <summary>384 MiB ahead, 64 MiB behind.</summary>
    Default,

    /// <summary>150 MiB ahead, 50 MiB behind: the player's own sizes before this setting.</summary>
    Mb150,

    /// <summary>768 MiB ahead, 128 MiB behind.</summary>
    Mb768,

    /// <summary>1 GiB ahead, 192 MiB behind.</summary>
    Gb1,

    /// <summary>2 GiB ahead, 256 MiB behind.</summary>
    Gb2,

    /// <summary>Use the delivered stream's bitrate and this PC's connection, within a memory budget.</summary>
    Auto,
}

/// <summary>The sizes of each <see cref="ReadAheadBuffer"/>, and its name in <c>playback-device.json</c>.</summary>
public static class ReadAheadBuffers
{
    private const long MiB = 1024 * 1024;

    /// <summary>
    /// mpv's <c>demuxer-readahead-secs</c>. With the cache on, mpv's <c>cache-secs</c> stands over it and is very high by
    /// default, so the size ahead is what limits the read, not this.
    /// </summary>
    public const int AheadSeconds = 120;

    /// <summary>Every choice, in the order Settings lists them.</summary>
    public static IReadOnlyList<ReadAheadBuffer> All { get; } =
        [ReadAheadBuffer.Default, ReadAheadBuffer.Mb150, ReadAheadBuffer.Mb768, ReadAheadBuffer.Gb1, ReadAheadBuffer.Gb2, ReadAheadBuffer.Auto];

    /// <summary>How many bytes the player reads ahead, and how many it keeps behind.</summary>
    public static (long AheadBytes, long BehindBytes) Bytes(ReadAheadBuffer buffer) => buffer switch
    {
        ReadAheadBuffer.Mb150 => (150 * MiB, 50 * MiB),
        ReadAheadBuffer.Mb768 => (768 * MiB, 128 * MiB),
        ReadAheadBuffer.Gb1 => (1024 * MiB, 192 * MiB),
        ReadAheadBuffer.Gb2 => (2048 * MiB, 256 * MiB),
        _ => (384 * MiB, 64 * MiB),
    };

    /// <summary>
    /// Sizes one stream at load time. Allow a longer cushion on Wi-Fi or when Silo has already detected buffering.
    /// Keep cellular and metered reads short. Both directions together use at most one sixteenth of the runtime's
    /// memory limit, up to 1 GiB ahead and 128 MiB behind. These are cache limits, never a prefill requirement.
    /// </summary>
    public static (long AheadBytes, long BehindBytes) Automatic(long bitrateKbps, bool limited, NetworkLink link, long memoryBytes)
    {
        ArgumentNullException.ThrowIfNull(link);
        bool costly = link.IsMetered || link.Transport == NetworkTransports.Cellular;
        int seconds = costly ? 20 : limited ? 120 : link.Transport switch
        {
            NetworkTransports.Ethernet => 45,
            NetworkTransports.Wifi => 90,
            _ => 60,
        };
        // One decimal kbit/s is 125 bytes per second. Round upward to a whole MiB, then cap even bad metadata.
        double wanted = bitrateKbps > 0 ? Math.Ceiling(bitrateKbps * (125d * seconds / MiB)) : 384;
        long ahead = (long)Math.Clamp(wanted, costly ? 8 : 32, costly ? 96 : 1024) * MiB;
        long budget = memoryBytes > 0 ? Math.Min(memoryBytes / 16, 1152 * MiB) : 448 * MiB;
        long behind = Math.Min(budget / 8, Math.Clamp(ahead / 6, 4 * MiB, 128 * MiB));
        return (Math.Min(ahead, budget - behind), behind);
    }

    /// <summary>The choice's name in <c>playback-device.json</c>.</summary>
    public static string Name(ReadAheadBuffer buffer) => buffer switch
    {
        ReadAheadBuffer.Mb150 => "150mb",
        ReadAheadBuffer.Mb768 => "768mb",
        ReadAheadBuffer.Gb1 => "1gb",
        ReadAheadBuffer.Gb2 => "2gb",
        ReadAheadBuffer.Auto => "auto",
        _ => "default",
    };

    /// <summary>The choice a name stands for; <see cref="ReadAheadBuffer.Default"/> for none or one Granary does not know.</summary>
    public static ReadAheadBuffer FromName(string? name) =>
        All.FirstOrDefault(buffer => string.Equals(Name(buffer), name?.Trim(), StringComparison.OrdinalIgnoreCase));
}
