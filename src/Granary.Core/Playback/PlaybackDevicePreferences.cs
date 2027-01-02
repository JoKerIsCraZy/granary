using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Playback;

/// <summary>
/// This PC's own playback choices: they are about its hardware, so they stay with the PC, not with a server's profile.
/// </summary>
public interface IPlaybackDevicePreferences
{
    /// <summary>
    /// Direct play without full hardware decoding: HEVC, VP9, AV1 and HDR originals are played here, decoded on the CPU
    /// where the GPU cannot, instead of transcoded by the server (<see cref="Api.Playback.PlaybackReportBuilder.Build"/>).
    /// </summary>
    bool DecodesInSoftware { get; }

    /// <summary>What Up and Down do in the player while focus is on the picture.</summary>
    PlayerUpDown UpDown { get; }

    /// <summary>
    /// How much of a title the player reads ahead (<see cref="ReadAheadBuffer"/>); the player reads it as each title opens,
    /// and the viewer's mpv.conf wins over it. <see cref="ReadAheadBuffer.Default"/> at first.
    /// </summary>
    ReadAheadBuffer ReadAhead { get; }

    /// <summary>
    /// How titles sound on this PC (Settings → Playback → Sound); the viewer's mpv.conf wins over it.
    /// <see cref="SoundOutput.Default"/> at first.
    /// </summary>
    SoundOutput Sound { get; }

    /// <summary>Raised on the caller's thread when <see cref="Sound"/> changed, so a title that plays follows.</summary>
    event EventHandler? SoundChanged;

    /// <summary>The player's time ends with the time left, not the duration: the viewer's last click on it; off by default.</summary>
    bool TimeLeft { get; }

    /// <summary>
    /// How many episodes in a row start by themselves before the player waits for the viewer, 0 for never
    /// (<c>player.passout_threshold</c>, client-local in the contract).
    /// </summary>
    int PassoutThreshold { get; }

    /// <summary>
    /// Where Show Next Up opens as the credits start, the countdown to the next episode runs from there too, not only from the
    /// end (<see cref="NextUpFlow"/>). Granary's own, so no server knows it; off by default.
    /// </summary>
    bool CountsDownAtCredits { get; }

    /// <summary>
    /// How long the countdown to the next episode runs, one of <see cref="NextUpFlow.CountdownChoices"/>. Granary's own, so no
    /// server knows it; 10 seconds by default, as Silo's web has it.
    /// </summary>
    int NextUpCountdownSeconds { get; }

    /// <summary>
    /// How many seconds before the saved point a resume starts, 0 to 30 (<c>player.resume_rewind_seconds</c>, client-local
    /// in the contract); 0, the exact point, by default (<see cref="ResumeRewind.DefaultSeconds"/>).
    /// </summary>
    int ResumeRewindSeconds { get; }

    /// <summary>Discord's status shows what plays (<see cref="ViewModels.Player.PlayerRichPresence"/>); off by default.</summary>
    bool DiscordStatus { get; }

    /// <summary>Raised on the caller's thread when <see cref="DiscordStatus"/> was turned on or off, so a title that plays follows.</summary>
    event EventHandler? DiscordStatusChanged;

    /// <summary>
    /// Silo's phone app may control this PC's player (<see cref="Remote.RemotePairing"/>): only while it is on does Granary
    /// listen on the local network and advertise itself there. Off by default.
    /// </summary>
    bool PhoneRemote { get; }

    /// <summary>Raised on the caller's thread when <see cref="PhoneRemote"/> was turned on or off, so the receiver starts or stops.</summary>
    event EventHandler? PhoneRemoteChanged;

    /// <summary>
    /// The player's volume and mute as the viewer last left them on this PC, which every title starts with, over a volume or
    /// mute in the viewer's mpv.conf; null until the viewer first changes either, so mpv's own hold (full and not muted,
    /// unless that mpv.conf says otherwise).
    /// </summary>
    PlayerVolume? Volume { get; }

    /// <summary>
    /// The player was in full screen when it was last left on this PC, so the next title opens there again
    /// (<see cref="Playback.PlayerFullScreen"/>); off by default.
    /// </summary>
    bool PlayerFullScreen { get; }

    /// <summary>
    /// This PC's Sleep timer switch, from before Settings → Playback → Player buttons, was turned off: the editor takes it
    /// over once (<see cref="PlayerButtonsLayout"/>), which then drops it (<see cref="ForgetSleepTimerSwitchAsync"/>).
    /// </summary>
    bool SleepTimerSwitchOff { get; }

    /// <summary>The latest save: done once it is on disk, or failed and logged. The window waits for it briefly as it closes.</summary>
    Task LatestSave { get; }

