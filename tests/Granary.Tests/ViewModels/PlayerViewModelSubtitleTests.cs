using Granary.Core.Api.Playback;
using Granary.Core.Api.Subtitles;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Settings;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Player;
using Granary.Core.ViewModels.Settings;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using Granary.Tests.Settings;

namespace Granary.Tests.ViewModels;

/// <summary>The player's subtitle button, C, Add Subtitles and the Subtitle appearance panel.</summary>
public sealed class PlayerViewModelSubtitleTests
{
    private const string Track = "file:1:subtitle:0";

    private static readonly SubtitleInventoryItem English = new() { TrackId = Track, Source = "embedded", Language = "eng" };

    private readonly FakePlaybackEngine _engine = new();
    private readonly List<FakeServerPlayback> _playbacks = [];
    private readonly FakeProfileSettings _settings = new();

    private FakeServerPlayback Playback => _playbacks[^1];

    private PlayerViewModel CreateViewModel() => new(_engine, new ImmediateDispatcher(), new RecordingNavigation(), () =>
    {
        var playback = new FakeServerPlayback();
        _playbacks.Add(playback);
        return playback;
    }, new PlaybackStops(), settings: _settings);

    private async Task<PlayerViewModel> PlayingAsync()
    {
        var viewModel = CreateViewModel();
        await viewModel.StartAsync(PlayRequest.Resume("movie-1"));
        return viewModel;
    }

    private static string Json(SubtitleAppearance look) => look.ToJson().GetRawText();

