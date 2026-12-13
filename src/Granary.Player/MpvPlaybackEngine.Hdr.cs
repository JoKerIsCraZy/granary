using Granary.Player.Interop;
using Microsoft.Extensions.Logging;

namespace Granary.Player;

// HDR output (docs/architecture.md, "HDR output"): an HDR title on a monitor in Windows HDR plays as HDR, everything else as
// before (HdrOutput). The host reports the monitor (SetDisplayColor), mpv the title (video-params). After each switch on, what
// mpv renders into the swap chain is read back (video-target-params); a swap chain that did not take PQ sends the title
// back to SDR. Each load and each new mpv start from today's options again.
public sealed partial class MpvPlaybackEngine
{
    private const string TitleGammaProperty = "video-params/gamma";
    private const string TitleMatrixProperty = "video-params/colormatrix";
    private const string TargetGammaProperty = "video-target-params/gamma";

    // How long after a switch on, or after a look that had to wait, mpv's target is read back.
    private static readonly TimeSpan HdrCheckDelay = TimeSpan.FromSeconds(3);

    private static readonly IReadOnlySet<string> NoHdrOptions = new HashSet<string>();

    private readonly Lock _hdrGate = new();

    // All under _hdrGate. The monitor, whether the title that plays is HDR, and whether HDR output is on, confirmed, or was
    // refused by the swap chain for this monitor and title.
    private DisplayColor _display;
    private bool _hdrTitle;
    private bool _hdrOn;
    private bool _hdrConfirmed;
    private bool _hdrRefused;

    // The HDR options Granary set in the mpv that runs, by name; one not in it holds mpv's default ("auto"). Under _hdrGate.
    private readonly Dictionary<string, string> _hdrSet = new(StringComparer.Ordinal);

    // The HDR options the mpv.conf mpv runs with names anywhere (HdrOutput.Names). Empty without one.
    private IReadOnlySet<string> _fileHdr = NoHdrOptions;

    private ITimer? _hdrCheck;

    // Under _hdrGate: the engine is disposed, and no check starts any more.
    private bool _hdrClosed;

    // Under _hdrGate: a new mpv is starting (HoldHdr).
    private bool _hdrHeld;

