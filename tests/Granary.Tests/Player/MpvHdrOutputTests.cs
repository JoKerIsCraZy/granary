using System.Runtime.InteropServices;
using Granary.Core.Playback;
using Granary.Player;
using Granary.Tests.Fakes;
using Vortice.DXGI;

namespace Granary.Tests.Player;

/// <summary>
/// HDR output with the real libmpv, headless: Granary switches mpv's options per title and per monitor. The titles are
/// libavfilter's test pictures, one tagged PQ/BT.2020 as an HDR10 file is. Skipped without libmpv-2.dll.
/// </summary>
public sealed class MpvHdrOutputTests : IDisposable
{
    private const string HdrTitle =
        "av://lavfi:testsrc2=s=320x180:r=10:d=30,format=yuv420p10le,setparams=color_trc=smpte2084:color_primaries=bt2020:colorspace=bt2020nc";

    private const string SdrTitle =
        "av://lavfi:testsrc2=s=320x180:r=10:d=30,format=yuv420p,setparams=color_trc=bt709:color_primaries=bt709:colorspace=bt709";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static readonly DisplayColor HdrMonitor = new(IsHdr: true, MaxLuminanceNits: 1000);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "granary-tests", Guid.NewGuid().ToString("N"), "mpv");
    private readonly LogSink _logs = new();
    private readonly List<string> _files = [];

    public void Dispose()
    {
        foreach (string file in _files)
        {
            File.Delete(file);
        }
        string root = Path.GetDirectoryName(_directory)!;
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private MpvPlaybackEngine CreateEngine(string? config = null) => CreateEngine(VideoOutputKind.None, config);

    private MpvPlaybackEngine CreateEngine(VideoOutputKind output, string? config = null)
    {
        Assert.SkipUnless(File.Exists(Path.Combine(AppContext.BaseDirectory, "libmpv-2.dll")),
            "libmpv-2.dll not found; run scripts/fetch-native.ps1.");
        Directory.CreateDirectory(_directory);
        if (config is not null)
        {
            File.WriteAllText(Path.Combine(_directory, MpvConfigFolder.ConfigFileName), config);
        }
        return new MpvPlaybackEngine(new MpvEngineOptions { VideoOutput = output, ConfigDirectory = _directory },
            _logs.For<MpvPlaybackEngine>(), null, new MpvConfigStatus(), new InMemoryPlaybackDevicePreferences());
    }

    private static async Task Plays(MpvPlaybackEngine engine, string title, string gamma)
    {
        Assert.Equal(0, engine.Command("loadfile", title));
        await Until(() => engine.Option("video-params/gamma") == gamma, () => $"gamma {engine.Option("video-params/gamma")}");
    }

    private static async Task Until(Func<bool> condition, Func<string>? state = null)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "mpv did not get there in time. " + state?.Invoke());
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private static string Hdr(MpvPlaybackEngine engine) => $"{engine.Option("target-colorspace-hint")} / {engine.Option("target-peak")}";

    // Long enough for the event thread to have acted on what it heard.
    private static Task Settle() => Task.Delay(300, TestContext.Current.CancellationToken);

    private bool Logged(string text) => _logs.Lines.Any(line => line.Contains(text, StringComparison.Ordinal));

    private static string TargetGamma(MpvPlaybackEngine engine) => engine.Option("video-target-params/gamma") ?? "none";

    private static Format BufferFormat(nint swapChain)
    {
        // The engine keeps its reference; this wrapper takes one of its own.
        Marshal.AddRef(swapChain);
        using var chain = new IDXGISwapChain(swapChain);
        return chain.Description.BufferDescription.Format;
    }

    // mpv's own swap chain, not shown anywhere: libplacebo switches it to 10-bit PQ for the HDR title and back for SDR.
    [Fact]
    public async Task OnARealSwapChain_AnHdrTitleRendersInPq_AndAMonitorLeavingHdrTakesItBack()
    {
        using var engine = CreateEngine(VideoOutputKind.D3D11Composition);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (engine.SwapChain == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        Assert.SkipWhen(engine.SwapChain == 0, "No d3d11 swap chain here.");
        Assert.Equal(0, engine.Command("loadfile", SdrTitle));
        deadline = DateTime.UtcNow + Timeout;
        while (TargetGamma(engine) == "none" && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        Assert.SkipWhen(TargetGamma(engine) == "none", "mpv draws nothing on this adapter.");
        Format sdrFormat = BufferFormat(engine.SwapChain);
        engine.SetDisplayColor(HdrMonitor);

        Assert.Equal(0, engine.Command("loadfile", HdrTitle));
        await Until(() => Logged("HDR output: on, peak 1000 nits") || Logged("HDR output did not take"), () => TargetGamma(engine));
        Assert.SkipWhen(Logged("HDR output did not take"), "This adapter's swap chain does not take PQ; the title went back to SDR.");

        Assert.Equal("pq", TargetGamma(engine));
        Assert.Equal(Format.R10G10B10A2_UNorm, BufferFormat(engine.SwapChain));
        // libplacebo keeps SDR in 10 bits too: the switch changes only the colour space, never the buffers' format.
        Assert.Equal(sdrFormat, BufferFormat(engine.SwapChain));

        engine.SetDisplayColor(new DisplayColor(IsHdr: false, MaxLuminanceNits: 1000));

        await Until(() => TargetGamma(engine) is not ("pq" or "none"), () => TargetGamma(engine));
        Assert.True(Logged("HDR output: off"));
    }

    [Fact]
    public async Task AnHdrTitleOnAnSdrMonitor_KeepsTodaysOptions()
    {
        using var engine = CreateEngine();
        engine.SetDisplayColor(new DisplayColor(IsHdr: false, MaxLuminanceNits: 400));

        await Plays(engine, HdrTitle, "pq");
        await Settle();

        Assert.Equal("auto / auto", Hdr(engine));
    }

    [Fact]
    public async Task AnHdrTitleOnAnHdrMonitor_TurnsHdrOutputOn_AtTheMonitorsPeak()
    {
        using var engine = CreateEngine();
        engine.SetDisplayColor(HdrMonitor);

        await Plays(engine, HdrTitle, "pq");

        await Until(() => Hdr(engine) == "yes / 1000", () => Hdr(engine));
    }

    [Fact]
    public async Task AnSdrTitleOnAnHdrMonitor_KeepsTodaysOptions()
    {
        using var engine = CreateEngine();
        engine.SetDisplayColor(HdrMonitor);

        await Plays(engine, SdrTitle, "bt.1886");
        await Settle();

        Assert.Equal("auto / auto", Hdr(engine));
    }

    [Fact]
    public async Task TheMonitorLeavingHdr_WhileAnHdrTitlePlays_TurnsItOffAgain_AndBackOn()
    {
        using var engine = CreateEngine();
        engine.SetDisplayColor(HdrMonitor);
        await Plays(engine, HdrTitle, "pq");
        await Until(() => Hdr(engine) == "yes / 1000", () => Hdr(engine));

        engine.SetDisplayColor(new DisplayColor(IsHdr: false, MaxLuminanceNits: 1000));
        Assert.Equal("auto / auto", Hdr(engine));

        // The window moved to another HDR monitor.
        engine.SetDisplayColor(new DisplayColor(IsHdr: true, MaxLuminanceNits: 600));
        Assert.Equal("yes / 600", Hdr(engine));
    }

    private static string SubtitleLevels(MpvPlaybackEngine engine) => $"{engine.Option("sub-color")} / {engine.Option(MpvPlaybackEngine.ImagePeakOption)}";

    [Fact]
    public async Task SubtitlesDimToTheBrightnessOfTheRangeThatGoesOut_TextByItsColour_ImagesOnlyInHdr()
    {
        using var engine = CreateEngine();
        string white = engine.Option("sub-color")!;
        string mpvPeak = engine.Option(MpvPlaybackEngine.ImagePeakOption)!;
        engine.SetSubtitleLook(SubtitleAppearance.Default);
        engine.SetSubtitleBrightness(new SubtitleBrightness(Sdr: 80, Hdr: 50, DolbyVision: 20));
        engine.SetDisplayColor(HdrMonitor);

        // SDR goes out: text at 80 %, and mpv has no brightness for image subtitles there.
        await Plays(engine, SdrTitle, "bt.1886");
        await Settle();
        Assert.Equal(SubtitleDynamicRange.Sdr, engine.Current.SubtitleRange);
        Assert.Equal($"#FFCCCCCC / {mpvPeak}", SubtitleLevels(engine));

        // HDR goes out: text at 50 %, image subtitles at half brightness of the monitor's 1000 nits.
        await Plays(engine, HdrTitle, "pq");
        await Until(() => Hdr(engine) == "yes / 1000", () => Hdr(engine));
        // The snapshot says which range goes out, in one raised for the change.
        await Until(() => engine.Current.SubtitleRange == SubtitleDynamicRange.Hdr);
        Assert.Equal($"#FF808080 / {HdrOutput.ImageSubtitlePeak(50, 1000, 1000)}", SubtitleLevels(engine));

        // A change shows at once, and full brightness gives mpv its own level back.
        engine.SetSubtitleBrightness(new SubtitleBrightness(Sdr: 80, Hdr: 100, DolbyVision: 20));
        Assert.Equal($"{white} / {mpvPeak}", SubtitleLevels(engine));
        engine.SetSubtitleBrightness(new SubtitleBrightness(Sdr: 80, Hdr: 30, DolbyVision: 20));
        Assert.Equal($"#FF4D4D4D / {HdrOutput.ImageSubtitlePeak(30, 1000, 1000)}", SubtitleLevels(engine));

        // The monitor leaves HDR while the title is paused: the SDR value again, mpv's own level, and a snapshot that says so.
        engine.SetPaused(true);
        var raised = new List<SubtitleDynamicRange>();
        engine.StateChanged += (_, state) =>
        {
            lock (raised)
            {
                raised.Add(state.SubtitleRange);
            }
        };
        engine.SetDisplayColor(new DisplayColor(IsHdr: false, MaxLuminanceNits: 1000));
        Assert.Equal($"#FFCCCCCC / {mpvPeak}", SubtitleLevels(engine));
        await Until(() =>
        {
            lock (raised)
            {
                return raised.Contains(SubtitleDynamicRange.Sdr);
            }
        });
        Assert.Equal(SubtitleDynamicRange.Sdr, engine.Current.SubtitleRange);
    }

    [Fact]
    public async Task AnMpvConfThatSetsTheLevelOfImageSubtitles_KeepsIt()
    {
        using var engine = CreateEngine("image-subs-hdr-peak=400\n");
        engine.SetSubtitleLook(SubtitleAppearance.Default);
        engine.SetSubtitleBrightness(new SubtitleBrightness(Sdr: 100, Hdr: 50, DolbyVision: 100));
        engine.SetDisplayColor(HdrMonitor);

        await Plays(engine, HdrTitle, "pq");
        await Until(() => Hdr(engine) == "yes / 1000", () => Hdr(engine));

        // The engine sets the subtitles' colour right after the HDR options, on its own thread.
        await Until(() => SubtitleLevels(engine) == "#FF808080 / 400", () => SubtitleLevels(engine));
        Assert.True(Logged("Granary leaves the brightness of image subtitles to it"));
    }

    [Fact]
    public async Task AnSdrTitleAfterAnHdrOne_IsBackToTodaysOptions()
    {
        using var engine = CreateEngine();
        engine.SetDisplayColor(HdrMonitor);
        await Plays(engine, HdrTitle, "pq");
        await Until(() => Hdr(engine) == "yes / 1000", () => Hdr(engine));

        await Plays(engine, SdrTitle, "bt.1886");

        await Until(() => Hdr(engine) == "auto / auto", () => Hdr(engine));
    }

    // A title Granary loads itself (Load), played until mpv opened it.
    private async Task Loads(MpvPlaybackEngine engine)
    {
        string wav = WavFile.WriteTemp(1.0);
        _files.Add(wav);
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        long load = -1;
        void OnState(object? sender, PlaybackSnapshot s)
        {
            if (s.IsLoaded && s.LoadId == Volatile.Read(ref load))
            {
                loaded.TrySetResult();
            }
        }
        engine.StateChanged += OnState;
        Volatile.Write(ref load, engine.Load(MediaSource.Local(wav)));
        if (engine.Current is { IsLoaded: true } now && now.LoadId == load)
        {
            loaded.TrySetResult();
        }
        await loaded.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        engine.StateChanged -= OnState;
    }

    [Fact]
    public async Task ATitleGranaryLoads_StartsFromTodaysOptions_BeforeMpvOpensIt()
    {
        using var engine = CreateEngine();
        engine.SetDisplayColor(HdrMonitor);
        await Plays(engine, HdrTitle, "pq");
        await Until(() => Hdr(engine) == "yes / 1000", () => Hdr(engine));
        string? atTheLoad = null;
        engine.BeforeLoadFile = () => atTheLoad = Hdr(engine);

        await Loads(engine);

        Assert.Equal("auto / auto", atTheLoad);
    }

    [Fact]
    public async Task ANewMpv_StartsFromTodaysOptions_AndTurnsHdrOnAgainForTheNextHdrTitle()
    {
        using var engine = CreateEngine("deband=yes\n");
        engine.SetDisplayColor(HdrMonitor);
        await Plays(engine, HdrTitle, "pq");
        await Until(() => Hdr(engine) == "yes / 1000", () => Hdr(engine));

        File.WriteAllText(Path.Combine(_directory, MpvConfigFolder.ConfigFileName), "deband=no\n");
        await Loads(engine);
        Assert.True(Logged("mpv.conf changed since mpv read it"), _logs.All);
        Assert.Equal("auto / auto", Hdr(engine));

        await Plays(engine, HdrTitle, "pq");
        await Until(() => Hdr(engine) == "yes / 1000", () => Hdr(engine));
    }

    // A monitor change while a new mpv starts must not leave HDR options in it that Granary no longer knows it set.
    [Fact]
    public async Task AMonitorChangeWhileANewMpvStarts_LeavesNoHdrOptionsInIt()
    {
        using var engine = CreateEngine("deband=yes\n");
        engine.SetDisplayColor(HdrMonitor);
        await Plays(engine, HdrTitle, "pq");
        await Until(() => Hdr(engine) == "yes / 1000", () => Hdr(engine));
        engine.AfterNewMpvStarted = () => engine.SetDisplayColor(new DisplayColor(IsHdr: true, MaxLuminanceNits: 600));

        File.WriteAllText(Path.Combine(_directory, MpvConfigFolder.ConfigFileName), "deband=no\n");
        await Loads(engine);

        Assert.True(Logged("mpv.conf changed since mpv read it"), _logs.All);
        Assert.Equal("auto / auto", Hdr(engine));
        await Plays(engine, HdrTitle, "pq");
        await Until(() => Hdr(engine) == "yes / 600", () => Hdr(engine));
    }

    [Fact]
    public async Task AMpvConfThatSetsTheOutputsTransfer_HasHdrOutputLeftToIt()
    {
        using var engine = CreateEngine("target-trc=bt.1886\n");
        engine.SetDisplayColor(HdrMonitor);

        await Plays(engine, HdrTitle, "pq");
        await Settle();

        Assert.Equal("auto / auto", Hdr(engine));
        Assert.Contains(_logs.Lines, line => line.Contains("mpv.conf sets target-trc; Granary leaves HDR output to it", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AMpvConfProfileThatSetsTheHint_HasHdrOutputLeftToIt()
    {
        using var engine = CreateEngine("[hdr]\nprofile-cond=false\ntarget-colorspace-hint=no\n");
        engine.SetDisplayColor(HdrMonitor);

        await Plays(engine, HdrTitle, "pq");
        await Settle();

        Assert.Equal("auto / auto", Hdr(engine));
    }

    [Fact]
    public async Task AMpvConfThatSetsThePeak_KeepsIt_AndGranaryStillTurnsHdrOn()
    {
        using var engine = CreateEngine("target-peak=600\n");
        engine.SetDisplayColor(HdrMonitor);

        await Plays(engine, HdrTitle, "pq");

        await Until(() => Hdr(engine) == "yes / 600", () => Hdr(engine));
    }
}
