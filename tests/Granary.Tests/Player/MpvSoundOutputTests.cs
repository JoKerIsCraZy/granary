using Granary.Core.Playback;
using Granary.Player;
using Granary.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Granary.Tests.Player;

/// <summary>
/// This PC's sound output with the real libmpv, headless: mpv's own sink that plays into nothing takes any format, and its
/// file writer stands for a device that does not open. Skipped without libmpv-2.dll.
/// </summary>
public sealed class MpvSoundOutputTests : IDisposable
{
    // Longer than any test.
    private const double Seconds = 60;

    private const string Devices = """
        [ { "name": "auto", "description": "Autoselect device" }, { "name": "wasapi/{receiver}", "description": "Receiver (HDMI)" } ]
        """;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static readonly SoundDevice Receiver = new("wasapi/{receiver}", "Receiver (HDMI)");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "granary-tests", Guid.NewGuid().ToString("N"), "mpv");
    private readonly LogSink _logs = new();
    private readonly InMemoryPlaybackDevicePreferences _device = new();
    private readonly List<string> _files = [];

    public void Dispose()
    {
        _files.ForEach(File.Delete);
        string root = Path.GetDirectoryName(_directory)!;
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private MpvPlaybackEngine CreateEngine(string? config = null)
    {
        Assert.SkipUnless(File.Exists(Path.Combine(AppContext.BaseDirectory, "libmpv-2.dll")),
            "libmpv-2.dll not found; run scripts/fetch-native.ps1.");
        Directory.CreateDirectory(_directory);
        if (config is not null)
        {
            File.WriteAllText(Path.Combine(_directory, MpvConfigFolder.ConfigFileName), config);
        }
        return new MpvPlaybackEngine(new MpvEngineOptions { VideoOutput = VideoOutputKind.None, ConfigDirectory = _directory },
            _logs.For<MpvPlaybackEngine>(), null, new MpvConfigStatus(), _device)
        {
            SoundDeviceList = () => Devices,
        };
    }

    // A title with a picture, whose sound is a file beside it.
    private string Film(MpvPlaybackEngine engine)
    {
        Assert.Equal(0, engine.Command("set", "audio-files", Kept(WavFile.WriteTemp(Seconds))));
        return Kept(Y4mFile.WriteTemp(Seconds));
    }

    private string Kept(string file)
    {
        _files.Add(file);
        return file;
    }

    private static async Task Plays(MpvPlaybackEngine engine, string title)
    {
        long load = engine.Load(MediaSource.Local(title));
        await Until(() => engine.Current is { HasStarted: true } now && now.LoadId == load, () => engine.Current.ToString());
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

    // Long enough for a change that must not come.
    private static Task Settle() => Task.Delay(300, TestContext.Current.CancellationToken);

    private static string Sound(MpvPlaybackEngine engine) =>
        $"{engine.Option("audio-device")} {engine.Option("audio-exclusive")} {engine.Option("audio-channels")} {engine.Option("audio-spdif")}".TrimEnd();

    private int Logged(string text) => _logs.Lines.Count(line => line.Contains(text, StringComparison.Ordinal));

    // A device that does not open: mpv's file writer, told to write where no folder is.
    private void Breaks(MpvPlaybackEngine engine)
    {
        Assert.Equal(0, engine.Command("set", "ao-pcm-file", Path.Combine(_directory, "missing", "sound.wav")));
        Assert.Equal(0, engine.Command("set", "ao", "pcm"));
    }

    private static void Works(MpvPlaybackEngine engine) => Assert.Equal(0, engine.Command("set", "ao", "null"));

    [Fact]
    public async Task WithoutAnyChoice_MpvKeepsItsOwnOptions()
    {
        using var engine = CreateEngine();
        string title = Film(engine);

        await Plays(engine, title);

        Assert.Equal("auto no auto-safe", Sound(engine));
        Assert.Equal(0, Logged("Sound output"));
    }

    [Fact]
    public async Task TheChoices_ReachTheTitleThatOpens_AndAChangeTheOneThatPlays()
    {
        _device.Sound = new SoundOutput { Device = Receiver, Speakers = SpeakerLayout.Surround51, Passthrough = SurroundPassthrough.DolbyOnly, IsExclusive = true };
        using var engine = CreateEngine();
        string title = Film(engine);

        await Plays(engine, title);
        Assert.Equal("wasapi/{receiver} yes 5.1,stereo ac3,eac3,truehd", Sound(engine));

        await _device.SetSoundAsync(new SoundOutput { Speakers = SpeakerLayout.Stereo });

        await Until(() => Sound(engine) == "auto no stereo", () => Sound(engine));
        Assert.Equal("1", engine.PlayingAudioStream);
        Assert.DoesNotContain(_logs.Lines, line => line.Contains("{receiver}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnOptionOfTheViewersMpvConf_StaysTheFiles()
    {
        _device.Sound = new SoundOutput { Device = Receiver, Speakers = SpeakerLayout.Surround71, IsExclusive = true };
        using var engine = CreateEngine("audio-channels=mono\n[night]\naudio-exclusive=no\n");
        string title = Film(engine);

        await Plays(engine, title);

        Assert.Equal("wasapi/{receiver} no mono", Sound(engine));
        Assert.Equal(1, Logged("mpv.conf sets audio-channels, audio-exclusive"));
    }

    [Fact]
    public async Task AMpvConfThatGoes_LeavesItsOptionsToGranaryFromTheNextTitle()
    {
        _device.Sound = new SoundOutput { Speakers = SpeakerLayout.Surround71, IsExclusive = true };
        using var engine = CreateEngine("audio-channels=mono\n");
        string title = Film(engine);
        await Plays(engine, title);
        Assert.Equal("auto yes mono", Sound(engine));

        File.Delete(Path.Combine(_directory, MpvConfigFolder.ConfigFileName));
        await Plays(engine, title);

        Assert.Equal("auto yes 7.1,5.1,stereo", Sound(engine));
    }

    [Fact]
    public async Task WithoutTheChosenDevice_TheTitleSoundsAsWithoutAnyChoice_UntilItIsBack()
    {
        string devices = """[ { "name": "auto" }, { "name": "wasapi/{speakers}", "description": "Speakers" } ]""";
        _device.Sound = new SoundOutput { Device = Receiver, Passthrough = SurroundPassthrough.Automatic, IsExclusive = true };
        using var engine = CreateEngine();
        string title = Film(engine);
        engine.SoundDeviceList = () => devices;

        await Plays(engine, title);
        Assert.Equal("auto no auto-safe", Sound(engine));
        Assert.Equal(1, Logged("The chosen sound device is not connected"));

        devices = Devices;
        await Plays(engine, title);
        Assert.Equal("wasapi/{receiver} yes auto-safe ac3,eac3,truehd,dts-hd", Sound(engine));
    }

    // mpv without a list cannot say a device is gone: it is tried.
    [Fact]
    public async Task WithoutAListOfDevices_TheChosenOneIsTried()
    {
        _device.Sound = new SoundOutput { Device = Receiver };
        using var engine = CreateEngine();
        string title = Film(engine);
        engine.SoundDeviceList = () => null;

        await Plays(engine, title);

        Assert.Equal("wasapi/{receiver} no auto-safe", Sound(engine));
    }

    [Fact]
    public async Task ASoundOutputThatDoesNotOpen_GivesWayToWindowsDefault_ForThisTitle()
    {
        _device.Sound = new SoundOutput { Device = Receiver, Speakers = SpeakerLayout.Surround51, IsExclusive = true };
        using var engine = CreateEngine();
        string title = Film(engine);
        Breaks(engine);
        engine.BeforeSoundFallsBack = () => Works(engine);

        await Plays(engine, title);

        await Until(() => Sound(engine) == "auto no auto-safe" && engine.PlayingAudioStream == "1", () => $"{Sound(engine)}, track {engine.PlayingAudioStream}");
        await Settle();
        Assert.Equal("1", engine.PlayingAudioStream);
        Assert.Equal(1, Logged("The chosen sound output did not open"));

        await Plays(engine, title);
        Assert.Equal("wasapi/{receiver} yes 5.1,stereo", Sound(engine));
    }

    [Fact]
    public async Task ShouldWindowsDefaultNotOpenEither_TheTitlePlaysOnSilently_AndANewChoiceTriesAgain()
    {
        _device.Sound = new SoundOutput { IsExclusive = true };
        using var engine = CreateEngine();
        string title = Film(engine);
        Breaks(engine);

        await Plays(engine, title);
        await Until(() => Logged("Could not open/initialize audio device") >= 2);
        await Settle();
        Assert.Equal(2, Logged("Could not open/initialize audio device"));
        Assert.Null(engine.PlayingAudioStream);

        Works(engine);
        await _device.SetSoundAsync(new SoundOutput { Speakers = SpeakerLayout.Stereo });

        await Until(() => engine.PlayingAudioStream == "1", () => Sound(engine));
        Assert.Equal("auto no stereo", Sound(engine));
    }

    [Fact]
    public async Task WithoutAnyChoice_ADeviceThatDoesNotOpen_StaysMpvsToHandle()
    {
        using var engine = CreateEngine();
        string title = Film(engine);
        Breaks(engine);

        await Plays(engine, title);
        await Until(() => Logged("Could not open/initialize audio device") >= 1);
        await Settle();

        Assert.Equal(1, Logged("Could not open/initialize audio device"));
        Assert.Equal(0, Logged("The chosen sound output did not open"));
    }

    // A title without a picture ends when its sound does not open: the next try, which the player makes by itself, sounds.
    [Fact]
    public async Task ATitleOfSoundAlone_EndsWhenItDoesNotOpen_AndTheNextLoadPlaysOnWindowsDefault()
    {
        _device.Sound = new SoundOutput { IsExclusive = true };
        using var engine = CreateEngine();
        Breaks(engine);
        var ended = new TaskCompletionSource<PlaybackEnded>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.Ended += (_, e) => ended.TrySetResult(e);

        string title = Kept(WavFile.WriteTemp(Seconds));
        engine.Load(MediaSource.Local(title));
        Assert.Equal(PlaybackEndReason.Error, (await ended.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken)).Reason);

        Works(engine);
        await Plays(engine, title);
        Assert.Equal("auto no auto-safe", Sound(engine));

        await Plays(engine, title);
        Assert.Equal("auto yes auto-safe", Sound(engine));
    }

    [Fact]
    public async Task SurroundSound_GoesOutUndecoded_AndAnotherSpeedDecodesItForTheRestOfTheTitle()
    {
        string title = Kept(Ac3File.WriteTemp(Seconds));
        _device.Sound = new SoundOutput { Passthrough = SurroundPassthrough.DolbyOnly };
        using var engine = CreateEngine();

        await Plays(engine, title);
        await Until(() => engine.ReadStats().PassthroughCodec == "ac3", () => engine.Option("audio-out-params/format") ?? "none");

        engine.SetSpeed(1.5);
        await Until(() => engine.Option("audio-out-params/format") is { } format && !format.StartsWith("spdif-", StringComparison.Ordinal));
        Assert.Null(engine.ReadStats().PassthroughCodec);
        engine.SetSpeed(1);
        await Settle();
        Assert.Equal("", engine.Option("audio-spdif"));

        await Plays(engine, title);
        await Until(() => engine.ReadStats().PassthroughCodec == "ac3", () => engine.Option("audio-out-params/format") ?? "none");
    }

    // The fallback has to turn the sound on again itself, which would otherwise go back to the track the title opened with.
    [Fact]
    public async Task TheAudioTrackTheViewerSwitchedTo_StaysThroughTheFallBack()
    {
        using var engine = CreateEngine();
        string title = Film(engine);
        Assert.Equal(0, engine.Command("change-list", "audio-files", "append", Kept(WavFile.WriteTemp(Seconds))));
        await Plays(engine, title);
        Assert.True(engine.SetAudioStream(2));
        Breaks(engine);
        engine.BeforeSoundFallsBack = () => Works(engine);

        await _device.SetSoundAsync(new SoundOutput { Speakers = SpeakerLayout.Surround51 });

        await Until(() => Logged("The chosen sound output did not open") == 1 && engine.PlayingAudioStream is not null,
            () => $"{Sound(engine)}, track {engine.PlayingAudioStream}");
        Assert.Equal("2", engine.PlayingAudioStream);
        Assert.Equal("auto no auto-safe", Sound(engine));
    }

    [Fact]
    public async Task ASwitchOfTheAudioTrack_DuringTheFallBack_Stays()
    {
        _device.Sound = new SoundOutput { Speakers = SpeakerLayout.Surround51 };
        using var engine = CreateEngine();
        string title = Film(engine);
        Assert.Equal(0, engine.Command("change-list", "audio-files", "append", Kept(WavFile.WriteTemp(Seconds))));
        Breaks(engine);
        engine.BeforeSoundFallsBack = () => Works(engine);
        var switched = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.WhileAudioIsReselected = () =>
        {
            var viewer = Task.Run(() => switched.TrySetResult(engine.SetAudioStream(2)));
            // Time enough to get in between; a switch that waits its turn comes after.
            viewer.Wait(TimeSpan.FromMilliseconds(500));
        };

        await Plays(engine, title);

        Assert.True(await switched.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        await Settle();
        Assert.Equal("2", engine.PlayingAudioStream);
    }

    [Fact]
    public async Task PassthroughChosenAtAnotherSpeed_WaitsForTheNextTitle_AndChosenAgainAt1_TakesAtOnce()
    {
        string title = Kept(Ac3File.WriteTemp(Seconds));
        using var engine = CreateEngine();
        await Plays(engine, title);
        engine.SetSpeed(1.5);

        await _device.SetSoundAsync(new SoundOutput { Passthrough = SurroundPassthrough.DolbyOnly, Speakers = SpeakerLayout.Stereo });
        await Until(() => engine.Option("audio-channels") == "stereo");
        await Settle();
        Assert.Equal("", engine.Option("audio-spdif"));
        engine.SetSpeed(1);
        await Settle();
        Assert.Equal("", engine.Option("audio-spdif"));

        await _device.SetSoundAsync(new SoundOutput { Passthrough = SurroundPassthrough.Automatic });
        await Until(() => engine.ReadStats().PassthroughCodec == "ac3", () => engine.Option("audio-out-params/format") ?? "none");
    }

    [Fact]
    public async Task ATitleThatOpensAtAnotherSpeed_IsDecoded()
    {
        string title = Kept(Ac3File.WriteTemp(Seconds));
        _device.Sound = new SoundOutput { Passthrough = SurroundPassthrough.DolbyOnly };
        using var engine = CreateEngine();
        engine.SetSpeed(1.5);

        await Plays(engine, title);
        await Settle();

        Assert.Equal("", engine.Option("audio-spdif"));
        Assert.Null(engine.ReadStats().PassthroughCodec);
    }

    [Fact]
    public async Task PassthroughChosenOrLeft_WhileATitlePlays_TakesAtOnce()
    {
        string title = Kept(Ac3File.WriteTemp(Seconds));
        using var engine = CreateEngine();
        await Plays(engine, title);
        Assert.Null(engine.ReadStats().PassthroughCodec);

        await _device.SetSoundAsync(new SoundOutput { Passthrough = SurroundPassthrough.Automatic });
        await Until(() => engine.ReadStats().PassthroughCodec == "ac3", () => engine.Option("audio-out-params/format") ?? "none");

        await _device.SetSoundAsync(SoundOutput.Default);
        await Until(() => engine.Option("audio-out-params/format") is { } format && !format.StartsWith("spdif-", StringComparison.Ordinal));
    }

    // Which devices there are is this PC's own; each can be chosen, and the page lists the default itself.
    [Fact]
    public async Task TheDevicesForSettings_ComeFromAnMpvOfTheirOwn()
    {
        Assert.SkipUnless(File.Exists(Path.Combine(AppContext.BaseDirectory, "libmpv-2.dll")),
            "libmpv-2.dll not found; run scripts/fetch-native.ps1.");

        var devices = await new MpvSoundDevices(NullLogger<MpvSoundDevices>.Instance).ReadAsync(TestContext.Current.CancellationToken);

        Assert.All(devices, device =>
        {
            Assert.StartsWith("wasapi/", device.Id, StringComparison.Ordinal);
            Assert.NotEqual("", device.Name);
        });
    }

    [Fact]
    public async Task AClosedEngine_HearsNoMoreChanges()
    {
        var engine = CreateEngine();
        engine.Dispose();

        await _device.SetSoundAsync(new SoundOutput { IsExclusive = true });
        await Settle();

        Assert.DoesNotContain(_logs.Lines, line => line.Contains("could not be changed", StringComparison.Ordinal));
    }
}