    Task SetDecodesInSoftwareAsync(bool decodesInSoftware);

    Task SetUpDownAsync(PlayerUpDown upDown);

    Task SetReadAheadAsync(ReadAheadBuffer readAhead);

    Task SetSoundAsync(SoundOutput sound);

    Task SetTimeLeftAsync(bool shown);

    Task SetPassoutThresholdAsync(int episodes);

    Task SetCountsDownAtCreditsAsync(bool enabled);

    /// <summary>Saves <see cref="NextUpCountdownSeconds"/>; a length that is no choice is the default.</summary>
    Task SetNextUpCountdownSecondsAsync(int seconds);

    /// <summary>Saves <see cref="ResumeRewindSeconds"/>, brought into 0 to 30 first.</summary>
    Task SetResumeRewindSecondsAsync(int seconds);

    Task SetDiscordStatusAsync(bool enabled);

    Task SetPhoneRemoteAsync(bool enabled);

    /// <summary>Saves <see cref="Volume"/>, its level brought into 0 to 100 first (full when it is not a number).</summary>
    Task SetVolumeAsync(PlayerVolume volume);

    /// <summary>Saves <see cref="PlayerFullScreen"/>, as the player is left (<see cref="Playback.PlayerFullScreen.Left"/>).</summary>
    Task SetPlayerFullScreenAsync(bool fullScreen);

    /// <summary>The player buttons editor has taken the Sleep timer switch over: it goes from the file.</summary>
    Task ForgetSleepTimerSwitchAsync();
}

/// <summary>Up and Down in the player, with focus on the picture.</summary>
public enum PlayerUpDown
{
    /// <summary>
    /// As on Silo's TV app: Up shows the controls with focus on Play/Pause, Down opens audio, subtitles or the settings.
    /// A remote has its own volume buttons.
    /// </summary>
    ControlsAndMenus,

    /// <summary>As the keyboard shortcuts of Silo's web player: the volume, 5 % a press.</summary>
    Volume,
}

/// <summary>
/// The player's volume, 0 to 100 as mpv counts it, and whether it is muted. A mute keeps the level, so Unmute goes back to
/// it; a volume of 0 is not a mute (as the web player's <c>player-volume</c> and <c>player-muted</c>).
/// </summary>
public sealed record PlayerVolume(double Percent, bool IsMuted);

/// <summary>
/// <see cref="IPlaybackDevicePreferences"/> in <c>playback-device.json</c> in the data directory
/// (<c>{ "decodes_in_software": true, "up_down": "volume", "read_ahead": "1gb", "time_left": true, "passout_threshold": 5,
/// "resume_rewind_seconds": 7, "discord_status": true, "volume": 40, "muted": false, "player_full_screen": true,
/// "phone_remote": true, "counts_down_at_credits": true, "next_up_countdown_seconds": 20, "sound_device": "wasapi/{…}",
/// "sound_device_name": "Speakers", "speakers": "5.1", "surround_passthrough": "dolby_only", "exclusive_sound": true }</c>).
/// Without the file, or with one that cannot be read, direct play needs the GPU, Up and Down show the controls and menus,
/// the player reads ahead by the default buffer, the player's time shows the duration, the player waits after three
/// episodes, counts down to the next one only at the end and for 10 seconds, a resume lands on the saved point,
/// Discord's status stays as it is, the player keeps mpv's own volume and opens in a window, no phone controls this
/// PC, and titles sound as <see cref="SoundOutput.Default"/> has it, as by default; a value it does
/// not know, or one an older file lacks, is the default. A volume out of range is brought into it; one that is not a
/// number, or a mute or full screen that is not true or false, is as if it were not there, and with only one of volume and
/// mute the other is full or not muted. A choice that cannot be written is
/// logged, and still holds for this run. Files are written off the caller's thread, which is the UI's. The Sleep timer
/// switch from before the player buttons editor (<c>"sleep_timer_button": false</c>) is read and written back as it was,
/// until the editor has taken it over.
/// </summary>
public sealed class JsonPlaybackDevicePreferences : IPlaybackDevicePreferences
{
    private readonly string _filePath;
    private readonly ILogger<JsonPlaybackDevicePreferences> _logger;
    private const string VolumeValue = "volume";
    private const string ControlsValue = "controls";
    private const double FullVolume = 100;

