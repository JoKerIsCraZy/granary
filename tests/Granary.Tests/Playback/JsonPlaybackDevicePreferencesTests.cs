using System.Globalization;
using Granary.Core.Playback;
using Granary.Tests.Fakes;

namespace Granary.Tests.Playback;

/// <summary>Whether this PC plays HEVC, VP9, AV1 and HDR directly without full hardware decoding, kept across starts.</summary>
public sealed class JsonPlaybackDevicePreferencesTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "granary-tests", Guid.NewGuid().ToString("N"));
    private readonly LogSink _logs = new();

    private string FilePath => Path.Combine(_directory, "playback-device.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private JsonPlaybackDevicePreferences Create() => new(FilePath, _logs.For<JsonPlaybackDevicePreferences>());

    [Fact]
    public void AtFirst_DirectPlayNeedsTheGpu()
    {
        Assert.False(Create().DecodesInSoftware);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void TheFile_IsInTheDataDirectory() =>
        Assert.Equal(Path.Combine(Granary.Core.AppPaths.DataDirectory, "playback-device.json"), JsonPlaybackDevicePreferences.DefaultPath);

    [Fact]
    public async Task TurnedOn_StaysOnAtTheNextStart()
    {
        var preferences = Create();

        await preferences.SetDecodesInSoftwareAsync(true);

        Assert.True(preferences.DecodesInSoftware);
        Assert.True(Create().DecodesInSoftware);
        Assert.Contains("\"decodes_in_software\": true", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangesInARow_SaveTheLastOne()
    {
        var preferences = Create();

        await Task.WhenAll(preferences.SetDecodesInSoftwareAsync(true), preferences.SetDecodesInSoftwareAsync(false), preferences.SetDecodesInSoftwareAsync(true));

        Assert.True(Create().DecodesInSoftware);
    }

    [Fact]
    public async Task ASaveThatFails_KeepsTheChoiceForThisRun_AndLeavesNoHalfWrittenFile()
    {
        // A folder where the file belongs: the move onto it fails.
        Directory.CreateDirectory(FilePath);
        var preferences = Create();

        await preferences.SetDecodesInSoftwareAsync(true);

        Assert.True(preferences.DecodesInSoftware);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
        Assert.Contains(_logs.Lines, line => line.StartsWith("Warning ", StringComparison.Ordinal) && line.Contains("could not be saved", StringComparison.Ordinal));
    }

    [Fact]
    public void AtFirst_UpAndDownShowTheControlsAndMenus() =>
        Assert.Equal(PlayerUpDown.ControlsAndMenus, Create().UpDown);

    [Fact]
    public async Task UpAndDownForTheVolume_StayAtTheNextStart_WithTheOtherChoice()
    {
        var preferences = Create();

        await preferences.SetDecodesInSoftwareAsync(true);
        await preferences.SetUpDownAsync(PlayerUpDown.Volume);

        var again = Create();
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        Assert.True(again.DecodesInSoftware);
        Assert.Contains("\"up_down\": \"volume\"", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public void AtFirst_ThePlayersTimeShowsTheDuration() => Assert.False(Create().TimeLeft);

    [Fact]
    public async Task TheTimeLeft_StaysAtTheNextStart_WithTheOtherChoices()
    {
        var preferences = Create();

        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetTimeLeftAsync(true);

        var again = Create();
        Assert.True(again.TimeLeft);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        Assert.Contains("\"time_left\": true", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOlderFile_ShowsTheDuration_AndKeepsTheOtherChoices()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ \"decodes_in_software\": true, \"up_down\": \"volume\" }", TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.False(preferences.TimeLeft);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
    }

    [Fact]
    public async Task EveryChoice_SavedTogether_ComesBackAtTheNextStart()
    {
        // Each choice away from its default, so one a save leaves out comes back as the default. A new choice joins here.
        var preferences = Create();

        await preferences.SetDecodesInSoftwareAsync(true);
        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetTimeLeftAsync(true);
        await preferences.SetPassoutThresholdAsync(7);
        await preferences.SetResumeRewindSecondsAsync(12);
        await preferences.SetDiscordStatusAsync(true);
        await preferences.SetVolumeAsync(new PlayerVolume(35, IsMuted: true));
        await preferences.SetPlayerFullScreenAsync(true);
        await preferences.SetPhoneRemoteAsync(true);
        await preferences.SetCountsDownAtCreditsAsync(true);
        await preferences.SetNextUpCountdownSecondsAsync(20);

        var again = Create();
        Assert.True(again.CountsDownAtCredits);
        Assert.Equal(20, again.NextUpCountdownSeconds);
        Assert.True(again.DecodesInSoftware);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        Assert.True(again.TimeLeft);
        Assert.Equal(7, again.PassoutThreshold);
        Assert.Equal(12, again.ResumeRewindSeconds);
        Assert.True(again.DiscordStatus);
        Assert.Equal(new PlayerVolume(35, IsMuted: true), again.Volume);
        Assert.True(again.PlayerFullScreen);
        Assert.True(again.PhoneRemote);
    }

    [Fact]
    public void AtFirst_ThePlayerOpensInAWindow() => Assert.False(Create().PlayerFullScreen);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePlayersFullScreen_StaysAtTheNextStart_WithTheOtherChoices(bool fullScreen)
    {
        // From the other value, saved, so a save that left it as it was cannot pass.
        var preferences = Create();
        await preferences.SetPlayerFullScreenAsync(!fullScreen);
        Assert.Equal(!fullScreen, Create().PlayerFullScreen);

        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetPlayerFullScreenAsync(fullScreen);

        var again = Create();
        Assert.Equal(fullScreen, again.PlayerFullScreen);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        Assert.Contains(fullScreen ? "\"player_full_screen\": true" : "\"player_full_screen\": false",
            await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ \"player_full_screen\": \"yes\", \"up_down\": \"volume\" }")]
    [InlineData("{ \"player_full_screen\": 1, \"up_down\": \"volume\" }")]
    [InlineData("{ \"player_full_screen\": null, \"up_down\": \"volume\" }")]
    [InlineData("{ \"player_full_screen\": { \"on\": true, \"more\": [{ \"up_down\": \"controls\" }] }, \"up_down\": \"volume\" }")]
    [InlineData("{ \"player_full_screen\": [true, [true], { \"up_down\": \"controls\" }], \"up_down\": \"volume\" }")]
    [InlineData("{ \"up_down\": \"volume\" }")]
    public async Task AFullScreenNeitherTrueNorFalse_OrMissing_OpensInAWindow_AndKeepsTheOtherChoices(string file)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.False(preferences.PlayerFullScreen);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
        Assert.DoesNotContain(_logs.Lines, line => line.StartsWith("Warning ", StringComparison.Ordinal));
    }

    [Fact]
    public void AtFirst_NoVolumeIsKept_SoThePlayerStartsAsMpvDoes() => Assert.Null(Create().Volume);

    [Theory]
    [InlineData(40.0, false)]
    [InlineData(0.0, false)]
    [InlineData(62.5, true)]
    [InlineData(100.0, true)]
    public async Task TheVolumeAndMute_StayAtTheNextStart_WithTheOtherChoices(double percent, bool muted)
    {
        var preferences = Create();

        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetVolumeAsync(new PlayerVolume(percent, muted));

        var again = Create();
        Assert.Equal(new PlayerVolume(percent, muted), again.Volume);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        string file = await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"\"volume\": {percent}"), file, StringComparison.Ordinal);
        Assert.Contains(muted ? "\"muted\": true" : "\"muted\": false", file, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(150.0, 100.0)]
    [InlineData(-5.0, 0.0)]
    [InlineData(double.PositiveInfinity, 100.0)]
    [InlineData(double.NaN, 100.0)]
    public async Task AVolumeOutOfBounds_IsSavedAsTheNearestAllowed(double asked, double kept)
    {
        var preferences = Create();

        await preferences.SetVolumeAsync(new PlayerVolume(asked, IsMuted: false));

        Assert.Equal(new PlayerVolume(kept, IsMuted: false), preferences.Volume);
        Assert.Equal(new PlayerVolume(kept, IsMuted: false), Create().Volume);
    }

    [Theory]
    [InlineData("{ \"volume\": 250, \"muted\": true }", 100.0, true)]
    [InlineData("{ \"volume\": -3 }", 0.0, false)]
    [InlineData("{ \"volume\": 37.5 }", 37.5, false)]
    [InlineData("{ \"volume\": 40, \"muted\": null }", 40.0, false)]
    [InlineData("{ \"volume\": 40 }", 40.0, false)]
    [InlineData("{ \"volume\": 0, \"up_down\": \"volume\" }", 0.0, false)]
    public async Task AVolumeInTheFile_IsBroughtIntoRange_AndAMissingMuteIsNone(string file, double percent, bool muted)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        Assert.Equal(new PlayerVolume(percent, muted), Create().Volume);
    }

    [Theory]
    [InlineData("{ \"volume\": \"loud\", \"muted\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": \"40\", \"muted\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": true, \"muted\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": [40, [50]], \"muted\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": { \"level\": 40, \"more\": [{ \"up_down\": \"controls\" }] }, \"muted\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": null, \"muted\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"muted\": true, \"up_down\": \"volume\" }")]
    public async Task AVolumeNotANumber_OrMissing_IsFull_AndKeepsTheMuteAndTheOtherChoices(string file)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Equal(new PlayerVolume(100, IsMuted: true), preferences.Volume);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
    }

    [Theory]
    [InlineData("{ \"volume\": 40, \"muted\": \"yes\", \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": 40, \"muted\": 1, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": 40, \"muted\": { \"on\": true, \"more\": [{ \"up_down\": \"controls\" }] }, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": 40, \"muted\": [true, [false], { \"up_down\": \"controls\" }], \"up_down\": \"volume\" }")]
    public async Task AMuteNeitherTrueNorFalse_IsNotMuted_AndKeepsTheVolumeAndTheOtherChoices(string file)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Equal(new PlayerVolume(40, IsMuted: false), preferences.Volume);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
        Assert.DoesNotContain(_logs.Lines, line => line.StartsWith("Warning ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{ \"muted\": \"yes\", \"decodes_in_software\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"decodes_in_software\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": \"loud\", \"decodes_in_software\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": \"40\", \"decodes_in_software\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": null, \"decodes_in_software\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"volume\": null, \"muted\": null, \"decodes_in_software\": true, \"up_down\": \"volume\" }")]
    public async Task AnOlderFile_OrOneWithoutAReadableVolumeOrMute_KeepsNone_AndKeepsTheOtherChoices(string file)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Null(preferences.Volume);
        Assert.True(preferences.DecodesInSoftware);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
    }

    [Fact]
    public async Task WithoutAKeptVolume_NoneIsWritten()
    {
        var preferences = Create();

        await preferences.SetDiscordStatusAsync(true);

        string file = await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("\"volume\":", file, StringComparison.Ordinal);
        Assert.DoesNotContain("\"muted\":", file, StringComparison.Ordinal);
    }

    [Fact]
    public void AtFirst_TheStillWatchingPromptComesAfterThreeEpisodes() =>
        Assert.Equal(AutoPlayStreak.DefaultThreshold, Create().PassoutThreshold);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(20)]
    public async Task TheStillWatchingPrompt_StaysAtTheNextStart_WithTheOtherChoices(int episodes)
    {
        var preferences = Create();

        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetPassoutThresholdAsync(episodes);

        var again = Create();
        Assert.Equal(episodes, again.PassoutThreshold);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
    }

    [Theory]
    [InlineData("{ \"passout_threshold\": 21, \"up_down\": \"volume\" }")]
    [InlineData("{ \"passout_threshold\": -2, \"up_down\": \"volume\" }")]
    [InlineData("{ \"passout_threshold\": 99, \"up_down\": \"volume\" }")]
    [InlineData("{ \"up_down\": \"volume\" }")]
    public async Task ANumberOutOfBounds_OrAnOlderFile_MeansTheDefault_AndKeepsTheOtherChoices(string file)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Equal(AutoPlayStreak.DefaultThreshold, preferences.PassoutThreshold);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
    }

    [Fact]
    public void AtFirst_AResumeIsNotRewound() => Assert.Equal(0, Create().ResumeRewindSeconds);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(30)]
    public async Task RewindOnResume_StaysAtTheNextStart_WithTheOtherChoices(int seconds)
    {
        var preferences = Create();

        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetResumeRewindSecondsAsync(seconds);

        var again = Create();
        Assert.Equal(seconds, again.ResumeRewindSeconds);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"\"resume_rewind_seconds\": {seconds}"),
            await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(99, 30)]
    [InlineData(-5, 0)]
    public async Task ARewindOutOfBounds_IsSavedAsTheNearestAllowed(int asked, int kept)
    {
        var preferences = Create();

        await preferences.SetResumeRewindSecondsAsync(asked);

        Assert.Equal(kept, preferences.ResumeRewindSeconds);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"\"resume_rewind_seconds\": {kept}"),
            await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ \"resume_rewind_seconds\": 31, \"up_down\": \"volume\" }")]
    [InlineData("{ \"resume_rewind_seconds\": -1, \"up_down\": \"volume\" }")]
    [InlineData("{ \"resume_rewind_seconds\": 7.5, \"up_down\": \"volume\" }")]
    [InlineData("{ \"resume_rewind_seconds\": \"seven\", \"up_down\": \"volume\" }")]
    [InlineData("{ \"resume_rewind_seconds\": true, \"up_down\": \"volume\" }")]
    [InlineData("{ \"resume_rewind_seconds\": { \"seconds\": 7, \"more\": [1, { \"up_down\": \"controls\" }] }, \"up_down\": \"volume\" }")]
    [InlineData("{ \"resume_rewind_seconds\": [7, [8], { \"up_down\": \"controls\" }], \"up_down\": \"volume\" }")]
    [InlineData("{ \"resume_rewind_seconds\": null, \"up_down\": \"volume\" }")]
    [InlineData("{ \"up_down\": \"volume\" }")]
    public async Task ARewindOutOfBounds_NotWhole_NotANumber_OrMissing_MeansNone_AndKeepsTheOtherChoices(string file)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Equal(0, preferences.ResumeRewindSeconds);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
    }

    [Fact]
    public void AtFirst_TheReadAheadBufferIsTheDefault() => Assert.Equal(ReadAheadBuffer.Default, Create().ReadAhead);

    [Theory]
    [InlineData(ReadAheadBuffer.Auto, "auto")]
    [InlineData(ReadAheadBuffer.Mb150, "150mb")]
    [InlineData(ReadAheadBuffer.Mb768, "768mb")]
    [InlineData(ReadAheadBuffer.Gb1, "1gb")]
    [InlineData(ReadAheadBuffer.Gb2, "2gb")]
    [InlineData(ReadAheadBuffer.Default, "default")]
    public async Task TheReadAheadBuffer_StaysOnThisPc_AtTheNextStart_WithTheOtherChoices(ReadAheadBuffer buffer, string name)
    {
        var preferences = Create();

        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetReadAheadAsync(buffer);

        var again = Create();
        Assert.Equal(buffer, again.ReadAhead);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        Assert.Contains($"\"read_ahead\": \"{name}\"", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ \"up_down\": \"volume\" }")]
    [InlineData("{ \"read_ahead\": \"3gb\", \"up_down\": \"volume\" }")]
    [InlineData("{ \"read_ahead\": 1024, \"up_down\": \"volume\" }")]
    [InlineData("{ \"read_ahead\": [\"1gb\"], \"up_down\": \"volume\" }")]
    public async Task AnOlderFile_OrAReadAheadGranaryDoesNotKnow_IsTheDefault_AndKeepsTheOtherChoices(string file)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Equal(ReadAheadBuffer.Default, preferences.ReadAhead);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
    }

    [Fact]
    public void AtFirst_TitlesSoundAsWithoutAnyChoice() => Assert.Equal(SoundOutput.Default, Create().Sound);

    [Theory]
    [InlineData(SpeakerLayout.Automatic, "automatic", SurroundPassthrough.Automatic, "automatic")]
    [InlineData(SpeakerLayout.Stereo, "stereo", SurroundPassthrough.DtsCore, "dts_core")]
    [InlineData(SpeakerLayout.Surround51, "5.1", SurroundPassthrough.DolbyOnly, "dolby_only")]
    [InlineData(SpeakerLayout.Surround71, "7.1", SurroundPassthrough.Off, "off")]
    public async Task TheSoundOutput_StaysOnThisPc_AtTheNextStart_WithTheOtherChoices(
        SpeakerLayout speakers, string speakersName, SurroundPassthrough passthrough, string passthroughName)
    {
        var preferences = Create();
        var sound = new SoundOutput
        {
            Device = new SoundDevice("wasapi/{receiver}", "Receiver (HDMI)"), Speakers = speakers, Passthrough = passthrough, IsExclusive = true,
        };

        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetSoundAsync(sound);

        var again = Create();
        Assert.Equal(sound, again.Sound);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        string file = await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken);
        Assert.Contains($"\"speakers\": \"{speakersName}\"", file, StringComparison.Ordinal);
        Assert.Contains($"\"surround_passthrough\": \"{passthroughName}\"", file, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WindowsDefaultDevice_LeavesNoDeviceInTheFile()
    {
        var preferences = Create();

        await preferences.SetSoundAsync(new SoundOutput { Device = new SoundDevice("wasapi/{receiver}", "Receiver (HDMI)") });
        await preferences.SetSoundAsync(SoundOutput.Default);

        Assert.Null(Create().Sound.Device);
        Assert.DoesNotContain("sound_device", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ \"up_down\": \"volume\" }")]
    [InlineData("{ \"speakers\": \"9.1\", \"surround_passthrough\": \"everything\", \"exclusive_sound\": \"yes\", \"sound_device\": 3, \"up_down\": \"volume\" }")]
    [InlineData("{ \"speakers\": 5.1, \"surround_passthrough\": [\"off\"], \"exclusive_sound\": 1, \"sound_device\": \" \", \"up_down\": \"volume\" }")]
    public async Task AnOlderFile_OrASoundOutputGranaryDoesNotKnow_IsAsWithoutAnyChoice_AndKeepsTheOtherChoices(string file)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Equal(SoundOutput.Default, preferences.Sound);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
    }

    [Fact]
    public async Task ASoundDeviceWithoutItsName_IsCalledByItsId()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ \"sound_device\": \"wasapi/{receiver}\" }", TestContext.Current.CancellationToken);

        Assert.Equal(new SoundDevice("wasapi/{receiver}", "wasapi/{receiver}"), Create().Sound.Device);
    }

    [Fact]
    public async Task AnotherSoundOutput_SaysSo_ButTheSameOneAgainDoesNot()
    {
        var preferences = Create();
        int changes = 0;
        preferences.SoundChanged += (_, _) => changes++;

        await preferences.SetSoundAsync(new SoundOutput { Speakers = SpeakerLayout.Surround51 });
        await preferences.SetSoundAsync(new SoundOutput { Speakers = SpeakerLayout.Surround51 });
        await preferences.SetSoundAsync(SoundOutput.Default);

        Assert.Equal(2, changes);
    }

    [Theory]
    [InlineData("{ \"up_down\": \"volume\" }", false)]
    [InlineData("{ \"up_down\": \"volume\", \"counts_down_at_credits\": true }", true)]
    [InlineData("{ \"up_down\": \"volume\", \"counts_down_at_credits\": \"yes\" }", false)]
    public async Task TheCountdownAtTheCredits_IsOffUnlessTheFileTurnsItOn_AndKeepsTheOtherChoices(string file, bool expected)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Equal(expected, preferences.CountsDownAtCredits);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
    }

    [Theory]
    [InlineData("{ \"up_down\": \"volume\" }", 10)]
    [InlineData("{ \"up_down\": \"volume\", \"next_up_countdown_seconds\": 30 }", 30)]
    [InlineData("{ \"up_down\": \"volume\", \"next_up_countdown_seconds\": 12 }", 10)]
    [InlineData("{ \"up_down\": \"volume\", \"next_up_countdown_seconds\": 0 }", 10)]
    [InlineData("{ \"up_down\": \"volume\", \"next_up_countdown_seconds\": 1e300 }", 10)]
    [InlineData("{ \"up_down\": \"volume\", \"next_up_countdown_seconds\": \"20\" }", 10)]
    public async Task TheCountdownLength_IsTenSecondsUnlessTheFileHasAnotherChoice_AndKeepsTheOtherChoices(string file, int expected)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, file, TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Equal(expected, preferences.NextUpCountdownSeconds);
        Assert.Equal(PlayerUpDown.Volume, preferences.UpDown);
    }

    [Fact]
    public async Task ACountdownLengthThatIsNoChoice_IsSavedAsTheDefault()
    {
        var preferences = Create();
        await preferences.SetNextUpCountdownSecondsAsync(20);

        await preferences.SetNextUpCountdownSecondsAsync(7);

        Assert.Equal(10, preferences.NextUpCountdownSeconds);
        Assert.Equal(10, Create().NextUpCountdownSeconds);
    }

    [Fact]
    public void AtFirst_TheDiscordStatusIsOff() => Assert.False(Create().DiscordStatus);

    [Fact]
    public async Task TheDiscordStatus_StaysOnAtTheNextStart_WithTheOtherChoices()
    {
        var preferences = Create();

        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetDiscordStatusAsync(true);

        var again = Create();
        Assert.True(again.DiscordStatus);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        Assert.Contains("\"discord_status\": true", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOlderFile_LeavesTheDiscordStatusOff_AndKeepsTheOtherChoices()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ \"decodes_in_software\": true, \"up_down\": \"volume\" }", TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.False(preferences.DiscordStatus);
        Assert.True(preferences.DecodesInSoftware);
    }

    [Fact]
    public async Task TurningTheDiscordStatusOnOrOff_SaysSo_ButTheSameChoiceAgainDoesNot()
    {
        var preferences = Create();
        int changes = 0;
        preferences.DiscordStatusChanged += (_, _) => changes++;

        await preferences.SetDiscordStatusAsync(true);
        await preferences.SetDiscordStatusAsync(true);
        await preferences.SetDiscordStatusAsync(false);

        Assert.Equal(2, changes);
        Assert.False(Create().DiscordStatus);
    }

    [Fact]
    public async Task TheSwitch_IsOffByDefault_AndStaysAtTheNextStart()
    {
        var preferences = Create();
        Assert.False(preferences.PhoneRemote);

        await preferences.SetUpDownAsync(PlayerUpDown.Volume);
        await preferences.SetPhoneRemoteAsync(true);

        var again = Create();
        Assert.True(again.PhoneRemote);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        Assert.Contains("\"phone_remote\": true", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOlderFile_LeavesThePhoneRemoteOff_AndKeepsTheOtherChoices()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ \"discord_status\": true, \"up_down\": \"volume\" }", TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.False(preferences.PhoneRemote);
        Assert.True(preferences.DiscordStatus);
    }

    [Fact]
    public async Task TurningThePhoneRemoteOnOrOff_SaysSo_ButTheSameChoiceAgainDoesNot()
    {
        var preferences = Create();
        int changes = 0;
        preferences.PhoneRemoteChanged += (_, _) => changes++;

        await preferences.SetPhoneRemoteAsync(true);
        await preferences.SetPhoneRemoteAsync(true);
        await preferences.SetPhoneRemoteAsync(false);

        Assert.Equal(2, changes);
        Assert.False(Create().PhoneRemote);
    }

    [Fact]
    public async Task WithoutTheSleepTimerSwitch_ItWasNotTurnedOff_AndNoneIsWritten()
    {
        var preferences = Create();
        Assert.False(preferences.SleepTimerSwitchOff);

        await preferences.SetDiscordStatusAsync(true);

        Assert.DoesNotContain("sleep_timer_button", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSleepTimerSwitchTurnedOff_IsReadForThePlayerButtons_AndKeptAsItWas()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ \"discord_status\": true, \"sleep_timer_button\": false }", TestContext.Current.CancellationToken);

        var preferences = Create();
        Assert.True(preferences.SleepTimerSwitchOff);
        Assert.True(preferences.DiscordStatus);

        await preferences.SetDecodesInSoftwareAsync(true);

        Assert.Contains("\"sleep_timer_button\": false", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.True(Create().SleepTimerSwitchOff);
    }

    [Fact]
    public async Task TheSleepTimerSwitch_OnceTakenOver_IsDroppedFromTheFile_WithTheOtherChoicesKept()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ \"discord_status\": true, \"up_down\": \"volume\", \"sleep_timer_button\": false }",
            TestContext.Current.CancellationToken);
        var preferences = Create();

        await preferences.ForgetSleepTimerSwitchAsync();

        Assert.False(preferences.SleepTimerSwitchOff);
        Assert.DoesNotContain("sleep_timer_button", await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var again = Create();
        Assert.False(again.SleepTimerSwitchOff);
        Assert.True(again.DiscordStatus);
        Assert.Equal(PlayerUpDown.Volume, again.UpDown);
    }

    [Fact]
    public async Task TheSleepTimerSwitchLeftOn_WasNotTurnedOff()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ \"sleep_timer_button\": true }", TestContext.Current.CancellationToken);

        Assert.False(Create().SleepTimerSwitchOff);
    }

    [Fact]
    public async Task AnUnknownUpAndDown_ShowsTheControlsAndMenus()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ \"decodes_in_software\": true, \"up_down\": \"zoom\" }", TestContext.Current.CancellationToken);

        var preferences = Create();

        Assert.Equal(PlayerUpDown.ControlsAndMenus, preferences.UpDown);
        Assert.True(preferences.DecodesInSoftware);
    }

    [Fact]
    public async Task TheLatestSave_IsOnDiskWhenItEnds_AsTheWindowWaitsForItOnClosing()
    {
        var preferences = Create();

        var saves = new[]
        {
            preferences.SetDecodesInSoftwareAsync(true),
            preferences.SetUpDownAsync(PlayerUpDown.Volume),
            preferences.SetDecodesInSoftwareAsync(false),
            preferences.SetDecodesInSoftwareAsync(true),
        };
        try
        {
            await preferences.LatestSave.WaitAsync(TestContext.Current.CancellationToken);

            // Each save runs after the one before, so the latest ends last.
            Assert.All(saves, save => Assert.True(save.IsCompleted));
            var again = Create();
            Assert.True(again.DecodesInSoftware);
            Assert.Equal(PlayerUpDown.Volume, again.UpDown);
        }
        finally
        {
            await Task.WhenAll(saves);
        }
    }

    [Fact]
    public void BeforeAnySave_TheLatestSaveIsDone() => Assert.True(Create().LatestSave.IsCompleted);

    [Fact]
    public async Task ASave_LeavesNoTemporaryFile()
    {
        var preferences = Create();

        await preferences.SetDecodesInSoftwareAsync(true);

        Assert.Equal(["playback-device.json"], Directory.GetFiles(_directory).Select(Path.GetFileName));
    }

    [Fact]
    public async Task AnUnreadableFile_LeavesItOff()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(FilePath, "{ \"decodes_in_software\": tr", TestContext.Current.CancellationToken);

        Assert.False(Create().DecodesInSoftware);
        Assert.Contains(_logs.Lines, line => line.StartsWith("Warning ", StringComparison.Ordinal));
    }
}
