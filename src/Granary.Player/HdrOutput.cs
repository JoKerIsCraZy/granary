using System.Globalization;

namespace Granary.Player;

/// <summary>
/// The monitor the player's window is on, as Windows reports it (<c>DisplayAdvancedColorInfo</c>): whether Windows HDR
/// ("Use HDR") is on for it, and its peak luminance. <see cref="Sdr"/> until Granary knows better.
/// </summary>
public readonly record struct DisplayColor(bool IsHdr, double MaxLuminanceNits)
{
    public static DisplayColor Sdr => default;
}

/// <summary>What the read-back of mpv's target says of a switch to HDR output.</summary>
internal enum HdrCheck
{
    /// <summary>mpv renders PQ into the swap chain.</summary>
    Confirmed,

    /// <summary>mpv may not have drawn since the switch (nothing yet, paused, buffering): look again later.</summary>
    Wait,

    /// <summary>mpv draws, but not in PQ: the swap chain did not take HDR, and the title goes back to SDR.</summary>
    Refused,
}

/// <summary>
/// When Granary outputs HDR, and with which mpv options. In composition mode mpv has no window and cannot see the monitor
/// (mpv's <c>video/out/d3d11/context.c</c>, <c>d3d11_target_color_space</c>), so <c>target-colorspace-hint=auto</c> leaves
/// the swap chain in SDR and mpv tone-maps HDR titles onto it. With <c>target-colorspace-hint=yes</c> mpv hints the title's
/// colour space to libplacebo, which switches mpv's swap chain to 10-bit PQ/BT.2020 itself (<c>ResizeBuffers</c>,
/// <c>SetColorSpace1</c>, <c>SetHDRMetaData</c>; libplacebo's <c>src/d3d11/swapchain.c</c>), and <c>target-peak</c> has mpv
/// tone-map to the monitor's peak. This is done only for an HDR title on a monitor in HDR: <c>target-peak</c> on an SDR
/// title would make libplacebo take the SDR target for a bright one and dim the picture (<c>pl_color_space_is_hdr</c>), so
/// SDR titles keep today's options, and Windows shows them at its SDR white level like the rest of the app.
/// </summary>
internal static class HdrOutput
{
    public const string HintOption = "target-colorspace-hint";
    public const string PeakOption = "target-peak";
    private const string Auto = "auto";

    // libplacebo's SDR white (PL_COLOR_SDR_WHITE); a monitor in HDR that claims no more reports no usable peak.
    private const double SdrWhiteNits = 203;

    // The top of target-peak's range in mpv (video/out/gpu/video.c).
    private const double MaxPeakNits = 10000;

    // The bottom of image-subs-hdr-peak's range in mpv (video/out/gpu_next/video.c), and the gamma a colour's values are
    // encoded with.
    private const double MinSubtitlePeakNits = 10;
    private const double SubtitleGamma = 2.2;

    /// <summary>
    /// Options of the output's colour space: a mpv.conf that names any of them, anywhere, has HDR output left to it as a
    /// whole. Granary turning the hint on beside a file's <c>target-trc</c>, say, could make an SDR target with HDR's peak.
    /// </summary>
    public static IReadOnlySet<string> HandedOver { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        HintOption, "target-trc", "target-prim", "d3d11-output-csp", "d3d11-output-format",
    };

    /// <summary>The options the viewer's mpv.conf may set instead of Granary: the peak is left to it on its own.</summary>
    public static IReadOnlySet<string> Names { get; } = new HashSet<string>(HandedOver.Append(PeakOption), StringComparer.Ordinal);

    /// <summary>
    /// An HDR title, by what mpv decodes (<c>video-params</c>): PQ or HLG, or Dolby Vision, which mpv maps to PQ.
    /// </summary>
    public static bool IsHdrTitle(string? gamma, string? colorMatrix) => gamma is "pq" or "hlg" || colorMatrix == "dolbyvision";

    /// <summary>The monitor's peak as mpv's <c>target-peak</c>, or null when Windows reports none that is plausible.</summary>
    public static int? Peak(double nits) =>
        double.IsFinite(nits) && nits > SdrWhiteNits ? (int)Math.Round(Math.Min(nits, MaxPeakNits)) : null;

    /// <summary>
    /// mpv's <c>image-subs-hdr-peak</c> for image subtitles dimmed to <paramref name="percent"/>: the level in nits their
    /// white is drawn at on an HDR title. Their white shows at <paramref name="mpvPeakNits"/> (mpv's own level, 1000), or
    /// at the monitor's peak when that is lower, since mpv maps anything brighter down to it. The clients dim by scaling
    /// a colour's encoded values, which for light is the scale to the power of the gamma (2.2): half brightness is about a
    /// fifth of the light. mpv takes 10 nits at least.
    /// </summary>
    public static int ImageSubtitlePeak(int percent, double mpvPeakNits, double monitorPeakNits)
    {
        double white = Peak(monitorPeakNits) is { } monitor ? Math.Min(mpvPeakNits, monitor) : mpvPeakNits;
        double nits = white * Math.Pow(Math.Clamp(percent, 0, 100) / 100.0, SubtitleGamma);
        return (int)Math.Round(Math.Clamp(nits, MinSubtitlePeakNits, MaxPeakNits));
    }

    /// <summary>Whether Granary outputs this title as HDR.</summary>
    public static bool IsOn(DisplayColor display, bool hdrTitle, IReadOnlySet<string> fileSets) =>
        display.IsHdr && hdrTitle && !TakesOver(fileSets);

    /// <summary>
    /// The options Granary sets, on or off; "auto" is mpv's default, today's SDR output. None when the viewer's mpv.conf
    /// has HDR output left to it, and no peak when it sets one.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Options(bool on, DisplayColor display, IReadOnlySet<string> fileSets)
    {
        ArgumentNullException.ThrowIfNull(fileSets);
        if (TakesOver(fileSets))
        {
            return [];
        }
        var options = new List<KeyValuePair<string, string>> { new(HintOption, on ? "yes" : Auto) };
        if (!fileSets.Contains(PeakOption))
        {
            options.Add(new(PeakOption, on && Peak(display.MaxLuminanceNits) is { } peak ? peak.ToString(CultureInfo.InvariantCulture) : Auto));
        }
        return options;
    }

    /// <summary>
    /// What mpv's target (<c>video-target-params/gamma</c>) says of a switch to HDR. While mpv is idle (<c>core-idle</c>:
    /// paused or buffering) it may not have drawn since, so only a picture drawn while playing can refuse it.
    /// </summary>
    public static HdrCheck Check(string? targetGamma, bool idle) => targetGamma switch
    {
        "pq" => HdrCheck.Confirmed,
        null => HdrCheck.Wait,
        _ => idle ? HdrCheck.Wait : HdrCheck.Refused,
    };

    private static bool TakesOver(IReadOnlySet<string> fileSets) => fileSets.Overlaps(HandedOver);
}