    // Each save runs after the one before it on the thread pool, writing the choices as they are when its turn comes, so
    // the last one written is the latest and the latest save ends after every earlier one.
    private readonly Lock _saves = new();
    private volatile bool _decodesInSoftware;
    private volatile PlayerUpDown _upDown;
    private volatile ReadAheadBuffer _readAhead;
    private volatile SoundOutput _sound;
    private volatile bool _timeLeft;
    private volatile int _passoutThreshold;
    private volatile bool _countsDownAtCredits;
    private volatile int _nextUpCountdownSeconds;
    private volatile int _resumeRewindSeconds;
    private volatile bool _discordStatus;
    private volatile bool _phoneRemote;
    private volatile PlayerVolume? _volume;
    private volatile bool _playerFullScreen;
    // The file had the Sleep timer switch turned off, and the player buttons editor has not taken it over yet.
    private volatile bool _sleepTimerSwitchOff;
    private Task _latestSave = Task.CompletedTask;

    public JsonPlaybackDevicePreferences(string filePath, ILogger<JsonPlaybackDevicePreferences> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
        _logger = logger;
        var file = Load();
        _decodesInSoftware = file?.DecodesInSoftware == true;
        _upDown = file?.UpDown == VolumeValue ? PlayerUpDown.Volume : PlayerUpDown.ControlsAndMenus;
        _readAhead = ReadAheadBuffers.FromName(file?.ReadAhead);
        _sound = new SoundOutput
        {
            Device = file?.SoundDevice is { } id && !string.IsNullOrWhiteSpace(id)
                ? new SoundDevice(id, string.IsNullOrWhiteSpace(file.SoundDeviceName) ? id : file.SoundDeviceName)
                : null,
            Speakers = SoundChoices.SpeakersFrom(file?.Speakers),
            Passthrough = SoundChoices.PassthroughFrom(file?.SurroundPassthrough),
            IsExclusive = file?.ExclusiveSound == true,
        };
        _timeLeft = file?.TimeLeft == true;
        _passoutThreshold = file?.PassoutThreshold is { } episodes and >= 0 and <= AutoPlayStreak.MaxThreshold
            ? episodes
            : AutoPlayStreak.DefaultThreshold;
        _countsDownAtCredits = file?.CountsDownAtCredits == true;
        _nextUpCountdownSeconds = CountdownLength(file?.NextUpCountdownSeconds);
        _resumeRewindSeconds = file?.ResumeRewindSeconds is { } seconds and >= 0 and <= ResumeRewind.MaxSeconds && double.IsInteger(seconds)
            ? (int)seconds
            : ResumeRewind.DefaultSeconds;
        _discordStatus = file?.DiscordStatus == true;
        _phoneRemote = file?.PhoneRemote == true;
        _volume = file is { Volume: not null } or { Muted: not null }
            ? new PlayerVolume(VolumeLevel(file.Volume ?? FullVolume), file.Muted == true)
            : null;
        _playerFullScreen = file?.PlayerFullScreen == true;
        // Off only when turned off: a file from before the switch, or without it, shows the button.
        _sleepTimerSwitchOff = file?.SleepTimerButton == false;
    }

    public static string DefaultPath => Path.Combine(AppPaths.DataDirectory, "playback-device.json");

    public bool DecodesInSoftware => _decodesInSoftware;

    public PlayerUpDown UpDown => _upDown;

    public ReadAheadBuffer ReadAhead => _readAhead;

    public SoundOutput Sound => _sound;

    public event EventHandler? SoundChanged;

    public bool TimeLeft => _timeLeft;

    public int PassoutThreshold => _passoutThreshold;

    public bool CountsDownAtCredits => _countsDownAtCredits;

    public int NextUpCountdownSeconds => _nextUpCountdownSeconds;

    public int ResumeRewindSeconds => _resumeRewindSeconds;

    public bool DiscordStatus => _discordStatus;

    public event EventHandler? DiscordStatusChanged;

    public bool PhoneRemote => _phoneRemote;

    public event EventHandler? PhoneRemoteChanged;

    public PlayerVolume? Volume => _volume;

    public bool PlayerFullScreen => _playerFullScreen;

    public bool SleepTimerSwitchOff => _sleepTimerSwitchOff;

    public Task LatestSave
    {
        get
        {
            lock (_saves)
            {
                return _latestSave;
            }
        }
    }

    public Task SetDecodesInSoftwareAsync(bool decodesInSoftware)
    {
        _decodesInSoftware = decodesInSoftware;
        return QueueSave();
    }

    // SaveAsync never throws, so the chain never breaks.
    private Task QueueSave()
    {
        lock (_saves)
        {
            return _latestSave = _latestSave.ContinueWith(_ => SaveAsync(), CancellationToken.None,
                TaskContinuationOptions.DenyChildAttach, TaskScheduler.Default).Unwrap();
        }
    }

