using System.Net;
using Granary.Core.Api.Settings;
using Granary.Core.Playback;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Playback;

/// <summary>The profile settings playback uses (docs/api-contract.md, 6.6), read through the effective-settings call.</summary>
public sealed class PlaybackPreferencesTests
{
    private const string EffectivePath = "api/v2/settings/values/effective";

    private readonly ScriptedSilo _silo = new();
    private readonly LogSink _logs = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private PlaybackPreferencesReader Create() => new(new SettingsApi(_silo.Http), _logs.For<PlaybackPreferencesReader>());

    [Fact]
    public async Task Read_AsksForTheKeysPlaybackUses()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """{ "items": [], "revision": 1 }"""));

        await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Equal(
            [
                "?keys=playback.auto_play_next_preview",
                "?keys=playback.intro_skip_mode&keys=playback.auto_skip_credits&keys=playback.auto_skip_recap&keys=playback.auto_play_next"
                    + "&keys=playback.next_up_prompt_seconds",
                "?keys=playback.next_up_enabled",
                "?keys=playback.preferred_quality&keys=playback.max_bitrate_kbps&keys=player.video_skip_back_seconds&keys=player.video_skip_forward_seconds"
                    + "&keys=player.playback_speed",
                "?keys=playback.show_marker_confidence&keys=playback.show_marker_source",
                "?keys=playback.subtitle_appearance&keys=player.subtitle_sync_ms",
                "?keys=playback.subtitle_brightness",
                "?keys=player.audio_sync_ms",
                "?keys=player.sleep_timer_default_minutes",
            ],
            _silo.SentTo(HttpMethod.Get, EffectivePath).Select(r => r.Uri.Query).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Read_TakesThisDevicesSleepTimerDuration_AndKeepsTheDefaultForAnOddOne()
    {
        Assert.Equal(90, (await SleepTimerReadAsync("90")).SleepTimerMinutes);
        Assert.Equal(0, (await SleepTimerReadAsync("0")).SleepTimerMinutes);
        Assert.Equal(PlaybackPreferences.DefaultSleepTimerMinutes, (await SleepTimerReadAsync("500")).SleepTimerMinutes);
        Assert.Equal(PlaybackPreferences.DefaultSleepTimerMinutes, (await SleepTimerReadAsync("\"long\"")).SleepTimerMinutes);
    }

    [Fact]
    public async Task Read_AServerWithoutTheSleepTimersDuration_StartsOnTheDefault()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Problem(422, "validation_failed"));

        Assert.Equal(30, (await Create().ReadAsync(ScriptedSilo.Base, Token)).SleepTimerMinutes);
    }

    private async Task<PlaybackPreferences> SleepTimerReadAsync(string value)
    {
        var silo = new ScriptedSilo();
        silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK,
            $$"""{ "items": [ { "key": "player.sleep_timer_default_minutes", "value": {{value}}, "source": "profile_device" } ], "revision": 1 }"""));
        return await new PlaybackPreferencesReader(new SettingsApi(silo.Http), _logs.For<PlaybackPreferencesReader>()).ReadAsync(ScriptedSilo.Base, Token);
    }

    [Fact]
    public async Task Read_TakesTheProfilesValues()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """
            {
              "items": [
                { "key": "playback.preferred_quality", "value": "1080P", "source": "profile", "definition_revision": 3 },
                { "key": "playback.max_bitrate_kbps", "value": 8000, "source": "profile_device" },
                { "key": "player.video_skip_back_seconds", "value": 15, "source": "profile" },
                { "key": "player.video_skip_forward_seconds", "value": 45, "source": "profile" },
                { "key": "something.else", "value": { "nested": true } }
              ],
              "revision": 8
            }
            """));

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        // The answer has no audio delay: the default, none.
        Assert.Equal(new PlaybackPreferences("1080p", 8000, 15, 45) { AudioDelayMs = 0 }, preferences);
    }

    [Fact]
    public async Task Read_KeepsTheDefaultsForMissingNullOrUnusableValues()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """
            {
              "items": [
                { "key": "playback.preferred_quality", "value": "", "source": "default" },
                { "key": "playback.max_bitrate_kbps", "value": null, "source": "default" },
                { "key": "player.video_skip_back_seconds", "value": -4, "source": "profile" },
                { "key": "player.video_skip_forward_seconds", "value": "thirty", "source": "profile" }
              ],
              "revision": 2
            }
            """));

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Equal(PlaybackPreferences.Default with { AudioDelayMs = 0 }, preferences);
    }

    [Fact]
    public async Task Read_FallsBackToTheDefaults_WhenTheServerRefusesTheKeys()
    {
        // An older server that does not know a key fails the whole batch.
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Problem(422, "validation_failed"));

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Equal(PlaybackPreferences.Default with { AudioDelayRefused = true }, preferences);
        Assert.Contains(_logs.Lines, l => l.Contains("settings", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Read_FallsBackToTheDefaults_WhenTheServerIsUnreachable()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.NetworkError());

        Assert.Equal(PlaybackPreferences.Default, await Create().ReadAsync(ScriptedSilo.Base, Token));
    }

    [Fact]
    public async Task Read_TakesTheSubtitleBrightness_AndWhetherItIsThisDevices()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """
            { "items": [ { "key": "playback.subtitle_brightness", "source": "profile_device", "value": { "sdr": 90, "hdr": 55 } } ], "revision": 32 }
            """));

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Equal(new SubtitleBrightness(90, 55, 100), preferences.SubtitleBrightness);
        Assert.True(preferences.SubtitleBrightnessOnDevice);
    }

    [Fact]
    public async Task Read_AServerWithoutSubtitleBrightness_HasNone()
    {
        // An older server refuses the key (422); one that answers without it has none either.
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Problem(422, "validation_failed"));
        Assert.Null((await Create().ReadAsync(ScriptedSilo.Base, Token)).SubtitleBrightness);

        var silo = new ScriptedSilo();
        silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """{ "items": [], "revision": 31 }"""));
        var preferences = await new PlaybackPreferencesReader(new SettingsApi(silo.Http), _logs.For<PlaybackPreferencesReader>())
            .ReadAsync(ScriptedSilo.Base, Token);
        Assert.Null(preferences.SubtitleBrightness);
        Assert.False(preferences.SubtitleBrightnessOnDevice);
    }

    [Fact]
    public async Task Read_TakesTheSubtitleStyleAndDelay()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """
            {
              "items": [
                { "key": "playback.subtitle_appearance", "source": "profile", "value": {
                  "fontSize": "xlarge", "fontFamily": "serif", "fontColor": "#FFFF00", "textOpacity": 80, "backgroundColor": "#101010",
                  "backgroundStyle": "box", "backgroundOpacity": 60, "textOutline": true, "textOutlineColor": "#222222", "position": "top" } },
                { "key": "player.subtitle_sync_ms", "value": -250, "source": "profile_device" }
              ],
              "revision": 3
            }
            """));

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Equal(new SubtitleAppearance(68, "serif", "#ffff00", 80, "#101010", SubtitleBackground.Box, 60, true, "#222222", SubtitlePosition.Top),
            preferences.Subtitles);
        Assert.Equal(-250, preferences.SubtitleDelayMs);
        Assert.True(preferences.SubtitleDelayOnDevice);
    }

    [Theory]
    [InlineData("-250", -250)]
    [InlineData("8000", 5000)]
    [InlineData("\"late\"", 0)]
    public async Task Read_TakesThisDevicesAudioDelay_WithinFiveSeconds(string value, int expected)
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK,
            $$"""{ "items": [ { "key": "player.audio_sync_ms", "value": {{value}}, "source": "profile_device" } ], "revision": 3 }"""));

        Assert.Equal(expected, (await Create().ReadAsync(ScriptedSilo.Base, Token)).AudioDelayMs);
    }

    [Fact]
    public async Task Read_AServerThatRefusesOnlyTheAudioDelay_StillGivesEverythingElse()
    {
        _silo.OnUrl(HttpMethod.Get, EffectivePath, (uri, _) => uri.Query.Contains("player.audio_sync_ms", StringComparison.Ordinal)
            ? ScriptedSilo.Problem(422, "validation_failed")()
            : ScriptedSilo.Json(HttpStatusCode.OK, """
                {
                  "items": [
                    { "key": "playback.preferred_quality", "value": "720p", "source": "profile" },
                    { "key": "playback.max_bitrate_kbps", "value": 4000, "source": "profile" },
                    { "key": "player.video_skip_back_seconds", "value": 5, "source": "profile" },
                    { "key": "player.video_skip_forward_seconds", "value": 15, "source": "profile" },
                    { "key": "player.playback_speed", "value": 1.5, "source": "profile_device" },
                    { "key": "player.sleep_timer_default_minutes", "value": 45, "source": "profile_device" }
                  ],
                  "revision": 4
                }
                """)());

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Equal(new PlaybackPreferences("720p", 4000, 5, 15), preferences with { Speed = 1, SleepTimerMinutes = 30, AudioDelayRefused = false });
        Assert.Equal(1.5, preferences.Speed);
        Assert.Equal(45, preferences.SleepTimerMinutes);
        Assert.True(preferences.AudioDelayRefused);
        Assert.Null(preferences.AudioDelayMs);
    }

    [Fact]
    public async Task Read_AnAudioDelayThatCouldNotBeRead_IsUnknown_NotRefused()
    {
        _silo.OnUrl(HttpMethod.Get, EffectivePath, (uri, _) => uri.Query.Contains("player.audio_sync_ms", StringComparison.Ordinal)
            ? ScriptedSilo.NetworkError()()
            : ScriptedSilo.Json(HttpStatusCode.OK, """{ "items": [], "revision": 1 }""")());

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Null(preferences.AudioDelayMs);
        Assert.False(preferences.AudioDelayRefused);
    }

    [Fact]
    public async Task Read_TakesTheMarkerSettings()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """
            {
              "items": [
                { "key": "playback.intro_skip_mode", "value": "always", "source": "profile_device" },
                { "key": "playback.auto_skip_credits", "value": true, "source": "profile" },
                { "key": "playback.auto_skip_recap", "value": true, "source": "profile" },
                { "key": "playback.auto_play_next", "value": false, "source": "profile" },
                { "key": "playback.next_up_prompt_seconds", "value": 45, "source": "profile" }
              ],
              "revision": 7
            }
            """));

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Equal(new MarkerSettings(MarkerSettings.Always, true, true, false, 45), preferences.Markers);
    }

    [Theory]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public async Task Read_TakesWhetherTheNextEpisodeIsOffered(string value, bool expected)
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK,
            $$"""{ "items": [ { "key": "playback.next_up_enabled", "value": {{value}}, "source": "profile" } ], "revision": 33 }"""));

        Assert.Equal(expected, (await Create().ReadAsync(ScriptedSilo.Base, Token)).Markers.NextUpEnabled);
    }

    [Theory]
    [InlineData("false", false)]
    [InlineData("true", true)]
    [InlineData("\"yes\"", false)]
    public async Task Read_TakesWhetherTheNextEpisodeIsOfferedAsTheCreditsStart(string value, bool expected)
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK,
            $$"""{ "items": [ { "key": "playback.auto_play_next_preview", "value": {{value}}, "source": "profile" } ], "revision": 33 }"""));

        Assert.Equal(expected, (await Create().ReadAsync(ScriptedSilo.Base, Token)).Markers.NextUpAtCredits);
    }

    [Fact]
    public async Task Read_AServerThatRefusesThePreviewAtTheCredits_KeepsTheOtherSettings()
    {
        _silo.OnUrl(HttpMethod.Get, EffectivePath, (uri, _) => uri.Query.Contains("auto_play_next_preview", StringComparison.Ordinal)
            ? ScriptedSilo.Problem(422, "validation_failed")()
            : ScriptedSilo.Json(HttpStatusCode.OK,
                """{ "items": [ { "key": "playback.next_up_prompt_seconds", "value": 60 }, { "key": "playback.next_up_enabled", "value": false } ], "revision": 33 }""")());

        var markers = (await Create().ReadAsync(ScriptedSilo.Base, Token)).Markers;

        Assert.False(markers.NextUpAtCredits);
        Assert.False(markers.NextUpEnabled);
        Assert.Equal(60, markers.NextUpPromptSeconds);
    }

    [Fact]
    public async Task Read_ServerFromBeforeTheNextUpSwitch_OffersTheNextEpisode_AndKeepsTheOtherSettings()
    {
        _silo.OnUrl(HttpMethod.Get, EffectivePath, (uri, _) => uri.Query.Contains("next_up_enabled", StringComparison.Ordinal)
            ? ScriptedSilo.Problem(422, "validation_failed")()
            : ScriptedSilo.Json(HttpStatusCode.OK,
                """{ "items": [ { "key": "playback.next_up_prompt_seconds", "value": 60, "source": "profile" } ], "revision": 32 }""")());

        var markers = (await Create().ReadAsync(ScriptedSilo.Base, Token)).Markers;

        Assert.True(markers.NextUpEnabled);
        Assert.Equal(60, markers.NextUpPromptSeconds);
    }

    [Fact]
    public async Task Read_AnUnknownIntroMode_NeitherPromptsNorSkips_AndOddValuesKeepTheDefaults()
    {
        // Silo's web player treats a mode it does not know as off.
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """
            {
              "items": [
                { "key": "playback.intro_skip_mode", "value": "sometimes" },
                { "key": "playback.auto_skip_credits", "value": "yes" },
                { "key": "playback.next_up_prompt_seconds", "value": 500 }
              ],
              "revision": 7
            }
            """));

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Equal(MarkerSettings.Default with { IntroSkipMode = MarkerSettings.Never }, preferences.Markers);
    }

    [Fact]
    public async Task Read_ServerWithoutTheMarkerSettings_AsksAndOffersTheNextEpisode()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """{ "items": [], "revision": 1 }"""));

        Assert.Equal(MarkerSettings.Default, (await Create().ReadAsync(ScriptedSilo.Base, Token)).Markers);
    }

    [Fact]
    public async Task Read_TakesWhetherTheSkipPillSaysHowConfidentAndWhereItsMarkerCameFrom()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """
            {
              "items": [
                { "key": "playback.show_marker_confidence", "value": true, "source": "profile_device" },
                { "key": "playback.show_marker_source", "value": true, "source": "profile" }
              ],
              "revision": 24
            }
            """));

        var markers = (await Create().ReadAsync(ScriptedSilo.Base, Token)).Markers;

        Assert.Equal(MarkerSettings.Default with { ShowMarkerConfidence = true, ShowMarkerSource = true }, markers);
    }

    [Fact]
    public async Task Read_AServerFromBeforeTheMarkerLine_KeepsItOff_AndTheOtherMarkerSettings()
    {
        // Settings contract 24 brought the two switches; an older server refuses a batch with them (422).
        _silo.OnUrl(HttpMethod.Get, EffectivePath, (uri, _) => uri.Query.Contains("show_marker", StringComparison.Ordinal)
            ? ScriptedSilo.Problem(422, "validation_failed")()
            : ScriptedSilo.Json(HttpStatusCode.OK, """
                { "items": [ { "key": "playback.intro_skip_mode", "value": "always", "source": "profile" } ], "revision": 23 }
                """)());

        var markers = (await Create().ReadAsync(ScriptedSilo.Base, Token)).Markers;

        Assert.Equal(MarkerSettings.Default with { IntroSkipMode = MarkerSettings.Always }, markers);
        Assert.False(markers.ShowMarkerConfidence || markers.ShowMarkerSource);
    }

    [Fact]
    public async Task Read_SanitizesABrokenSubtitleStyle()
    {
        _silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Json(HttpStatusCode.OK, """
            {
              "items": [
                { "key": "playback.subtitle_appearance", "value": { "fontSize": "huge", "fontColor": "red", "textOpacity": 0, "backgroundOpacity": 140,
                  "position": "middle" } },
                { "key": "player.subtitle_sync_ms", "value": 99000 }
              ],
              "revision": 3
            }
            """));

        var preferences = await Create().ReadAsync(ScriptedSilo.Base, Token);

        Assert.Equal(SubtitleAppearance.Default with { TextOpacity = 1, BackgroundOpacity = 100 }, preferences.Subtitles);
        Assert.Equal(10_000, preferences.SubtitleDelayMs);
    }

    [Fact]
    public void Default_IsTheContractsDefaults()
    {
        Assert.Equal(new PlaybackPreferences("auto", null, 10, 30), PlaybackPreferences.Default);
    }
}
