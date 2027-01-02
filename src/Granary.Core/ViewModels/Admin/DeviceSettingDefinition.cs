using System.Globalization;
using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>Offer controls only for keys supported by the target server and platform.</summary>
public sealed partial record DeviceSettingDefinition(string Key, int Revision, string Type, string DefaultJson,
    bool Nullable = false, decimal? Minimum = null, decimal? Maximum = null, string[]? Choices = null,
    string[]? Platforms = null, bool InheritsProfile = true)
{
    public static DeviceSettingDefinition? Find(string key) => All.FirstOrDefault(d => d.Key == key);
    public string Label => Key switch
    {
        "tv.live_buffer_seconds" => AppText.Get("granary.admin.devices.tvBuffer"),
        "tv.on_screen_logos" => AppText.Get("granary.admin.devices.tvLogos"),
        "tv.last_channel" => AppText.Get("granary.admin.devices.tvLast"),
        _ => AppText.Get($"settingsManifest.{Key}.label"),
    };

    public string Description => Key.StartsWith("tv.", StringComparison.Ordinal) ? "" : AppText.Get($"settingsManifest.{Key}.description");

    public IReadOnlyList<string> Options => Key switch
    {
        "ui.app_language" => AppLanguage.Enabled,
        "playback.audio_language" => MediaLanguages,
        "playback.subtitle_language" => SubtitleLanguages,
        _ => Choices ?? [],
    };

    public string OptionName(string option) => Type switch
    {
        "enum" => AppText.Get($"settingsManifest.{Key}.option.{option.Replace('-', '_')}"),
        "integerChoice" => option + " s",
        "language_tag" when Key == "ui.app_language" => AppLanguage.Endonym(option) ?? NativeName(option),
        "language_tag" => NativeName(option),
        _ => option,
    };

    private static string NativeName(string option)
    {
        try
        {
            return CultureInfo.GetCultureInfo(option).NativeName;
        }
        catch (CultureNotFoundException)
        {
            return option;
        }
    }

    internal static string? ManifestPlatform(string? platform)
    {
        string p = platform?.ToLowerInvariant() ?? "";
        if (p.Contains("web", StringComparison.Ordinal) || p.Contains("browser", StringComparison.Ordinal))
        {
            return "web";
        }
        if (p.Contains("android-tv", StringComparison.Ordinal) || p.Contains("android_tv", StringComparison.Ordinal)
            || p.Contains("android tv", StringComparison.Ordinal) || p.Contains("androidtv", StringComparison.Ordinal))
        {
            return "android_tv";
        }
        if (p.Contains("tvos", StringComparison.Ordinal) || p.Contains("apple tv", StringComparison.Ordinal))
        {
            return "tvos";
        }
        if (p.Contains("ios", StringComparison.Ordinal) || p.Contains("iphone", StringComparison.Ordinal)
            || p.Contains("ipad", StringComparison.Ordinal))
        {
            return "ios";
        }
        if (p.Contains("macos", StringComparison.Ordinal) || p.Contains("mac os", StringComparison.Ordinal))
        {
            return "macos";
        }
        return p.Contains("android", StringComparison.Ordinal) ? "android" : null;
    }

    public bool TryValue(string input, out JsonElement value)
    {
        value = default;
        if (Nullable && (input == "null" || string.IsNullOrWhiteSpace(input)))
        {
            value = JsonElement.Parse("null");
            return true;
        }
        switch (Type)
        {
            case "enum" when Choices?.Contains(input, StringComparer.Ordinal) == true:
            case "language_tag" when Options.Contains(input, StringComparer.Ordinal):
            case "string" when input.Length is >= 1 and <= 64:
                value = JsonSerializer.SerializeToElement(input, DeviceAdminJsonContext.Default.String);
                return true;
            case "boolean" when input is "true" or "false":
            case "integerChoice" when Choices?.Contains(input, StringComparer.Ordinal) == true:
                value = JsonElement.Parse(input);
                return true;
            case "integer":
            case "number":
                if (!decimal.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number) ||
                    (Type == "integer" && decimal.Truncate(number) != number) || number < Minimum || number > Maximum)
                {
                    return false;
                }
                value = JsonElement.Parse((Type == "integer" ? decimal.Truncate(number) : number).ToString(CultureInfo.InvariantCulture));
                return true;
            case "object":
                try
                {
                    value = JsonElement.Parse(input);
                    return value.ValueKind == JsonValueKind.Object;
                }
                catch (JsonException)
                {
                    return false;
                }
            default:
                return false;
        }
    }
}

