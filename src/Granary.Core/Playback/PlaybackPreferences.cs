using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Settings;
using Granary.Core.ViewModels;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Playback;

/// <summary>The profile's playback settings (docs/api-contract.md, 6.6), with the contract's defaults.</summary>
/// <param name="Quality">The start and replan <c>quality_preference</c>, lower-case: <c>auto</c> or a rung such as <c>1080p</c>.</param>
/// <param name="MaxBitrateKbps">The start's <c>bandwidth_cap_kbps</c>; null for no cap.</param>
/// <param name="SkipBackSeconds">The back skip of the buttons and the Left key.</param>
/// <param name="SkipForwardSeconds">The forward skip of the buttons and the Right key.</param>
public sealed record PlaybackPreferences(string Quality, int? MaxBitrateKbps, double SkipBackSeconds, double SkipForwardSeconds)
{
    public static PlaybackPreferences Default { get; } = new("auto", null, 10, 30);

    /// <summary>How text subtitles look (<c>playback.subtitle_appearance</c>).</summary>
    public SubtitleAppearance Subtitles { get; init; } = SubtitleAppearance.Default;

    /// <summary>The look is this device's own value, which outranks the profile's until it is cleared.</summary>
    public bool SubtitlesOnDevice { get; init; }

    /// <summary>
    /// How bright subtitles draw for each dynamic range (<c>playback.subtitle_brightness</c>); null when the server has no
    /// such setting, and then nothing is dimmed and the player offers no brightness.
    /// </summary>
    public SubtitleBrightness? SubtitleBrightness { get; init; }

    /// <summary>The brightness is this device's own value: a change is saved there, as the web saves it.</summary>
    public bool SubtitleBrightnessOnDevice { get; init; }

    /// <summary>Subtitles this much later, negative earlier (<c>player.subtitle_sync_ms</c>), within ±10 s.</summary>
    public int SubtitleDelayMs { get; init; }

    /// <summary>The delay is this device's own value, which outranks the profile's until it is cleared.</summary>
    public bool SubtitleDelayOnDevice { get; init; }

    /// <summary>What the player does with intros, recaps and credits, and when it offers the next episode.</summary>
    public MarkerSettings Markers { get; init; } = MarkerSettings.Default;

    /// <summary>This device's playback speed (<c>player.playback_speed</c>).</summary>
    public double Speed { get; init; } = 1;

    /// <summary>
    /// This device's audio delay in milliseconds, positive for later sound (<see cref="AudioDelay"/>), within ±5 s; null
    /// when it could not be read.
    /// </summary>
    public int? AudioDelayMs { get; init; }

    /// <summary>The server does not know the audio delay (it refused the key): the player offers none.</summary>
    public bool AudioDelayRefused { get; init; }

    /// <summary>The contract's default for <see cref="SleepTimerMinutes"/>.</summary>
    public const int DefaultSleepTimerMinutes = 30;

    /// <summary>
    /// The duration the sleep timer starts on, in minutes; 0 for none (<c>player.sleep_timer_default_minutes</c>, this
    /// device's).
    /// </summary>
    public int SleepTimerMinutes { get; init; } = DefaultSleepTimerMinutes;
}

