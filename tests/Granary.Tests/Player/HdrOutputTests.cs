using Granary.Player;

namespace Granary.Tests.Player;

/// <summary>When Granary turns HDR output on, with which peak, and what the viewer's mpv.conf leaves to Granary.</summary>
public sealed class HdrOutputTests
{
    private static readonly HashSet<string> NoFile = [];
    private static readonly DisplayColor HdrMonitor = new(IsHdr: true, MaxLuminanceNits: 1015.4);
    private static readonly DisplayColor SdrMonitor = new(IsHdr: false, MaxLuminanceNits: 350);

    [Fact]
    public void AnHdrTitleOnAnHdrMonitor_IsOutputAsHdr_AtTheMonitorsPeak()
    {
        Assert.True(HdrOutput.IsOn(HdrMonitor, hdrTitle: true, NoFile));
        Assert.Equal([new("target-colorspace-hint", "yes"), new("target-peak", "1015")], HdrOutput.Options(on: true, HdrMonitor, NoFile));
    }

    [Fact]
    public void AnSdrTitleOnAnHdrMonitor_StaysAsToday()
    {
        Assert.False(HdrOutput.IsOn(HdrMonitor, hdrTitle: false, NoFile));
        Assert.Equal([new("target-colorspace-hint", "auto"), new("target-peak", "auto")], HdrOutput.Options(on: false, HdrMonitor, NoFile));
    }

    [Fact]
    public void AnHdrTitleOnAnSdrMonitor_StaysAsToday() =>
        Assert.False(HdrOutput.IsOn(SdrMonitor, hdrTitle: true, NoFile));

    [Theory]
    [InlineData("pq", null, true)]
    [InlineData("hlg", null, true)]
    [InlineData("bt.1886", "dolbyvision", true)]
    [InlineData("bt.1886", "bt.709", false)]
    [InlineData("srgb", null, false)]
    [InlineData(null, null, false)]
    public void ATitleIsHdr_ByItsTransfer_OrAsDolbyVision(string? gamma, string? colorMatrix, bool hdr) =>
        Assert.Equal(hdr, HdrOutput.IsHdrTitle(gamma, colorMatrix));

    // libplacebo's SDR white is 203 nits: a peak at or below it is no HDR monitor's, and mpv takes 10 to 10000.
    [Theory]
    [InlineData(1000, 1000)]
    [InlineData(599.6, 600)]
    [InlineData(20000, 10000)]
    [InlineData(203, null)]
    [InlineData(0, null)]
    [InlineData(double.NaN, null)]
    [InlineData(double.PositiveInfinity, null)]
    public void ThePeak_IsTheMonitorsWhenItIsPlausible(double nits, int? peak) =>
        Assert.Equal(peak, HdrOutput.Peak(nits));

    [Fact]
    public void AMonitorWithoutAPlausiblePeak_StillGetsHdr_WithThePeakLeftToTheTitle() =>
        Assert.Equal([new("target-colorspace-hint", "yes"), new("target-peak", "auto")],
            HdrOutput.Options(on: true, new DisplayColor(true, 0), NoFile));

    [Theory]
    [InlineData("target-colorspace-hint")]
    [InlineData("target-trc")]
    [InlineData("target-prim")]
    [InlineData("d3d11-output-csp")]
    [InlineData("d3d11-output-format")]
    public void AMpvConfThatSetsTheOutputsColorSpace_HasHdrOutputLeftToIt(string option)
    {
        var file = new HashSet<string> { option };

        Assert.False(HdrOutput.IsOn(HdrMonitor, hdrTitle: true, file));
        Assert.Empty(HdrOutput.Options(on: false, HdrMonitor, file));
    }

    [Fact]
    public void AMpvConfThatSetsThePeak_KeepsIt_AndGranaryStillSwitches()
    {
        var file = new HashSet<string> { "target-peak" };

        Assert.True(HdrOutput.IsOn(HdrMonitor, hdrTitle: true, file));
        Assert.Equal([new("target-colorspace-hint", "yes")], HdrOutput.Options(on: true, HdrMonitor, file));
        Assert.Equal([new("target-colorspace-hint", "auto")], HdrOutput.Options(on: false, HdrMonitor, file));
    }

    [Fact]
    public void TheNamesAMpvConfMaySet_CoverEveryOptionGranarySets() =>
        Assert.Subset(HdrOutput.Names.ToHashSet(), HdrOutput.Options(on: true, HdrMonitor, NoFile).Select(o => o.Key).ToHashSet());

    [Theory]
    [InlineData("pq", false, nameof(HdrCheck.Confirmed))]
    [InlineData("pq", true, nameof(HdrCheck.Confirmed))]
    // Nothing drawn yet, or no video output.
    [InlineData(null, false, nameof(HdrCheck.Wait))]
    // Paused or buffering: mpv may not have drawn since the switch.
    [InlineData("bt.1886", true, nameof(HdrCheck.Wait))]
    // Playing, and the swap chain did not take PQ: the title goes back to SDR.
    [InlineData("bt.1886", false, nameof(HdrCheck.Refused))]
    [InlineData("srgb", false, nameof(HdrCheck.Refused))]
    public void WhatMpvTargets_ConfirmsOrRefusesTheSwitch(string? targetGamma, bool idle, string check) =>
        Assert.Equal(check, HdrOutput.Check(targetGamma, idle).ToString());

    // The clients dim a colour's encoded values, which is its light to the power of 2.2: the white of image subtitles
    // goes from where it shows (mpv's 1000 nits, or the monitor's peak below that) to that share of it.
    [Theory]
    [InlineData(100, 1000, 1000, 1000)]
    [InlineData(50, 1000, 1000, 218)]
    [InlineData(50, 1000, 600, 131)]
    [InlineData(90, 1000, 465, 369)]
    [InlineData(50, 1000, 4000, 218)]
    [InlineData(50, 1000, 0, 218)]
    [InlineData(10, 1000, 1000, 10)]
    public void DimmedImageSubtitles_GetAShareOfTheWhiteTheyShowAt(int percent, double mpvPeak, double monitorPeak, int nits) =>
        Assert.Equal(nits, HdrOutput.ImageSubtitlePeak(percent, mpvPeak, monitorPeak));
}
