using System.Globalization;
using Granary.Core.Playback;
using Granary.Player.Interop;
using Microsoft.Extensions.Logging;

namespace Granary.Player;

// Sound output (docs/architecture.md, "Sound output"): this PC's choices (SoundOutput) as mpv's audio options (MpvSound), set
// as each title opens and at once when a choice changes, which mpv follows while it plays. mpv itself never leaves a device
// that is gone or does not open: the title would play on without sound, so Granary goes to Windows' default device then.
//
// Everything that reaches mpv here runs under _restartGate, so no new mpv takes its place meanwhile, and off the thread that
// asked, which is the UI's or mpv's own: opening a device takes its time.
public sealed partial class MpvPlaybackEngine
{
    // A speed this near 1 is 1, as in the Android app's PlaybackSpeedAudioPolicy.
    private const double SpeedTolerance = 0.001;

    private static readonly IReadOnlySet<string> NoSoundOptions = new HashSet<string>();

    // The options the mpv.conf mpv runs with names anywhere (MpvSound.Names). Empty without one.
    private IReadOnlySet<string> _fileSound = NoSoundOptions;

    // All under _restartGate. What Granary set in the mpv that runs, by name; one not in it holds mpv's default. The load the
    // rest is about: whether it plays on Windows' default since the choices did not open, whether it has no sound, and
    // whether everything is decoded for it.
    private readonly Dictionary<string, string> _soundSet = new(StringComparer.Ordinal);
    private long _soundTitle;
    private bool _soundFellBack;
    private bool _soundLost;
    private bool _soundDecodes;

    // Held around each change of the audio track: the viewer's (SetAudioStream) and Granary's own after a fallback, which
    // would otherwise put back the track from before a switch made meanwhile. Taken before _gate, and after _restartGate.
    private readonly Lock _audioTrackGate = new();

    // Under _gate: the title plays at another speed than 1×, and the audio stream the viewer switched it to.
    private bool _otherSpeed;
    private int? _switchedAudio;

    // 1 once a title ended because the sound did not open, until the next load: that one, often the same title asked for
    // again, plays on Windows' default.
    private int _nextFallsBack;

    /// <summary>For tests: stands for mpv's list of devices.</summary>
    internal Func<string?>? SoundDeviceList { get; set; }

    /// <summary>For tests: runs once Granary gave up the chosen sound output for this title, before mpv opens the default one.</summary>
    internal Action? BeforeSoundFallsBack { get; set; }

    /// <summary>For tests: runs while Granary turns the audio track on again, once it knows which.</summary>
    internal Action? WhileAudioIsReselected { get; set; }

    // Null when mpv gives no list.
    private IReadOnlyList<SoundDevice>? ConnectedDevices() =>
        MpvSound.Devices(SoundDeviceList is { } list ? list() : _mpv.GetString(MpvSound.DeviceListProperty));

    private void OnSoundChanged(object? sender, EventArgs e) => ChangeSound(() =>
    {
        // A new choice gets its own try, also after one that did not open.
        bool lost = _soundLost;
        _soundFellBack = false;
        _soundDecodes = IsOtherSpeed;
        ApplySound();
        if (lost)
        {
            ReselectAudio(_soundTitle);
        }
    });

    // Undecoded sound cannot be sped up: mpv would drop or repeat whole blocks of it. The Android app decodes at any other
    // speed than 1×. Here the title stays decoded once it was, as a Watch Party and a channel change their speed for moments,
    // and a receiver goes silent for a second or two each time the format changes.
    private void FollowSoundSpeed(double speed)
    {
        bool other = Math.Abs(speed - 1) > SpeedTolerance;
        lock (_gate)
        {
            if (other == _otherSpeed)
            {
                return;
            }
            _otherSpeed = other;
        }
        if (other && _device?.Sound.Passthrough is not (null or SurroundPassthrough.Off))
        {
            ChangeSound(() =>
            {
                // Back at 1× before mpv was asked: the format stays, and the receiver is spared the silence. The title that
                // plays now may also be another one.
                if (IsOtherSpeed)
                {
                    _soundDecodes = true;
                    ApplySound();
                }
            });
        }
    }

    private bool IsOtherSpeed
    {
        get
        {
            lock (_gate)
            {
                return _otherSpeed;
            }
        }
    }