/// <summary>
/// Reads <see cref="PlaybackPreferences"/>; playback starts with the defaults when the server cannot say. Every answer is
/// kept on this PC for the profile (<see cref="KeptPlaybackSettings"/>), and <see cref="ReadOrKeptAsync"/> falls back on
/// what was kept, for a download played without the server.
/// </summary>
public sealed class PlaybackPreferencesReader(SettingsApi settings, ILogger<PlaybackPreferencesReader> logger, KeptPlaybackSettings? kept = null,
    TimeProvider? time = null)
{
    /// <summary>How long a start waits for the sleep timer's duration once it has everything else: only the timer's menu opens on it.</summary>
    public static readonly TimeSpan SleepTimerGrace = TimeSpan.FromMilliseconds(150);

    internal static readonly string[] Keys =
    [
        "playback.preferred_quality",
        "playback.max_bitrate_kbps",
        "player.video_skip_back_seconds",
        "player.video_skip_forward_seconds",
        "player.playback_speed",
    ];

    /// <summary>The setting's range (settings contract): the apps and the server keep to it.</summary>
    public const double MinSpeed = 0.25;

    public const double MaxSpeed = 3;

    // Read on their own: a server that does not know one of them refuses its whole batch, which must not cost the
    // quality and skip settings.
    internal static readonly string[] SubtitleKeys = ["playback.subtitle_appearance", "player.subtitle_sync_ms"];

    // The subtitle brightness (settings contract 32) the same way: a server from before it has none, and dims nothing.
    internal static readonly string[] BrightnessKeys = ["playback.subtitle_brightness"];

    // The same for the marker settings (docs/api-contract.md, 11.2); they need the device header, which every call sends.
    internal static readonly string[] MarkerKeys =
    [
        "playback.intro_skip_mode",
        "playback.auto_skip_credits",
        "playback.auto_skip_recap",
        "playback.auto_play_next",
        "playback.next_up_prompt_seconds",
    ];

    // Whether the next episode is offered at all (settings contract 33), asked on its own: a server from before it refuses a
    // batch with it, and the marker settings must not go with it.
    internal static readonly string[] NextUpKeys = ["playback.next_up_enabled"];

    // Whether it is offered as the credits start, the same way: a server that refuses it offers it at the time alone.
    internal static readonly string[] NextUpAtCreditsKeys = ["playback.auto_play_next_preview"];

    // The skip pill's line (settings contract 24), the same way: an older server leaves it off.
    internal static readonly string[] ProvenanceKeys = ["playback.show_marker_confidence", "playback.show_marker_source"];

    // The same for the sleep timer's duration.
    internal static readonly string[] SleepTimerKeys = ["player.sleep_timer_default_minutes"];

    // And for the audio delay, which a server that refuses it does not have: the player then offers none.
    internal static readonly string[] AudioDelayKeys = [AudioDelay.Key];

    /// <summary>The longest sleep timer duration the contract allows, in minutes.</summary>
    public const int MaxSleepTimerMinutes = 240;


    /// <summary>The web player's limit for the subtitle delay.</summary>
    public const int MaxSubtitleDelayMs = 10_000;

    // The start accepts 100 to 1,000,000 kbps; a skip beyond ten minutes is no skip.
    private const int MinBitrateKbps = 100;
    private const int MaxBitrateKbps = 1_000_000;
    private const double MaxSkipSeconds = 600;

    public Task<PlaybackPreferences> ReadAsync(Uri server, CancellationToken cancellationToken) => ReadAsync(server, orKept: false, cancellationToken);

    /// <summary>
    /// As <see cref="ReadAsync(Uri, CancellationToken)"/>, for a play that goes on without the server: a batch the server
    /// could not be asked for (no connection, no answer before <paramref name="cancellationToken"/> ended, a server or proxy
    /// that fails) is the one last kept on this PC for the acting profile. A batch the server refuses (a key it does not
    /// know) is its answer, as ever, and one never kept is the defaults.
    /// </summary>
    public Task<PlaybackPreferences> ReadOrKeptAsync(Uri server, CancellationToken cancellationToken) => ReadAsync(server, orKept: true, cancellationToken);

    private async Task<PlaybackPreferences> ReadAsync(Uri server, bool orKept, CancellationToken cancellationToken)
    {
        string? owner = kept?.Owner();
        var subtitles = ReadBatchAsync(server, SubtitleKeys, "Subtitle", orKept, cancellationToken);
        var brightness = ReadBatchAsync(server, BrightnessKeys, "Subtitle brightness", orKept, cancellationToken);
        var markers = ReadBatchAsync(server, MarkerKeys, "Marker", orKept, cancellationToken);
        var nextUp = ReadBatchAsync(server, NextUpKeys, "Next Up", orKept, cancellationToken);
        var nextUpAtCredits = ReadBatchAsync(server, NextUpAtCreditsKeys, "Next Up at the credits", orKept, cancellationToken);
        var provenance = ReadBatchAsync(server, ProvenanceKeys, "Marker provenance", orKept, cancellationToken);
        var sleepTimer = ReadBatchAsync(server, SleepTimerKeys, "Sleep timer", orKept, cancellationToken);
        var audioDelay = ReadAudioDelayAsync(server, orKept, cancellationToken);
        var preferences = await ReadMainAsync(server, orKept, cancellationToken).ConfigureAwait(false);
        if (await subtitles.ConfigureAwait(false) is { } subtitleValues)
        {
            int delay = Number(subtitleValues.Find(SubtitleKeys[1])) is { } ms ? (int)Math.Clamp(Math.Round(ms), -MaxSubtitleDelayMs, MaxSubtitleDelayMs) : 0;
            preferences = preferences with
            {
                Subtitles = SubtitleAppearance.From(subtitleValues.Find(SubtitleKeys[0])),
                SubtitlesOnDevice = subtitleValues.Items.FirstOrDefault(i => i.Key == SubtitleKeys[0])?.Source == "profile_device",
                SubtitleDelayMs = delay,
                SubtitleDelayOnDevice = subtitleValues.Items.FirstOrDefault(i => i.Key == SubtitleKeys[1])?.Source == "profile_device",
            };
        }
        if (await brightness.ConfigureAwait(false) is { } brightnessValues
            && brightnessValues.Items.FirstOrDefault(i => i.Key == BrightnessKeys[0]) is { } stored)
        {
            preferences = preferences with
            {
                SubtitleBrightness = SubtitleBrightness.From(stored.Value),
                SubtitleBrightnessOnDevice = stored.Source == "profile_device",
            };
        }
        if (await markers.ConfigureAwait(false) is { } markerValues)
        {
            preferences = preferences with { Markers = Markers(markerValues) };
        }
        if (await nextUp.ConfigureAwait(false) is { } nextUpValues && Bool(nextUpValues.Find(NextUpKeys[0])) is { } nextUpEnabled)
        {
            preferences = preferences with { Markers = preferences.Markers with { NextUpEnabled = nextUpEnabled } };
        }
        if (await nextUpAtCredits.ConfigureAwait(false) is { } atCreditsValues && Bool(atCreditsValues.Find(NextUpAtCreditsKeys[0])) is { } atCredits)
        {
            preferences = preferences with { Markers = preferences.Markers with { NextUpAtCredits = atCredits } };
        }
        if (await provenance.ConfigureAwait(false) is { } provenanceValues)
        {
            // Both are off unless the profile turned them on, as on the web.
            preferences = preferences with
            {
                Markers = preferences.Markers with
                {
                    ShowMarkerConfidence = Bool(provenanceValues.Find(ProvenanceKeys[0])) ?? false,
                    ShowMarkerSource = Bool(provenanceValues.Find(ProvenanceKeys[1])) ?? false,
                },
            };
        }
        var (delayMs, delayRefused) = await audioDelay.ConfigureAwait(false);
        if (await SoonOrKeptAsync(sleepTimer, owner, SleepTimerKeys, SleepTimerGrace).ConfigureAwait(false) is { } sleepValues
            && Number(sleepValues.Find(SleepTimerKeys[0])) is { } minutes && minutes is >= 0 and <= MaxSleepTimerMinutes)
        {
            preferences = preferences with { SleepTimerMinutes = (int)Math.Round(minutes) };
        }
        return preferences with { AudioDelayMs = delayMs, AudioDelayRefused = delayRefused };
    }

    // A batch the start does not wait for longer than this: the one last kept on this PC then, or the defaults. The server's
    // answer is kept as it comes, for the next play. The read ends with its own cancellation, which ReadOrKeptAsync answers.
    private async Task<EffectiveSettings?> SoonOrKeptAsync(Task<EffectiveSettings?> read, string? owner, string[] keys, TimeSpan within)
    {
        try
        {
            return await read.WaitAsync(within, time ?? TimeProvider.System).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return owner is null ? null : kept!.Find(owner, keys);
        }
    }

    // One batch as the server answers it, kept for the acting profile; with orKept, the one last kept when the server
    // could not be asked. The profile is read before the request: an answer that came for another one is not kept as its.
    private async Task<EffectiveSettings> GetAsync(Uri server, string[] keys, bool orKept, CancellationToken cancellationToken)
    {
        string? owner = kept?.Owner();
        try
        {
            var values = await settings.GetEffectiveAsync(server, keys, cancellationToken).ConfigureAwait(false);
            if (owner is not null && kept!.Owner() == owner)
            {
                kept.Keep(owner, keys, values);
            }
            return values;
        }
        catch (Exception ex) when (orKept && owner is not null && IsUnreachable(ex) && kept!.Find(owner, keys) is { } last)
        {
            logger.LogInformation("Settings could not be read from the server ({Failure}); the ones last read on this PC are used", ApiFailureText.Describe(ex));
            return last;
        }
    }

    // The server was not asked, or could not answer: nothing it says about the keys.
    private static bool IsUnreachable(Exception ex) => ex is HttpRequestException or OperationCanceledException or SiloApiException { Status: >= 500 };

    private async Task<(int? Milliseconds, bool Refused)> ReadAudioDelayAsync(Uri server, bool orKept, CancellationToken cancellationToken)
    {
        try
        {
            var values = await GetAsync(server, AudioDelayKeys, orKept, cancellationToken).ConfigureAwait(false);
            return (AudioDelay.FromSetting(values.Find(AudioDelay.Key)), false);
        }
        catch (SiloApiException ex) when (ex.Status == 422)
        {
            logger.LogInformation("The server does not know the audio delay; the player offers none");
            return (null, true);
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            logger.LogInformation("The audio delay is not available ({Failure}); the player keeps the one it knows", ApiFailureText.Describe(ex));
            return (null, false);
        }
    }

    private async Task<EffectiveSettings?> ReadBatchAsync(Uri server, string[] keys, string name, bool orKept, CancellationToken cancellationToken)
    {
        try
        {
            return await GetAsync(server, keys, orKept, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            logger.LogInformation("{Batch} settings are not available ({Failure}); using the defaults", name, ApiFailureText.Describe(ex));
            return null;
        }
    }

    // A mode the client does not know neither prompts nor skips, as on Silo's web player; a missing one is the default.
    private static MarkerSettings Markers(EffectiveSettings values)
    {
        var defaults = MarkerSettings.Default;
        string mode = Text(values.Find(MarkerKeys[0]))?.ToLowerInvariant() switch
        {
            null => defaults.IntroSkipMode,
            MarkerSettings.Never => MarkerSettings.Never,
            MarkerSettings.Ask => MarkerSettings.Ask,
            MarkerSettings.Always => MarkerSettings.Always,
            _ => MarkerSettings.Never,
        };
        return new MarkerSettings(
            mode,
            Bool(values.Find(MarkerKeys[1])) ?? defaults.AutoSkipCredits,
            Bool(values.Find(MarkerKeys[2])) ?? defaults.AutoSkipRecap,
            Bool(values.Find(MarkerKeys[3])) ?? defaults.AutoPlayNext,
            MarkerSettings.PromptSeconds(Number(values.Find(MarkerKeys[4]))));
    }

    private async Task<PlaybackPreferences> ReadMainAsync(Uri server, bool orKept, CancellationToken cancellationToken)
    {
        EffectiveSettings values;
        try
        {
            values = await GetAsync(server, Keys, orKept, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            // An older server refuses a key it does not know (422): it has none of these settings then.
            logger.LogInformation("Playback settings are not available ({Failure}); using the defaults", ApiFailureText.Describe(ex));
            return PlaybackPreferences.Default;
        }
        var defaults = PlaybackPreferences.Default;
        return new PlaybackPreferences(
            Text(values.Find(Keys[0]))?.ToLowerInvariant() ?? defaults.Quality,
            Number(values.Find(Keys[1])) is { } bitrate && bitrate is >= MinBitrateKbps and <= MaxBitrateKbps ? (int)bitrate : defaults.MaxBitrateKbps,
            Number(values.Find(Keys[2])) is { } back && back is > 0 and <= MaxSkipSeconds ? back : defaults.SkipBackSeconds,
            Number(values.Find(Keys[3])) is { } forward && forward is > 0 and <= MaxSkipSeconds ? forward : defaults.SkipForwardSeconds)
        {
            Speed = Number(values.Find(Keys[4])) is { } speed && speed is >= MinSpeed and <= MaxSpeed ? speed : defaults.Speed,
        };
    }

    private static string? Text(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.String } text && text.GetString() is { Length: > 0 } s ? s.Trim() : null;

    private static bool? Bool(JsonElement? value) => value?.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    private static double? Number(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Number } number && number.TryGetDouble(out double d) && double.IsFinite(d) ? d : null;
}