    [Theory]
    [InlineData("7", true)]
    [InlineData("8", false)]
    public async Task AQueuedBrightnessSave_FollowsTheProfileAcrossTitles(string profile, bool saves)
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);
        _settings.Gate = new TaskCompletionSource();
        viewModel.SdrBrightness = 80;
        viewModel.HdrBrightness = 45;

        _settings.Owner = ("srv1", "1", profile);
        await viewModel.StartAsync(PlayRequest.Resume("movie-2"));
        var brightness = _engine.SubtitleBrightness;
        _settings.Gate.SetResult();
        // A later look save runs on the same queue, after both brightness changes.
        viewModel.Look.PickFontColor("#22c55e");
        await Until(() => _settings.Writes.Any(w => w.StartsWith("save " + SettingKeys.SubtitleAppearance, StringComparison.Ordinal)));

        Assert.Equal(saves, _settings.Writes.Exists(w => w.Contains("\"hdr\":45", StringComparison.Ordinal)));
        Assert.Equal(brightness, _engine.SubtitleBrightness);
    }

    [Fact]
    public async Task TheButton_IsThereForAServerTitle_UntilItIsLeft()
    {
        var viewModel = await PlayingAsync();
        Assert.True(viewModel.HasSubtitleMenu);

        viewModel.Leave();

        Assert.False(viewModel.HasSubtitleMenu);
        Assert.Empty(viewModel.SubtitleTracks);
    }

    [Fact]
    public async Task TheDelay_WaitsWhileNoSubtitleShows()
    {
        var viewModel = await PlayingAsync();
        Playback.RaiseSubtitles([English], selected: null);
        Assert.False(viewModel.IsSubtitleOn);
        Assert.False(viewModel.CanDelayEarlier);
        Assert.False(viewModel.CanDelayLater);

        Playback.RaiseSubtitles([English], Track);

        Assert.True(viewModel.IsSubtitleOn);
        Assert.True(viewModel.CanDelayLater);
    }

    [Fact]
    public async Task C_TurnsTheSubtitleOff_AndBringsItBack()
    {
        var viewModel = await PlayingAsync();
        Playback.RaiseSubtitles([English], Track);

        viewModel.ToggleSubtitles();
        Playback.RaiseSubtitles([English], selected: null);
        viewModel.ToggleSubtitles();

        Assert.Equal([null, Track], Playback.SubtitlePicks);
    }

    [Fact]
    public async Task C_WithNothingToBringBack_DoesNothing()
    {
        var viewModel = await PlayingAsync();
        Playback.RaiseSubtitles([English], selected: null);

        viewModel.ToggleSubtitles();

        Assert.Empty(Playback.SubtitlePicks);
    }

    [Fact]
    public async Task ANewTitle_ForgetsTheTrackToBringBack()
    {
        var viewModel = await PlayingAsync();
        Playback.RaiseSubtitles([English], Track);

        await viewModel.StartAsync(PlayRequest.Resume("movie-2"));
        Playback.RaiseSubtitles([English], selected: null);
        viewModel.ToggleSubtitles();

        Assert.Empty(Playback.SubtitlePicks);
    }

    [Fact]
    public async Task AnAddedSubtitle_GoesToThePlayback_ForTheFileThatPlays()
    {
        var viewModel = await PlayingAsync();
        Playback.PlayingFileId = "42";

        viewModel.ShowAddedSubtitle("77");

        Assert.Equal("42", viewModel.SubtitleFileId);
        Assert.Equal(["77"], Playback.AddedSubtitles);
    }

    [Fact]
    public async Task AddSubtitles_OpensForTheFileThatPlays_OnTheProfilesSubtitleLanguage()
    {
        var silo = new ScriptedSilo();
        silo.On(HttpMethod.Get, "api/v2/subtitles/providers/status", ScriptedSilo.Json(System.Net.HttpStatusCode.OK,
            """{ "allowed": true, "enabled": true, "providers": [], "revision": "1", "schema_version": 1, "state": "available" }"""));
        var dialog = new AddSubtitlesViewModel(new SubtitlesApi(silo.Http),
            new FakeSessionManager { State = SessionState.Ready, ActiveServer = ScriptedSilo.Server, ProfileId = "7" },
            new LogSink().For<AddSubtitlesViewModel>());
        var viewModel = await PlayingAsync();

        // Before a plan there is no file to add to.
        Assert.False(viewModel.OpenAddSubtitles(dialog));
        Assert.Null(dialog.SearchLanguage);

        Playback.PlayingFileId = "42";
        Playback.PreferredSubtitleLanguage = "de";

        Assert.True(viewModel.OpenAddSubtitles(dialog));
        Assert.Equal("de", dialog.SearchLanguage?.Value);
    }

    [Fact]
    public async Task TheAppearancePanel_OpensOnTheLookThatShows_ThenTheProfiles()
    {
        var viewModel = await PlayingAsync();
        var profiles = SubtitleAppearance.Default with { FontColor = "#facc15" };
        _settings.Set(SettingKeys.SubtitleAppearance, Json(profiles));

        viewModel.OpenAppearanceCommand.Execute(null);

        Assert.True(viewModel.IsAppearanceOpen);
        Assert.Equal(profiles, viewModel.Look.Appearance);
        // Changed on another device since the title started: the player takes it too.
        Assert.Equal(profiles, _engine.SubtitleLook);
        Assert.Equal(PlayerViewModel.AppearanceSavedText, viewModel.AppearanceStatus);
    }

    [Fact]
    public async Task AChange_ShowsAtOnce_AndIsSavedForTheProfile_ClearingThisDevicesLookOnce()
    {
        var viewModel = await PlayingAsync();
        _settings.Set(SettingKeys.SubtitleAppearance, Json(SubtitleAppearance.Default), "profile_device");
        viewModel.OpenAppearanceCommand.Execute(null);

        viewModel.Look.SelectedFontSize = viewModel.Look.FontSizeChoices.Single(c => c.Value == "xlarge");
        viewModel.Look.TextOutline = true;

        Assert.Equal(68, _engine.SubtitleLook?.FontSize);
        Assert.True(_engine.SubtitleLook?.TextOutline);
        Assert.Equal(2, _settings.Writes.Count);
        Assert.EndsWith("clearing the device", _settings.Writes[0], StringComparison.Ordinal);
        Assert.DoesNotContain("clearing the device", _settings.Writes[1], StringComparison.Ordinal);
        Assert.Contains("\"fontSize\":\"xlarge\"", _settings.Writes[1], StringComparison.Ordinal);
        Assert.Contains("\"textOutline\":true", _settings.Writes[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangesWhileASaveIsOnItsWay_SaveOnlyTheLatest()
    {
        var viewModel = await PlayingAsync();
        viewModel.OpenAppearanceCommand.Execute(null);
        _settings.Gate = new TaskCompletionSource();

        viewModel.Look.SelectedPosition = viewModel.Look.PositionChoices.Single(c => c.Value == "top");
        viewModel.Look.SelectedPosition = viewModel.Look.PositionChoices.Single(c => c.Value == "lower-third");
        viewModel.Look.SelectedPosition = viewModel.Look.PositionChoices.Single(c => c.Value == "bottom");
        _settings.Gate.SetResult();
        await Until(() => _settings.Writes.Count == 2);

        Assert.Contains("\"position\":\"top\"", _settings.Writes[0], StringComparison.Ordinal);
        Assert.Contains("\"position\":\"bottom\"", _settings.Writes[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedSave_SaysSo_AndKeepsTheLookOnScreen()
    {
        var viewModel = await PlayingAsync();
        viewModel.OpenAppearanceCommand.Execute(null);
        _settings.Refuses = true;

        viewModel.Look.PickFontColor("#22c55e");
        await Until(() => viewModel.AppearanceStatus != PlayerViewModel.AppearanceSavedText);

        Assert.Equal("Couldn't save. The next change tries again.", viewModel.AppearanceStatus);
        Assert.Equal("#22c55e", _engine.SubtitleLook?.FontColor);
    }

    [Fact]
    public async Task ALookTheServerDidNotTake_StaysWhenThePanelOpensAgain()
    {
        var viewModel = await PlayingAsync();
        _settings.Set(SettingKeys.SubtitleAppearance, Json(SubtitleAppearance.Default));
        viewModel.OpenAppearanceCommand.Execute(null);
        _settings.Refuses = true;
        viewModel.Look.PickFontColor("#22c55e");
        await Until(() => viewModel.AppearanceStatus != PlayerViewModel.AppearanceSavedText);

        viewModel.CloseAppearanceCommand.Execute(null);
        viewModel.OpenAppearanceCommand.Execute(null);

        Assert.Equal("#22c55e", viewModel.Look.Appearance.FontColor);
        Assert.Equal("#22c55e", _engine.SubtitleLook?.FontColor);
    }

    [Fact]
    public async Task UseFallbackStyle_ClearsTheStoredLooks_AndShowsTheServersDefault()
    {
        var viewModel = await PlayingAsync();
        viewModel.OpenAppearanceCommand.Execute(null);
        viewModel.Look.PickFontColor("#22c55e");
        var fallback = SubtitleAppearanceEditor.WebDefault with { FontColor = "#9ca3af" };
        _settings.Set(SettingKeys.SubtitleAppearance, Json(fallback), "default");

        await viewModel.ResetAppearanceCommand.ExecuteAsync(null);

        Assert.Equal("reset " + SettingKeys.SubtitleAppearance, _settings.Writes[^1]);
        Assert.Equal(fallback, viewModel.Look.Appearance);
        Assert.Equal(fallback, _engine.SubtitleLook);
    }

    private const string BrightnessKey = SettingKeys.SubtitleBrightness;

    // A title of a server that has the setting: the profile's brightness as the start read it, and as the server has it.
    private async Task<PlayerViewModel> PlayingWithBrightnessAsync(SubtitleBrightness brightness, string source = "profile")
    {
        var viewModel = await PlayingAsync();
        Playback.Preferences = Playback.Preferences with { SubtitleBrightness = brightness };
        _settings.Set(BrightnessKey, brightness.ToJson().GetRawText(), source);
        return viewModel;
    }

    private void PicturesGoOutIn(SubtitleDynamicRange range, bool paused = false) =>
        _engine.RaiseState(_engine.Current with { SubtitleRange = range, IsPaused = paused, Sequence = 0 });

    [Fact]
    public async Task AServerWithoutSubtitleBrightness_ShowsNoBrightness_AndSavesNone()
    {
        var viewModel = await PlayingAsync();

        viewModel.OpenAppearanceCommand.Execute(null);
        viewModel.HdrBrightness = 40;

        Assert.False(viewModel.HasBrightness);
        // What the player itself tells the engine: nothing is dimmed, and a box nobody sees changes nothing.
        Assert.Equal(SubtitleBrightness.Default, _engine.SubtitleBrightness);
        Assert.Empty(_settings.Writes);
    }

    [Fact]
    public async Task TheBrightness_OpensOnTheProfiles_AndSaysWhichRangePlays()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        PicturesGoOutIn(SubtitleDynamicRange.Hdr);
        // Changed on another device since the title started: the player takes it too.
        _settings.Set(BrightnessKey, """{ "sdr": 90, "hdr": 50 }""");

        viewModel.OpenAppearanceCommand.Execute(null);

        Assert.True(viewModel.HasBrightness);
        Assert.Equal((90, 50, 100), (viewModel.SdrBrightness, viewModel.HdrBrightness, viewModel.DolbyVisionBrightness));
        Assert.Equal(new SubtitleBrightness(90, 50, 100), _engine.SubtitleBrightness);
        Assert.Equal("Playing in HDR", viewModel.PlayingRangeText);
        Assert.Equal(50, viewModel.PlayingBrightness);
        Assert.Empty(_settings.Writes);
    }

    [Fact]
    public async Task TheRangeThatPlays_IsFollowedWhileThePanelIsOpen_AlsoWhilePaused()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);
        Assert.Equal(("Playing in SDR", 90), (viewModel.PlayingRangeText, viewModel.PlayingBrightness));

        // HDR output took a moment to start; then the monitor left HDR while the title was paused.
        PicturesGoOutIn(SubtitleDynamicRange.Hdr);
        Assert.Equal(("Playing in HDR", 60), (viewModel.PlayingRangeText, viewModel.PlayingBrightness));
        PicturesGoOutIn(SubtitleDynamicRange.Sdr, paused: true);
        Assert.Equal(("Playing in SDR", 90), (viewModel.PlayingRangeText, viewModel.PlayingBrightness));
    }

    [Fact]
    public async Task ATitleWhoseStartCouldNotReadTheBrightness_ShowsItOnceThePanelReadsIt()
    {
        // The start's request failed, so the title began without a brightness; the server has the setting.
        var viewModel = await PlayingAsync();
        _settings.Set(BrightnessKey, """{ "sdr": 80, "hdr": 60, "dolbyVision": 40 }""");

        viewModel.OpenAppearanceCommand.Execute(null);

        Assert.True(viewModel.HasBrightness);
        Assert.Equal(new SubtitleBrightness(80, 60, 40), _engine.SubtitleBrightness);
    }

    [Fact]
    public async Task AChangedBrightness_DimsAtOnce_AndIsSavedForTheProfile()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);

        viewModel.SdrBrightness = 55;

        Assert.Equal(new SubtitleBrightness(55, 60, 40), _engine.SubtitleBrightness);
        // The whole value, to the profile, and this device's row is left alone.
        Assert.Equal(["""save playback.subtitle_brightness {"sdr":55,"hdr":60,"dolbyVision":40}"""], _settings.Writes);
        Assert.Equal(PlayerViewModel.AppearanceSavedText, viewModel.AppearanceStatus);
    }

    [Fact]
    public async Task ASave_GoesOverWhatTheServerHasThen_SoARangeChangedElsewhereStays()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);
        // Another device set SDR since the panel read the setting.
        _settings.Set(BrightnessKey, """{ "sdr": 70, "hdr": 60, "dolbyVision": 40 }""");

        viewModel.HdrBrightness = 55;

        Assert.Equal(["""save playback.subtitle_brightness {"sdr":70,"hdr":55,"dolbyVision":40}"""], _settings.Writes);
        // And the panel and the picture take the other device's change too.
        Assert.Equal((70, 55, 40), (viewModel.SdrBrightness, viewModel.HdrBrightness, viewModel.DolbyVisionBrightness));
        Assert.Equal(new SubtitleBrightness(70, 55, 40), _engine.SubtitleBrightness);
    }

    [Fact]
    public async Task ABrightnessThisDeviceKeeps_IsSavedOnTheDevice_SoItsOtherRangesStay()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(100, 70, 100), "profile_device");
        viewModel.OpenAppearanceCommand.Execute(null);

        viewModel.SdrBrightness = 80;

        Assert.Equal(["""save playback.subtitle_brightness {"sdr":80,"hdr":70,"dolbyVision":100} on the device"""], _settings.Writes);
    }

    [Fact]
    public async Task ChangesWhileABrightnessSaveIsOnItsWay_AreSavedTogether()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);
        _settings.Gate = new TaskCompletionSource();

        viewModel.SdrBrightness = 80;
        // The preview follows with the change itself, before any save is back.
        Assert.Equal(80, viewModel.PlayingBrightness);
        viewModel.HdrBrightness = 50;
        viewModel.HdrBrightness = 45;
        _settings.Gate.SetResult();
        await Until(() => _settings.Writes.Count == 2);

        Assert.Equal(
            [
                """save playback.subtitle_brightness {"sdr":80,"hdr":60,"dolbyVision":40}""",
                """save playback.subtitle_brightness {"sdr":80,"hdr":45,"dolbyVision":40}""",
            ], _settings.Writes);
        Assert.Equal(new SubtitleBrightness(80, 45, 40), _engine.SubtitleBrightness);
    }

    [Fact]
    public async Task ABrightnessOutsideTheLimits_IsBroughtInside_AndAnEmptiedBoxGetsItsValueBack()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);

        viewModel.SdrBrightness = 3;
        viewModel.DolbyVisionBrightness = double.NaN;

        Assert.Equal((10, 60, 40), (viewModel.SdrBrightness, viewModel.HdrBrightness, viewModel.DolbyVisionBrightness));
        Assert.Equal(new SubtitleBrightness(10, 60, 40), _engine.SubtitleBrightness);
        Assert.Single(_settings.Writes);
    }

    [Fact]
    public async Task ABrightnessTheServerDidNotTake_SaysSo_StaysOnScreen_AndGoesWithTheNextChange()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);
        _settings.Refuses = true;

        viewModel.HdrBrightness = 30;
        await Until(() => viewModel.AppearanceStatus != PlayerViewModel.AppearanceSavedText);
        viewModel.CloseAppearanceCommand.Execute(null);
        viewModel.OpenAppearanceCommand.Execute(null);

        Assert.Equal(30, viewModel.HdrBrightness);
        Assert.Equal(new SubtitleBrightness(90, 30, 40), _engine.SubtitleBrightness);

        _settings.Refuses = false;
        viewModel.SdrBrightness = 85;

        Assert.Equal("""save playback.subtitle_brightness {"sdr":85,"hdr":30,"dolbyVision":40}""", _settings.Writes[^1]);
        Assert.Equal(PlayerViewModel.AppearanceSavedText, viewModel.AppearanceStatus);
    }

    [Fact]
    public async Task UseFallbackStyle_ClearsTheBrightnessToo_AndShowsWhatTheServerHasThen()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40), "profile_device");
        viewModel.OpenAppearanceCommand.Execute(null);
        viewModel.HdrBrightness = 55;
        _settings.Set(BrightnessKey, """{ "sdr": 100, "hdr": 100, "dolbyVision": 100 }""", "default");

        await viewModel.ResetAppearanceCommand.ExecuteAsync(null);

        Assert.Equal(["reset " + SettingKeys.SubtitleAppearance, "reset " + BrightnessKey], _settings.Writes.TakeLast(2));
        Assert.Equal((100, 100, 100), (viewModel.SdrBrightness, viewModel.HdrBrightness, viewModel.DolbyVisionBrightness));
        Assert.Equal(SubtitleBrightness.Default, _engine.SubtitleBrightness);
        // No value of this device's is left, so the next change is the profile's.
        viewModel.SdrBrightness = 70;
        Assert.DoesNotContain("on the device", _settings.Writes[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABrightnessResetThatFails_LeavesTheLookCleared_AndTheBrightnessOnScreenAsUnsaved()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);
        // A change still waiting for its save when the reset is pressed, and a reset the server takes for the look only.
        _settings.Gate = new TaskCompletionSource();
        viewModel.Look.PickFontColor("#22c55e");
        viewModel.HdrBrightness = 55;
        _settings.RefusesOnly = "reset " + BrightnessKey;

        var reset = viewModel.ResetAppearanceCommand.ExecuteAsync(null);
        _settings.Gate.SetResult();
        await reset;

        Assert.Equal("Couldn't reset the look. Try again.", viewModel.AppearanceStatus);
        Assert.Equal(SubtitleAppearanceEditor.WebDefault, viewModel.Look.Appearance);
        // The change the reset set aside was never saved: it shows, a read does not take it back, and the next change saves it.
        Assert.DoesNotContain(_settings.Writes, write => write.StartsWith("save " + BrightnessKey, StringComparison.Ordinal));
        viewModel.CloseAppearanceCommand.Execute(null);
        viewModel.OpenAppearanceCommand.Execute(null);
        Assert.Equal(55, viewModel.HdrBrightness);
        Assert.Equal(new SubtitleBrightness(90, 55, 40), _engine.SubtitleBrightness);

        viewModel.SdrBrightness = 80;

        Assert.Equal("""save playback.subtitle_brightness {"sdr":80,"hdr":55,"dolbyVision":40}""", _settings.Writes[^1]);
    }

    [Fact]
    public async Task AChangeMadeWhileAResetFails_IsSavedWithTheOnesTheResetSetAside()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);
        _settings.Gate = new TaskCompletionSource();
        viewModel.HdrBrightness = 55;
        _settings.RefusesOnly = "reset " + BrightnessKey;

        var reset = viewModel.ResetAppearanceCommand.ExecuteAsync(null);
        // Another range, changed before the reset is back.
        viewModel.SdrBrightness = 80;
        _settings.Gate.SetResult();
        await reset;
        await Until(() => _settings.Writes[^1].StartsWith("save " + BrightnessKey, StringComparison.Ordinal));

        // Both are still the viewer's: the later change's save carries the earlier one too, and neither box goes back.
        Assert.Equal("""save playback.subtitle_brightness {"sdr":80,"hdr":55,"dolbyVision":40}""", _settings.Writes[^1]);
        Assert.Equal((80, 55, 40), (viewModel.SdrBrightness, viewModel.HdrBrightness, viewModel.DolbyVisionBrightness));
        Assert.Equal(new SubtitleBrightness(80, 55, 40), _engine.SubtitleBrightness);
    }

    [Fact]
    public async Task AChangeMadeWhileAResetFails_IsSavedWithTheEarlierOnes_AlsoOnceTheNextTitlePlays()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);
        _settings.Gate = new TaskCompletionSource();
        viewModel.HdrBrightness = 55;
        _settings.RefusesOnly = "reset " + BrightnessKey;
        var reset = viewModel.ResetAppearanceCommand.ExecuteAsync(null);
        viewModel.SdrBrightness = 80;

        await viewModel.StartAsync(PlayRequest.Resume("movie-2"));
        var brightness = _engine.SubtitleBrightness;
        var status = viewModel.AppearanceStatus;
        _settings.Gate.SetResult();
        await reset;
        await Until(() => _settings.Writes[^1].StartsWith("save " + BrightnessKey, StringComparison.Ordinal));

        Assert.Equal("""save playback.subtitle_brightness {"sdr":80,"hdr":55,"dolbyVision":40}""", _settings.Writes[^1]);
        // The new title keeps what it started with, and hears nothing of the title before.
        Assert.Equal(brightness, _engine.SubtitleBrightness);
        Assert.Equal(status, viewModel.AppearanceStatus);
    }

    [Fact]
    public async Task ANewTitle_StartsUndimmed_AndShowsItsOwnBrightness()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        viewModel.OpenAppearanceCommand.Execute(null);
        viewModel.HdrBrightness = 55;
        _settings.Values.Remove(BrightnessKey);

        // A file played without a server, say, or a title of a server without the setting: neither sets a brightness.
        await viewModel.StartAsync(PlayRequest.Resume("movie-2"));

        Assert.Equal(SubtitleBrightness.Default, _engine.SubtitleBrightness);
        viewModel.OpenAppearanceCommand.Execute(null);
        Assert.False(viewModel.HasBrightness);
    }

    [Fact]
    public async Task AReadStillOnItsWay_WhenANewTitleStarts_IsNotThatTitles()
    {
        var viewModel = await PlayingWithBrightnessAsync(new SubtitleBrightness(90, 60, 40));
        _settings.Set(SettingKeys.SubtitleAppearance, Json(SubtitleAppearance.Default with { FontColor = "#facc15" }));
        _settings.Set(BrightnessKey, """{ "sdr": 20, "hdr": 20, "dolbyVision": 20 }""");
        _settings.ReadGate = new TaskCompletionSource();
        viewModel.OpenAppearanceCommand.Execute(null);

        await viewModel.StartAsync(PlayRequest.Resume("movie-2"));
        var lookAtTheStart = _engine.SubtitleLook;
        _settings.ReadGate.SetResult();
        await Task.Yield();

        // The answer was for the title before: the new one keeps what its own start set.
        Assert.Equal(SubtitleBrightness.Default, _engine.SubtitleBrightness);
        Assert.Equal(lookAtTheStart, _engine.SubtitleLook);
    }

    [Fact]
    public async Task ANewTitle_ClosesThePanel()
    {
        var viewModel = await PlayingAsync();
        viewModel.OpenAppearanceCommand.Execute(null);

        await viewModel.StartAsync(PlayRequest.Resume("movie-2"));

        Assert.False(viewModel.IsAppearanceOpen);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(5);
        }
        Assert.True(condition());
    }
}
