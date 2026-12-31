using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>Safe for the table and the detail sheet. Only the detail response has a manifest.</summary>
public sealed record DiagnosticRow(DiagnosticReport Report)
{
    public string Id => Report.Id;
    public string ShortId => string.IsNullOrEmpty(Report.ShortId) ? Id : Report.ShortId;
    public string Label => AppText.Get("web.admin.diagnostics.row.openLabel", "id", ShortId);
    public string User => AppText.Get("web.admin.diagnostics.userRef", "id", Report.UserId);
    public string Profile => Report.ProfileId ?? "";
    public string Captured => Date(Report.CapturedAt);
    public string Received => Date(Report.ReceivedAt);
    public string Platform => PlatformName(Report.Platform);
    public string App => string.IsNullOrEmpty(Report.AppBuild) ? Report.AppVersion :
        AppText.Get("web.admin.diagnostics.detail.appVersionWithBuild", ("version", Report.AppVersion), ("build", Report.AppBuild));
    public string Version => string.IsNullOrEmpty(Report.AppBuild)
        ? AppText.Get("web.admin.diagnostics.row.version", "version", Report.AppVersion)
        : AppText.Get("web.admin.diagnostics.row.versionWithBuild", ("version", Report.AppVersion), ("build", Report.AppBuild));
    public string Summary => string.IsNullOrWhiteSpace(Report.CrashSummary) ? AdminText.None : Report.CrashSummary;
    public bool HasSummary => Summary != AdminText.None;
    public bool Ready => Report.State == "ready";
    public string State => Report.State is "ready" or "receiving" or "failed"
        ? AppText.Get("web.admin.diagnostics.state." + Report.State) : Report.State ?? AdminText.None;
    public string Kind => TypeName(Report.ReportType, filter: false);
    public string Bundle => Size(Report.BlobBytes);
    public string Original => Size(Report.UncompressedBytes);
    public string Caption => AppText.Get("web.admin.diagnostics.sheet.description", ("type", Kind), ("received", Received));
    public string Device => string.Join(" ", new[] { Field("device_summary", "manufacturer"), Field("device_summary", "model") }
        .Where(value => !string.IsNullOrWhiteSpace(value)));
    public string OperatingSystem => Field("device_summary", "os") ?? Field("report", "os_version") ?? AdminText.None;
    public string FormFactor => Field("device_summary", "form_factor") ?? AdminText.None;
    public IReadOnlyList<string> PlaybackSessions => Report.PlaybackSessionIds ?? [];
    public string Manifest => Report.Manifest.ValueKind is JsonValueKind.Object
        ? JsonSerializer.Serialize(Report.Manifest, ManifestJsonContext.Default.JsonElement) : AdminText.None;

    public static string[] Platforms => ["", "android", "android-tv", "ios", "tvos", "roku"];
    public static string[] Types => ["", "crash", "anr", "native_crash", "hang", "abnormal_exit", "manual"];

    public static string PlatformName(string code) => code switch
    {
        "" => AppText.Get("web.admin.diagnostics.filters.allPlatforms"),
        "android" => "Android",
        "android-tv" => "Android TV",
        "ios" => "iOS",
        "tvos" => "tvOS",
        "roku" => "Roku",
        _ => code ?? AdminText.None,
    };

    public static string TypeName(string code, bool filter)
    {
        if (string.IsNullOrEmpty(code))
        {
            return filter ? AppText.Get("web.admin.diagnostics.filters.allTypes") : AdminText.None;
        }
        string key = code switch { "native_crash" => "nativeCrash", "abnormal_exit" => "abnormalExit", _ => code };
        return Types.Contains(code) ? AppText.Get((filter ? "web.admin.diagnostics.filters.type." : "web.admin.diagnostics.reportType.") + key) : code;
    }

    public static string Date(DateTimeOffset? instant) => instant is { } at ? DateText.DateTime(at.LocalDateTime) : AdminText.None;

    private string? Field(string section, string key) =>
        Report.Manifest.ValueKind == JsonValueKind.Object && Report.Manifest.TryGetProperty(section, out var part)
        && part.ValueKind == JsonValueKind.Object && part.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static string Size(long? bytes) => bytes is { } count
        ? MediaText.FileSize(count, iecUnits: true, fallback: AdminText.None) : AdminText.None;
}

[System.Text.Json.Serialization.JsonSourceGenerationOptions(WriteIndented = true)]
[System.Text.Json.Serialization.JsonSerializable(typeof(JsonElement))]
internal sealed partial class ManifestJsonContext : System.Text.Json.Serialization.JsonSerializerContext;
