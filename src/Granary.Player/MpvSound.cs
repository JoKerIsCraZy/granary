using System.Text.Json;
using Granary.Core.Playback;

namespace Granary.Player;

/// <summary>
/// This PC's sound output (<see cref="SoundOutput"/>) as mpv's options. They are not Granary's kept options: the viewer's
/// mpv.conf wins, so an option it names anywhere, in a profile or an include too, is left to it.
/// </summary>
internal static class MpvSound
{
    /// <summary>mpv's list of the devices it can open.</summary>
    public const string DeviceListProperty = "audio-device-list";

    private const string DeviceOption = "audio-device";
    private const string ExclusiveOption = "audio-exclusive";
    private const string ChannelsOption = "audio-channels";
    private const string PassthroughOption = "audio-spdif";

    private const string WasapiPrefix = "wasapi/";

    // The formats the apps pass through. mpv sends DTS-HD as one only where it is named so; "dts" is its core.
    private const string Dolby = "ac3,eac3,truehd";

    // mpv's own value of each, which is also what no choice comes to.
    private static readonly Dictionary<string, string> Defaults = new(StringComparer.Ordinal)
    {
        [DeviceOption] = "auto",
        [ExclusiveOption] = "no",
        [ChannelsOption] = "auto-safe",
        [PassthroughOption] = "",
    };

    /// <summary>The options the sound output sets, which a mpv.conf may set instead.</summary>
    public static IReadOnlySet<string> Names { get; } = Defaults.Keys.ToHashSet(StringComparer.Ordinal);

    /// <summary>What mpv holds for the option while nobody set it.</summary>
    public static string Default(string name) => Defaults[name];

    /// <param name="decodes">Nothing goes out undecoded, whatever was chosen: the title plays at another speed than 1×.</param>
    /// <param name="fileSets">The options the viewer's mpv.conf names, which are left out.</param>
    public static IReadOnlyList<KeyValuePair<string, string>> Options(SoundOutput sound, bool decodes, IReadOnlySet<string> fileSets)
    {
        ArgumentNullException.ThrowIfNull(sound);
        ArgumentNullException.ThrowIfNull(fileSets);
        KeyValuePair<string, string>[] all =
        [
            new(DeviceOption, sound.Device?.Id ?? Defaults[DeviceOption]),
            new(ExclusiveOption, sound.IsExclusive ? "yes" : "no"),
            // A list, of which mpv takes the layout nearest the title's that the device opens in: a layout alone would mix
            // stereo up, and "auto" can send a receiver more channels than it plays.
            new(ChannelsOption, sound.Speakers switch
            {
                SpeakerLayout.Stereo => "stereo",
                SpeakerLayout.Surround51 => "5.1,stereo",
                SpeakerLayout.Surround71 => "7.1,5.1,stereo",
                _ => Defaults[ChannelsOption],
            }),
            new(PassthroughOption, decodes ? "" : sound.Passthrough switch
            {
                SurroundPassthrough.Automatic => Dolby + ",dts-hd",
                SurroundPassthrough.DtsCore => Dolby + ",dts",
                SurroundPassthrough.DolbyOnly => Dolby,
                _ => "",
            }),
        ];
        return [.. all.Where(o => !fileSets.Contains(o.Key))];
    }

    /// <summary>
    /// mpv's log says the title plays on without sound, as the device did not open. Nothing else says so, and mpv tries no
    /// other device by itself.
    /// </summary>
    public static bool IsSilence(string prefix, string text) =>
        prefix == "cplayer" && text.StartsWith("Could not open/initialize audio device", StringComparison.Ordinal);

    /// <summary>
    /// The devices in mpv's <c>audio-device-list</c>, without its entries for the default; null for anything that is no list.
    /// </summary>
    public static IReadOnlyList<SoundDevice>? Devices(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }
            var devices = new List<SoundDevice>();
            foreach (var entry in document.RootElement.EnumerateArray())
            {
                if (Text(entry, "name") is { } id && id.StartsWith(WasapiPrefix, StringComparison.Ordinal) && id.Length > WasapiPrefix.Length)
                {
                    devices.Add(new SoundDevice(id, Text(entry, "description") is { } name && !string.IsNullOrWhiteSpace(name) ? name : id));
                }
            }
            return devices;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement entry, string name) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