public sealed record DeviceSettingRow(string Key, string ProfileId, DeviceSettingDefinition? Definition, bool Overridden,
    bool FromProfile, JsonElement Value, string Source, string Warning)
{
    public string Title => Definition?.Label ?? Key;
    public string Raw => Value.ValueKind == JsonValueKind.String ? Value.GetString() ?? "" : Value.GetRawText();

    internal static IReadOnlyList<DeviceSettingRow> For(DeviceRegistration device, DeviceProfileEntry profile, int revision,
        IReadOnlyList<StoredDeviceValue> stored, DateTimeOffset now)
    {
        string? platform = DeviceSettingDefinition.ManifestPlatform(device.DevicePlatform);
        var own = stored.Where(s => s.ProfileId == profile.ProfileId).ToArray();
        var overrides = own.Where(s => s.Scope == "profile_device" && s.DeviceId == device.DeviceId)
            .DistinctBy(s => s.Key).ToDictionary(s => s.Key, StringComparer.Ordinal);
        bool Supported(DeviceSettingDefinition definition) => definition.Revision <= revision &&
            (definition.Platforms is null || (platform is not null && definition.Platforms.Contains(platform, StringComparer.Ordinal)));

        var keys = DeviceSettingDefinition.All.Where(Supported).Select(d => d.Key).Concat(overrides.Keys).Distinct(StringComparer.Ordinal);
        return keys.Select(key =>
        {
            var definition = DeviceSettingDefinition.Find(key);
            // Keep stored values visible for removal, even when an older or unknown client cannot edit them.
            if (definition is not null && !Supported(definition))
            {
                definition = null;
            }
            bool overridden = overrides.TryGetValue(key, out var row);
            bool inherited = !overridden && definition?.InheritsProfile == true;
            if (inherited)
            {
                row = own.FirstOrDefault(s => s.Key == key && s.Scope == "profile");
            }
            var value = row?.Value ?? JsonElement.Parse(definition?.DefaultJson ?? "null");
            bool fromProfile = inherited && row is not null;
            string source = overridden ? AppText.Get("web.admin.common.deviceOverrides.override.setLabel") : fromProfile
                ? AppText.Get("web.admin.common.deviceOverrides.source.profile", "name", profile.ProfileName)
                : AppText.Get("web.admin.common.deviceOverrides.source.appDefault");
            return new DeviceSettingRow(key, profile.ProfileId, definition, overridden, fromProfile, value, source,
                overridden ? WarningFor(key, definition, value) : "");
        }).ToArray();

        string WarningFor(string key, DeviceSettingDefinition? definition, JsonElement value)
        {
            bool Is(string k, JsonValueKind kind) => overrides.TryGetValue(k, out var setting) && setting.Value.ValueKind == kind;
            if (key is "player.hdr_enabled" or "player.dv_profile7_hdr10_fallback" &&
                Is("player.hdr_enabled", JsonValueKind.False) && Is("player.dv_profile7_hdr10_fallback", JsonValueKind.True))
            {
                return AppText.Get(key == "player.hdr_enabled" ? "web.admin.common.deviceOverrides.conflict.hdrWithDvFallback"
                    : "web.admin.common.deviceOverrides.conflict.dvFallbackWithoutHdr");
            }
            if (key == "playback.auto_skip_credits" && Is(key, JsonValueKind.True) && Is("playback.auto_play_next", JsonValueKind.False))
            {
                return AppText.Get("web.admin.common.deviceOverrides.conflict.skipCreditsWithoutAutoPlay");
            }
            if (definition is { Minimum: { } min, Maximum: { } max } && value.ValueKind == JsonValueKind.Number &&
                value.TryGetDecimal(out decimal number) && number >= min && number <= max &&
                decimal.TryParse(definition.DefaultJson, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal baseline) &&
                Math.Abs(number - baseline) >= (max - min) * 0.4m)
            {
                return AppText.Get("web.admin.common.deviceOverrides.anomaly.extreme",
                    ("value", AppText.Number(number)), ("default_value", AppText.Number(baseline)));
            }
            if (device.LastUpdated is { } updated && (now - updated).TotalDays > 30)
            {
                int days = (now - updated).Days;
                return AppText.Get("web.admin.common.deviceOverrides.anomaly.stale", ("count", days), ("count_text", AppText.Number(days)));
            }
            return "";
        }
    }
}
