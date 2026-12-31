namespace Granary.Core.ViewModels.Admin;

public sealed partial record DeviceSettingDefinition
{
    // Device-scoped remote keys and value domains from the Silo settings v1 manifest, revision 39.
    // Keep the same exclusions as settingsDisplay.ts. A stored value on an older client remains resettable.
    internal static readonly DeviceSettingDefinition[] All =
    [
        new("nav.primary_menu", 5, "object", "null", Nullable: true, InheritsProfile: false),
        new("playback.audio_language", 1, "language_tag", "null", Nullable: true),
        new("playback.auto_play_next", 1, "boolean", "true"),
        new("playback.auto_play_next_preview", 1, "boolean", "false"),
        new("playback.auto_skip_credits", 1, "boolean", "false"),
        new("playback.auto_skip_intro", 1, "boolean", "false"),
        new("playback.auto_skip_recap", 1, "boolean", "false"),
        new("playback.buffering_quality_mode", 23, "enum", "\"always\"", Choices: ["never", "ask", "always"]),
        new("playback.cellular_max_bitrate_kbps", 20, "integer", "10000", Nullable: true, Minimum: 100m, Maximum: 200000m, Platforms: ["ios", "android", "web"]),
        new("playback.cellular_preferred_quality", 20, "enum", "\"auto\"", Choices: ["auto", "480p", "720p", "1080p", "2160p"], Platforms: ["ios", "android", "web"]),
        new("playback.intro_skip_mode", 7, "enum", "\"ask\"", Choices: ["never", "ask", "always"]),
        new("playback.max_bitrate_kbps", 1, "integer", "null", Nullable: true, Minimum: 100m, Maximum: 200000m),
        new("playback.next_up_enabled", 33, "boolean", "true"),
        new("playback.next_up_prompt_seconds", 1, "integer", "30", Minimum: 0m, Maximum: 120m),
        new("playback.preferred_quality", 1, "enum", "\"auto\"", Choices: ["auto", "480p", "720p", "1080p", "2160p", "original"]),
        new("playback.show_forced_subtitles", 1, "boolean", "true"),
        new("playback.show_marker_confidence", 24, "boolean", "false"),
        new("playback.show_marker_source", 24, "boolean", "false"),
        new("playback.subtitle_appearance", 1, "object", "{\"fontSize\":\"large\",\"fontFamily\":\"sans-serif\",\"fontColor\":\"#ffffff\",\"backgroundColor\":\"#000000\",\"backgroundStyle\":\"box\",\"backgroundOpacity\":75,\"textOpacity\":100,\"textOutline\":false,\"textOutlineColor\":\"#000000\",\"position\":\"bottom\"}"),
        new("playback.subtitle_brightness", 32, "object", "{\"sdr\":100,\"hdr\":100,\"dolbyVision\":100}"),
        new("playback.subtitle_language", 1, "language_tag", "null", Nullable: true),
        new("playback.subtitle_mode", 1, "enum", "\"auto\"", Choices: ["auto", "always", "off"]),
        new("player.audio_sync_ms", 1, "integer", "0", Minimum: -5000m, Maximum: 5000m, Platforms: ["ios", "tvos", "macos", "android", "android_tv"], InheritsProfile: false),
        new("player.dolby_vision_enabled", 1, "boolean", "true", Platforms: ["ios", "tvos", "macos", "android", "android_tv"], InheritsProfile: false),
        new("player.dv_profile7_hdr10_fallback", 1, "boolean", "false", Platforms: ["ios", "tvos", "macos", "android", "android_tv"], InheritsProfile: false),
        new("player.hdr_enabled", 1, "boolean", "true", Platforms: ["ios", "tvos", "macos", "android", "android_tv"], InheritsProfile: false),
        new("player.match_frame_rate", 1, "boolean", "false", Platforms: ["android", "android_tv", "tvos"], InheritsProfile: false),
        new("player.orientation_mode", 1, "enum", "\"landscapeLocked\"", Choices: ["landscapeLocked", "rotateFreely"], Platforms: ["ios", "android"], InheritsProfile: false),
        new("player.playback_speed", 1, "number", "1.0", Minimum: 0.25m, Maximum: 3.0m, Platforms: ["ios", "tvos", "macos", "android", "android_tv"], InheritsProfile: false),
        new("player.seek_cache_enabled", 1, "boolean", "true", InheritsProfile: false),
        new("player.sleep_timer_default_minutes", 1, "integer", "30", Minimum: 0m, Maximum: 240m, InheritsProfile: false),
        new("player.subtitle_sync_ms", 1, "integer", "0", Minimum: -10000m, Maximum: 10000m),
        new("player.video_gravity", 1, "enum", "\"fit\"", Choices: ["fit", "fill", "stretch"], InheritsProfile: false),
        new("tv.last_channel", 39, "string", "null", Nullable: true, InheritsProfile: false),
        new("tv.live_buffer_seconds", 39, "integerChoice", "0", Choices: ["0", "5", "10"]),
        new("tv.on_screen_logos", 39, "boolean", "true"),
        new("ui.app_language", 28, "language_tag", "null", Nullable: true),
        new("ui.card_presentation", 5, "object", "{\"poster_size\":\"standard\",\"caption\":\"title_metadata\"}"),
        new("ui.high_contrast", 1, "boolean", "false", Platforms: ["web"]),
        new("ui.library_page_state", 1, "object", "null", Nullable: true, Platforms: ["web"], InheritsProfile: false),
        new("ui.remember_library_page_state", 1, "boolean", "true", Platforms: ["web"], InheritsProfile: false),
        new("ui.text_scale", 1, "enum", "\"default\"", Choices: ["default", "large", "x-large"], Platforms: ["web"]),
        new("ui.text_weight", 1, "enum", "\"default\"", Choices: ["default", "strong"], Platforms: ["web"]),
        new("ui.theme_music_enabled", 11, "boolean", "false", Platforms: ["web"]),
        new("ui.theme_music_loop", 11, "boolean", "false", Platforms: ["web"]),
        new("ui.title_art", 16, "boolean", "true"),
    ];

    internal static readonly string[] MediaLanguages = ["ar", "bn", "bg", "zh", "zh-Hans", "zh-Hant", "hr", "cs", "da", "nl", "en", "en-US", "en-GB", "fi", "fr", "fr-CA", "de", "el", "he", "hi", "hu", "id", "it", "ja", "ko", "ms", "no", "fa", "pl", "pt", "pt-BR", "pt-PT", "ro", "ru", "sk", "sl", "es", "es-419", "es-ES", "sv", "ta", "te", "th", "tr", "uk", "vi"];

    internal static readonly string[] SubtitleLanguages = ["ar", "bn", "bg", "zh", "zh-Hans", "zh-Hant", "hr", "cs", "da", "nl", "en", "en-US", "en-GB", "fi", "fr", "fr-CA", "de", "el", "he", "hi", "hu", "id", "it", "ja", "ko", "ms", "no", "fa", "pl", "pt", "pt-BR", "pt-PT", "ro", "ru", "sk", "sl", "es", "es-419", "es-ES", "sv", "ta", "te", "th", "tr", "uk", "vi"];

    internal static readonly string[] AppLanguages = ["en", "es", "de", "fr", "pt-BR", "ja", "zh-Hans", "ar"];
}
