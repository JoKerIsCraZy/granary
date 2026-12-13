using System.Globalization;
using Granary.Core.Playback;
using Microsoft.Extensions.Logging;

namespace Granary.Player;

// Subtitle brightness (playback.subtitle_brightness; docs/architecture.md, "Subtitle brightness"): the percentage of the
// dynamic range the picture goes out in dims
// - text subtitles through the colours of their look (SubtitleOptions), the same in SDR and in HDR;
// - image subtitles (PGS, VobSub, DVB) through image-subs-hdr-peak while Granary outputs HDR: the level in nits mpv draws
//   their white at on an HDR title (mpv's DOCS/man/options.rst; video/out/gpu_next/video.c, bgra_overlay_color).
// mpv has no brightness for image subtitles on an SDR picture, and styled ASS keeps its own colours, as it keeps its own
// look. Granary's output is SDR or HDR10 only: a Dolby Vision title goes out as HDR10 (mpv maps it to PQ), so the HDR
// value applies to it, as Silo's Android client picks the range the display shows.
public sealed partial class MpvPlaybackEngine
{
    internal const string ImagePeakOption = "image-subs-hdr-peak";

    private static readonly HashSet<string> SubtitleColours = new(StringComparer.Ordinal) { "sub-color", "sub-outline-color", "sub-back-color" };

    // All under _hdrGate, with the state of HDR output they follow. The look and the brightness last set, and the
    // percentage the look's colours were last set at.
    private SubtitleAppearance? _look;
    private SubtitleBrightness _brightness = SubtitleBrightness.Default;
    private int _colourPercent = SubtitleBrightness.Max;

    // What image-subs-hdr-peak held before Granary lowered it, to put back, and what Granary set it to; null while it is
    // mpv's own.
    private string? _imagePeakBefore;
    private string? _imagePeakSet;

    // The mpv.conf mpv runs with sets image-subs-hdr-peak itself.
    private bool _fileImagePeak;

    // The range every snapshot carries (Number), written under _hdrGate and read without it: the snapshot's own gate is
    // never taken under _hdrGate, nor the other way round.
    private volatile bool _hdrGoesOut;

    // Under _hdrGate.
    private SubtitleDynamicRange Range => _hdrOn ? SubtitleDynamicRange.Hdr : SubtitleDynamicRange.Sdr;

    // Under _hdrGate: another range goes out. Its brightness applies, and a snapshot says so, raised from another thread
    // once the gate is open, so the panel follows also while the title is paused.
    private void FollowSubtitleRange()
    {
        ApplySubtitleBrightness();
        if (_hdrGoesOut == _hdrOn || _hdrClosed)
        {
            return;
        }
        _hdrGoesOut = _hdrOn;
        _ = Task.Run(() => Update(s => s, force: true));
    }

    public void SetSubtitleBrightness(SubtitleBrightness brightness)
    {
        ArgumentNullException.ThrowIfNull(brightness);
        lock (_hdrGate)
        {
            if (brightness == _brightness || _hdrClosed)
            {
                return;
            }
            _brightness = brightness;
            ApplySubtitleBrightness();
        }
    }

    // Under _hdrGate: the brightness, or the range it is picked by, changed. While the percentage stays the same (a server
    // without the setting keeps 100 throughout), no option is set.
    private void ApplySubtitleBrightness()
    {
        int percent = _brightness.For(Range);
        if (_look is { } look && percent != _colourPercent)
        {
            _colourPercent = percent;
            foreach (var (name, value) in SubtitleOptions(look, percent))
            {
                if (SubtitleColours.Contains(name))
                {
                    SetGlobal(name, value);
                }
            }
        }
        ApplyImageSubtitlePeak();
    }

    // Under _hdrGate. Lowered only while HDR goes out and the brightness asks for it; otherwise mpv's own level is back.
    private void ApplyImageSubtitlePeak()
    {
        if (_hdrHeld || _fileImagePeak)
        {
            return;
        }
        int percent = _brightness.For(Range);
        if (!_hdrOn || percent >= SubtitleBrightness.Max)
        {
            // Still Granary's until mpv took its own back: a restore it refused is tried again with the next change.
            if (_imagePeakBefore is { } before && _imagePeakSet is not null && Took(before))
            {
                _imagePeakSet = null;
            }
            return;
        }
        _imagePeakBefore ??= _mpv.GetString(ImagePeakOption);
        // Without a level in nits to start from (an mpv without the option, or a named level) there is nothing to scale.
        if (!double.TryParse(_imagePeakBefore, NumberStyles.Float, CultureInfo.InvariantCulture, out double mpvPeak))
        {
            return;
        }
        string peak = HdrOutput.ImageSubtitlePeak(percent, mpvPeak, _display.MaxLuminanceNits).ToString(CultureInfo.InvariantCulture);
        if (peak == _imagePeakSet)
        {
            return;
        }
        if (Took(peak))
        {
            _imagePeakSet = peak;
        }
    }

    private bool Took(string peak)
    {
        int rc = _mpv.SetProperty(ImagePeakOption, peak);
        if (rc < 0)
        {
            _logger.LogWarning("mpv did not take {Option}={Value} ({Error}); image subtitles keep their brightness", ImagePeakOption, peak,
                Interop.LibMpv.Error(rc));
        }
        return rc >= 0;
    }
}