    public Task SetUpDownAsync(PlayerUpDown upDown)
    {
        _upDown = upDown;
        return QueueSave();
    }

    public Task SetReadAheadAsync(ReadAheadBuffer readAhead)
    {
        _readAhead = readAhead;
        return QueueSave();
    }

    public Task SetSoundAsync(SoundOutput sound)
    {
        ArgumentNullException.ThrowIfNull(sound);
        bool changed = sound != _sound;
        _sound = sound;
        var save = QueueSave();
        if (changed)
        {
            SoundChanged?.Invoke(this, EventArgs.Empty);
        }
        return save;
    }

    public Task SetTimeLeftAsync(bool shown)
    {
        _timeLeft = shown;
        return QueueSave();
    }

    public Task SetPassoutThresholdAsync(int episodes)
    {
        _passoutThreshold = episodes;
        return QueueSave();
    }

    public Task SetCountsDownAtCreditsAsync(bool enabled)
    {
        _countsDownAtCredits = enabled;
        return QueueSave();
    }

    public Task SetNextUpCountdownSecondsAsync(int seconds)
    {
        _nextUpCountdownSeconds = CountdownLength(seconds);
        return QueueSave();
    }

    public Task SetResumeRewindSecondsAsync(int seconds)
    {
        _resumeRewindSeconds = Math.Clamp(seconds, 0, ResumeRewind.MaxSeconds);
        return QueueSave();
    }

    public Task SetVolumeAsync(PlayerVolume volume)
    {
        ArgumentNullException.ThrowIfNull(volume);
        _volume = volume with { Percent = VolumeLevel(volume.Percent) };
        return QueueSave();
    }

    public Task SetPlayerFullScreenAsync(bool fullScreen)
    {
        _playerFullScreen = fullScreen;
        return QueueSave();
    }

    // mpv's volume runs to 100 here, as the player's slider does; a level that is no number is full, mpv's own.
    private static double VolumeLevel(double percent) => double.IsNaN(percent) ? FullVolume : Math.Clamp(percent, 0, FullVolume);

    private static int CountdownLength(double? seconds) =>
        NextUpFlow.CountdownChoices.FirstOrDefault(choice => choice == seconds, NextUpFlow.DefaultCountdownSeconds);

    public Task ForgetSleepTimerSwitchAsync()
    {
        if (!_sleepTimerSwitchOff)
        {
            return Task.CompletedTask;
        }
        _sleepTimerSwitchOff = false;
        return QueueSave();
    }

    public Task SetDiscordStatusAsync(bool enabled)
    {
        bool changed = enabled != _discordStatus;
        _discordStatus = enabled;
        var save = QueueSave();
        if (changed)
        {
            DiscordStatusChanged?.Invoke(this, EventArgs.Empty);
        }
        return save;
    }

    public Task SetPhoneRemoteAsync(bool enabled)
    {
        bool changed = enabled != _phoneRemote;
        _phoneRemote = enabled;
        var save = QueueSave();
        if (changed)
        {
            PhoneRemoteChanged?.Invoke(this, EventArgs.Empty);
        }
        return save;
    }

    private PlaybackDeviceFile? Load()
    {
        try
        {
            return File.Exists(_filePath)
                ? JsonSerializer.Deserialize(File.ReadAllText(_filePath), PlaybackDeviceJsonContext.Default.PlaybackDeviceFile)
                : null;
        }
        catch (Exception ex)
        {
            // Whatever the file or the disk does, the app starts with the defaults.
            _logger.LogWarning(ex, "This PC's playback choices could not be read; the defaults apply");
            return null;
        }
    }

    private async Task SaveAsync()
    {
        // Its own temporary file: a second Granary on the same data folder saving at the same moment cannot write into it.
        string temp = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            await using (var stream = File.Create(temp))
            {
                var sound = _sound;
                var file = new PlaybackDeviceFile(_decodesInSoftware, _upDown == PlayerUpDown.Volume ? VolumeValue : ControlsValue, _passoutThreshold)
                {
                    TimeLeft = _timeLeft,
                    CountsDownAtCredits = _countsDownAtCredits,
                    NextUpCountdownSeconds = _nextUpCountdownSeconds,
                    ReadAhead = ReadAheadBuffers.Name(_readAhead),
                    SoundDevice = sound.Device?.Id,
                    SoundDeviceName = sound.Device?.Name,
                    Speakers = SoundChoices.Name(sound.Speakers),
                    SurroundPassthrough = SoundChoices.Name(sound.Passthrough),
                    ExclusiveSound = sound.IsExclusive,
                    ResumeRewindSeconds = _resumeRewindSeconds,
                    DiscordStatus = _discordStatus,
                    PhoneRemote = _phoneRemote,
                    Volume = _volume?.Percent,
                    Muted = _volume?.IsMuted,
                    PlayerFullScreen = _playerFullScreen,
                    SleepTimerButton = _sleepTimerSwitchOff ? false : null,
                };
                await JsonSerializer.SerializeAsync(stream, file, PlaybackDeviceJsonContext.Default.PlaybackDeviceFile).ConfigureAwait(false);
            }
            File.Move(temp, _filePath, overwrite: true);
        }
        catch (Exception ex)
        {
            // Never the switch's to fail: the choice holds for this run.
            _logger.LogWarning(ex, "This PC's playback choices could not be saved");
            try
            {
                File.Delete(temp);
            }
            catch (Exception deleteFailure)
            {
                _logger.LogDebug(deleteFailure, "A half-written playback choices file stays behind");
            }
        }
    }
}

