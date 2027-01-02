namespace Granary.Core.Playback;

/// <summary>
/// How this PC plays a title's sound (Settings → Playback → Sound), kept on the PC because every PC has its own speakers.
/// The player takes a change at once; an option the viewer's mpv.conf names stays the file's. As it is made, it is how
/// Granary plays without any choice: on Windows' default device, in the channels Windows is set up for, beside other apps,
/// with every format decoded here.
/// </summary>
public sealed record SoundOutput
{
    public static SoundOutput Default { get; } = new();

    /// <summary>The device titles play on; null for Windows' default, wherever that moves to.</summary>
    public SoundDevice? Device { get; init; }

    public SpeakerLayout Speakers { get; init; }

    public SurroundPassthrough Passthrough { get; init; }

    /// <summary>The player has the device to itself while a title is open, past Windows' mixer: other apps are silent.</summary>
    public bool IsExclusive { get; init; }
}

/// <summary>A device Windows plays sound on.</summary>
/// <param name="Id">The player's name for it, which stays the same when Windows or the viewer renames it.</param>
/// <param name="Name">What Windows calls it, such as "Speakers (Realtek Audio)".</param>
public sealed record SoundDevice(string Id, string Name);

/// <summary>The most channels the player sends to the device.</summary>
public enum SpeakerLayout
{
    /// <summary>What Windows has the device set up for; stereo where the player has the device to itself and cannot ask.</summary>
    Automatic,
    Stereo,
    Surround51,
    Surround71,
}

/// <summary>
/// Which surround formats go to the sound system undecoded, as Silo's Android TV app offers them
/// (<c>SurroundPassthroughMode</c>). Off at first, not Automatic as there: most PCs play on their own speakers, and the
/// volume and other apps have no say over an undecoded sound.
/// </summary>
public enum SurroundPassthrough
{
    /// <summary>Nothing: every format is decoded here.</summary>
    Off,

    /// <summary>Every format the device takes; the player decodes what it refuses.</summary>
    Automatic,

    /// <summary>The same, but DTS-HD goes out as its standard DTS core.</summary>
    DtsCore,

    /// <summary>The Dolby formats only.</summary>
    DolbyOnly,
}

/// <summary>The choices of <see cref="SoundOutput"/> in the order Settings lists them, and their names in <c>playback-device.json</c>.</summary>
public static class SoundChoices
{
    public static IReadOnlyList<SpeakerLayout> Speakers { get; } =
        [SpeakerLayout.Automatic, SpeakerLayout.Stereo, SpeakerLayout.Surround51, SpeakerLayout.Surround71];

    /// <summary>In the Android TV app's order.</summary>
    public static IReadOnlyList<SurroundPassthrough> Passthrough { get; } =
        [SurroundPassthrough.Automatic, SurroundPassthrough.DtsCore, SurroundPassthrough.DolbyOnly, SurroundPassthrough.Off];

    public static string Name(SpeakerLayout speakers) => speakers switch
    {
        SpeakerLayout.Stereo => "stereo",
        SpeakerLayout.Surround51 => "5.1",
        SpeakerLayout.Surround71 => "7.1",
        _ => "automatic",
    };

    /// <summary>The Android TV app's own names.</summary>
    public static string Name(SurroundPassthrough passthrough) => passthrough switch
    {
        SurroundPassthrough.Automatic => "automatic",
        SurroundPassthrough.DtsCore => "dts_core",
        SurroundPassthrough.DolbyOnly => "dolby_only",
        _ => "off",
    };

    /// <summary>The layout by its name; a name Granary does not know is Automatic.</summary>
    public static SpeakerLayout SpeakersFrom(string? name) => Speakers.FirstOrDefault(s => Name(s) == name);

    /// <summary>The passthrough by its name; a name Granary does not know is Off.</summary>
    public static SurroundPassthrough PassthroughFrom(string? name) => Passthrough.FirstOrDefault(p => Name(p) == name);
}