    /// <summary>
    /// The monitor the player's window is on now; on the UI thread, at the start and whenever Windows reports a change (HDR
    /// turned on or off, the window on another monitor).
    /// </summary>
    public void SetDisplayColor(DisplayColor display)
    {
        lock (_hdrGate)
        {
            if (display == _display || _hdrClosed)
            {
                return;
            }
            _display = display;
            _hdrRefused = false;
            _logger.LogInformation("The player's monitor: HDR {State}, peak {Peak} nits", display.IsHdr ? "on" : "off",
                HdrOutput.Peak(display.MaxLuminanceNits)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown");
            ApplyHdr();
            // Dimmed image subtitles are scaled from the monitor's peak.
            ApplyImageSubtitlePeak();
        }
    }

    // On mpv's event thread: the title's colour may have changed (its first picture, a track switch, the next file).
    private void FollowHdrTitle()
    {
        if (FileBeforePlays)
        {
            return;
        }
        bool hdr = HdrOutput.IsHdrTitle(_mpv.GetString(TitleGammaProperty), _mpv.GetString(TitleMatrixProperty));
        lock (_hdrGate)
        {
            if (hdr == _hdrTitle)
            {
                return;
            }
            _hdrTitle = hdr;
            _hdrRefused = false;
            ApplyHdr();
        }
    }

    // Before mpv opens a title: it starts from today's options until its own picture says it is HDR, so an SDR title after
    // an HDR one never draws under the HDR one's peak.
    private void ForgetHdrTitle()
    {
        lock (_hdrGate)
        {
            _hdrTitle = false;
            _hdrRefused = false;
            ApplyHdr();
        }
    }

    // Under _restartGate, before a new mpv starts: until it runs, or the one before is back, HDR options wait, so none
    // reaches the new mpv that Granary would then not know it set (a monitor change meanwhile, say).
    private void HoldHdr()
    {
        lock (_hdrGate)
        {
            _hdrHeld = true;
            _hdrCheck?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    // Under _restartGate: the new mpv did not start, and the one before, with the options Granary set in it, plays on.
    private void ReleaseHdr()
    {
        lock (_hdrGate)
        {
            _hdrHeld = false;
            ApplyHdr();
            // A brightness set meanwhile waited with the HDR options.
            ApplyImageSubtitlePeak();
            if (_hdrOn && !_hdrConfirmed)
            {
                ScheduleHdrCheck();
            }
        }
    }

    // Under _restartGate, once a new mpv runs: it has mpv's defaults, and the title of the one before is gone.
    private void RestartHdr()
    {
        lock (_hdrGate)
        {
            _hdrHeld = false;
            _hdrSet.Clear();
            // The new mpv has its own level for image subtitles.
            _imagePeakBefore = null;
            _imagePeakSet = null;
            _hdrTitle = false;
            _hdrRefused = false;
            _hdrOn = false;
            _hdrConfirmed = false;
            _hdrCheck?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            ApplyHdr();
            // SDR goes out again until the new mpv names its title: the subtitle colours follow.
            ApplySubtitleBrightness();
        }
    }

    // Under _hdrGate: mpv gets the options for the monitor and title now. An option mpv does not take turns HDR off.
    private void ApplyHdr()
    {
        if (_hdrHeld)
        {
            return;
        }
        bool on = HdrOutput.IsOn(_display, _hdrTitle, _fileHdr) && !_hdrRefused;
        foreach (var (name, value) in HdrOutput.Options(on, _display, _fileHdr))
        {
            if (_hdrSet.TryGetValue(name, out string? set) ? set == value : value == "auto")
            {
                continue;
            }
            int rc = _mpv.SetProperty(name, value);
            if (rc < 0)
            {
                _logger.LogWarning("mpv did not take {Option}={Value} ({Error}); the title plays in SDR", name, value, LibMpv.Error(rc));
                if (on)
                {
                    _hdrRefused = true;
                    ApplyHdr();
                    return;
                }
                continue;
            }
            _hdrSet[name] = value;
        }
        if (on == _hdrOn)
        {
            return;
        }
        _hdrOn = on;
        _hdrConfirmed = false;
        // Another dynamic range goes out: its subtitle brightness applies.
        ApplySubtitleBrightness();
        if (on)
        {
            ScheduleHdrCheck();
        }
        else
        {
            _hdrCheck?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _logger.LogInformation("HDR output: off");
        }
    }

    private void ScheduleHdrCheck()
    {
        if (_hdrClosed)
        {
            return;
        }
        _hdrCheck ??= _time.CreateTimer(static state => ((MpvPlaybackEngine)state!).CheckHdr(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _hdrCheck.Change(HdrCheckDelay, Timeout.InfiniteTimeSpan);
    }

    // On mpv's event thread: mpv's target changed; PQ confirms a switch at once.
    private void FollowHdrTarget(object? value)
    {
        if (value is not "pq")
        {
            return;
        }
        lock (_hdrGate)
        {
            if (_hdrOn && !_hdrConfirmed && !_hdrHeld)
            {
                ConfirmHdr();
            }
        }
    }

    // On a timer's thread, a while after a switch on: mpv's target either is PQ by now, or the swap chain did not take it.
    private void CheckHdr()
    {
        try
        {
            lock (_hdrGate)
            {
                if (!_hdrOn || _hdrConfirmed || _hdrClosed || _hdrHeld)
                {
                    return;
                }
                // Idle first: a target read after it is at least as new as the state it is judged by.
                bool idle = _mpv.GetString("core-idle") != "no";
                string? target = _mpv.GetString(TargetGammaProperty);
                switch (HdrOutput.Check(target, idle))
                {
                    case HdrCheck.Confirmed:
                        ConfirmHdr();
                        break;
                    case HdrCheck.Wait:
                        ScheduleHdrCheck();
                        break;
                    default:
                        _logger.LogWarning("HDR output did not take: mpv renders {Target}, not PQ; the title plays in SDR", target);
                        _hdrRefused = true;
                        ApplyHdr();
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            // A timer's thread: nobody else would hear of it. mpv may be on its way out.
            _logger.LogError(ex, "Reading back HDR output failed");
        }
    }

    // Under _hdrGate.
    private void ConfirmHdr()
    {
        _hdrConfirmed = true;
        _hdrCheck?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        if (_hdrSet.TryGetValue(HdrOutput.PeakOption, out string? peak) && peak != "auto")
        {
            _logger.LogInformation("HDR output: on, peak {Peak} nits", peak);
        }
        else
        {
            _logger.LogInformation("HDR output: on, peak {Peak}", _fileHdr.Contains(HdrOutput.PeakOption) ? "from mpv.conf" : "from the title");
        }
    }

    // Once per start with a mpv.conf: the HDR options it names, and what that leaves to it.
    private void NoteFileHdr(IEnumerable<MpvConfigEntry> entries)
    {
        // An mpv.conf that sets the level of image subtitles keeps it: Granary's brightness leaves those alone then.
        _fileImagePeak = entries.Any(e => e.Option == ImagePeakOption);
        if (_fileImagePeak)
        {
            _logger.LogInformation("mpv.conf sets {Option}; Granary leaves the brightness of image subtitles to it", ImagePeakOption);
        }
        _fileHdr = entries.Select(e => e.Option).Where(HdrOutput.Names.Contains).ToHashSet(StringComparer.Ordinal);
        if (_fileHdr.Count == 0)
        {
            return;
        }
        string options = string.Join(", ", _fileHdr.Order(StringComparer.Ordinal));
        if (_fileHdr.Overlaps(HdrOutput.HandedOver))
        {
            _logger.LogInformation("mpv.conf sets {Options}; Granary leaves HDR output to it", options);
        }
        else
        {
            _logger.LogInformation("mpv.conf sets {Options}; Granary leaves the HDR peak to it", options);
        }
    }
}