/// <summary><c>playback-device.json</c>.</summary>
internal sealed record PlaybackDeviceFile(bool? DecodesInSoftware, string? UpDown, int? PassoutThreshold)
{
    public bool? TimeLeft { get; init; }

    // Missing from an older file, or a name Granary does not know: the default buffer. Read leniently, so that a number
    // or a list typed into the file only loses this value, not the file's other choices.
    [JsonConverter(typeof(AnyTextConverter))]
    public string? ReadAhead { get; init; }

    // The player's name for the chosen device and what Windows called it, for when it is not connected; neither on
    // Windows' default. Read leniently, as all of the sound is: a value typed into the file that is not one only loses itself.
    [JsonConverter(typeof(AnyTextConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SoundDevice { get; init; }

    [JsonConverter(typeof(AnyTextConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SoundDeviceName { get; init; }

    [JsonConverter(typeof(AnyTextConverter))]
    public string? Speakers { get; init; }

    [JsonConverter(typeof(AnyTextConverter))]
    public string? SurroundPassthrough { get; init; }

    [JsonConverter(typeof(AnyFlagConverter))]
    public bool? ExclusiveSound { get; init; }

    // Missing from an older file: a resume then lands on the saved point, the default. Read leniently, so that 7.5,
    // "seven" or a list typed into the file only loses this value, not the file's other choices.
    [JsonConverter(typeof(AnyNumberConverter))]
    public double? ResumeRewindSeconds { get; init; }

    public bool? DiscordStatus { get; init; }

    // Missing from an older file: the phone remote stays off.
    public bool? PhoneRemote { get; init; }

    // Only once the viewer changed the volume or the mute. Both read leniently, as ResumeRewindSeconds is: a value typed
    // into the file that is not one only loses itself, not the file's other choices.
    [JsonConverter(typeof(AnyNumberConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Volume { get; init; }

    [JsonConverter(typeof(AnyFlagConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Muted { get; init; }

    // Read leniently too: missing, or anything but true or false, opens the player in a window.
    [JsonConverter(typeof(AnyFlagConverter))]
    public bool? PlayerFullScreen { get; init; }

    // The same: missing or unreadable, the countdown runs only at the end.
    [JsonConverter(typeof(AnyFlagConverter))]
    public bool? CountsDownAtCredits { get; init; }

    // The same: missing, unreadable or none of the choices, the countdown has its default length.
    [JsonConverter(typeof(AnyNumberConverter))]
    public double? NextUpCountdownSeconds { get; init; }

    // Only in a file that had it: Settings no longer sets it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SleepTimerButton { get; init; }
}

/// <summary>A JSON number as itself; any other value, an object or a list included, as none.</summary>
internal sealed class AnyNumberConverter : JsonConverter<double?>
{
    public override double? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetDouble(out double number))
        {
            return number;
        }
        // Past the whole value, so the next member reads as it should.
        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, double? value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value is { } number)
        {
            writer.WriteNumberValue(number);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}

/// <summary>A JSON string as itself; any other value, a number, an object or a list included, as none.</summary>
internal sealed class AnyTextConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }
        // Past the whole value, so the next member reads as it should.
        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value);
        }
    }
}

/// <summary>A JSON true or false as itself; any other value, a string, a number, an object or a list included, as none.</summary>
internal sealed class AnyFlagConverter : JsonConverter<bool?>
{
    public override bool? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.True or JsonTokenType.False)
        {
            return reader.GetBoolean();
        }
        // Past the whole value, so the next member reads as it should.
        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, bool? value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value is { } flag)
        {
            writer.WriteBooleanValue(flag);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true)]
[JsonSerializable(typeof(PlaybackDeviceFile))]
internal sealed partial class PlaybackDeviceJsonContext : JsonSerializerContext;