    // On mpv's event thread: the device did not open, and mpv turned the audio track off.
    private void OnSilence()
    {
        if (PlayingLoad is { } loadId)
        {
            ChangeSound(() => FallBack(loadId));
        }
    }

    private void ChangeSound(Action change) => _ = Task.Run(() =>
    {
        try
        {
            lock (_restartGate)
            {
                if (!_disposed)
                {
                    change();
                }
            }
        }
        catch (Exception ex)
        {
            // Nobody waits for this task: its failure is said here, or nowhere.
            _logger.LogError(ex, "The sound output could not be changed");
        }
    });

    // Under _restartGate, before mpv opens a title: the choices as they are now, whatever the one before came to.
    private void OpenSound(long loadId)
    {
        // The same title again only because a new mpv took it over (OpenInTurn).
        bool again = _soundTitle == loadId;
        _soundTitle = loadId;
        _soundFellBack = Interlocked.Exchange(ref _nextFallsBack, 0) != 0 || (again && _soundFellBack);
        _soundLost = false;
        _soundDecodes = IsOtherSpeed;
        ApplySound();
    }

    // Under _restartGate: mpv gets the options that differ from what it has.
    private void ApplySound()
    {
        foreach (var (name, value) in MpvSound.Options(SoundNow(), _soundDecodes, _fileSound))
        {
            if (_soundSet.GetValueOrDefault(name, MpvSound.Default(name)) == value)
            {
                continue;
            }
            int rc = _mpv.SetProperty(name, value);
            if (rc < 0)
            {
                _logger.LogWarning("mpv did not take the chosen {Option} ({Error})", name, LibMpv.Error(rc));
                continue;
            }
            _soundSet[name] = value;
            // Not which device: its name in mpv is this PC's own.
            _logger.LogInformation("Sound output: {Option}={Value}", name, value.Length == 0 ? "none" : value == _device?.Sound.Device?.Id ? "chosen" : value);
        }
    }

    // The choices were made for the chosen device: without it, the title sounds as without any.
    private SoundOutput SoundNow()
    {
        if (_soundFellBack || _device?.Sound is not { } sound)
        {
            return SoundOutput.Default;
        }
        if (sound.Device is { } device && ConnectedDevices() is { } connected && connected.All(d => d.Id != device.Id))
        {
            _logger.LogInformation("The chosen sound device is not connected; Windows' default plays");
            return SoundOutput.Default;
        }
        return sound;
    }

    // Under _restartGate. Once a title: should Windows' default not open either, mpv's silence stands, as without a choice.
    private void FallBack(long loadId)
    {
        if (_soundTitle != loadId)
        {
            return;
        }
        _soundLost = true;
        if (_soundFellBack || _soundSet.All(option => option.Value == MpvSound.Default(option.Key)))
        {
            return;
        }
        _logger.LogWarning("The chosen sound output did not open; this title plays on Windows' default device");
        _soundFellBack = true;
        BeforeSoundFallsBack?.Invoke();
        ApplySound();
        ReselectAudio(loadId);
    }

    // Under _restartGate: mpv turned the track off, and opens the device again only for a track it is given anew.
    private void ReselectAudio(long loadId)
    {
        lock (_audioTrackGate)
        {
            int? stream;
            lock (_gate)
            {
                if (_activeLoad != loadId || _fileBefore)
                {
                    return;
                }
                stream = _switchedAudio ?? _loadAudio;
            }
            WhileAudioIsReselected?.Invoke();
            _soundLost = false;
            _mpv.SetProperty("aid", "no");
            _mpv.SetProperty("aid", stream?.ToString(CultureInfo.InvariantCulture) ?? "auto");
        }
    }

    // Once per start with a mpv.conf: the sound options it names.
    private void NoteFileSound(IEnumerable<MpvConfigEntry> entries)
    {
        _fileSound = entries.Select(e => e.Option).Where(MpvSound.Names.Contains).ToHashSet(StringComparer.Ordinal);
        if (_fileSound.Count > 0)
        {
            _logger.LogInformation("mpv.conf sets {Options}; Granary's sound output leaves them to it", string.Join(", ", _fileSound.Order(StringComparer.Ordinal)));
        }
    }
}
