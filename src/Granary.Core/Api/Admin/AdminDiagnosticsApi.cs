using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

public sealed record DiagnosticReport(string Id, string ShortId, string UserId, string? ProfileId, string Platform, string State,
    string ReportType, string AppVersion, string? AppBuild, DateTimeOffset? ReceivedAt, DateTimeOffset? CapturedAt, string? CrashSummary,
    long? BlobBytes, long? UncompressedBytes, string? BlobSha256, IReadOnlyList<string>? PlaybackSessionIds, JsonElement Manifest);

public sealed record DiagnosticFilter(string? UserId = null, string? Platform = null, string? ReportType = null,
    DateTimeOffset? From = null, DateTimeOffset? To = null, string? ShortId = null);

internal sealed record DiagnosticReports(IReadOnlyList<DiagnosticReport> Items, PageInfo? Page);
internal sealed record DiagnosticStatus(string Status, int RetentionDays);
internal sealed record UploadSetting(string Value);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(DiagnosticReport))]
[JsonSerializable(typeof(DiagnosticReports))]
[JsonSerializable(typeof(DiagnosticStatus))]
[JsonSerializable(typeof(UploadSetting))]
internal sealed partial class DiagnosticsJsonContext : JsonSerializerContext;

/// <summary>The web's queries/admin/diagnostics.ts. Client upload availability is independent of access to past reports.</summary>
public sealed class AdminDiagnosticsApi(SiloHttp http)
{
    private const string Root = "api/v2/admin/diagnostics/reports";
    private const string Settings = "api/v2/admin/settings/";
    private const string SettingKey = "diagnostics.uploads_enabled";
    private const long MaximumBytes = 64L * 1024 * 1024;

    private static string Path(string id) => Root + "/" + SiloHttp.PathSegment(id, nameof(id));

    internal Task<DiagnosticStatus> StatusAsync(AdminActor actor, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, "api/v2/diagnostics/capabilities", actor.AccountId, actor.ProfileId,
            DiagnosticsJsonContext.Default.DiagnosticStatus, token);

    // Keep only the version for the displayed value. Never hold other server settings in this page's state.
    internal async Task<string?> VersionAsync(AdminActor actor, bool enabled, CancellationToken token)
    {
        var settings = await http.GetVersionedAsAccountProfileAsync(actor.Server, Settings + "effective", actor.AccountId,
            actor.ProfileId, AdminJsonContext.Default.JsonObject, token).ConfigureAwait(false);
        if (settings.Version == "*" || settings.Version.StartsWith("W/", StringComparison.OrdinalIgnoreCase) ||
            settings.Value[SettingKey] is not System.Text.Json.Nodes.JsonValue value || !value.TryGetValue<string>(out var text) ||
            !bool.TryParse(text, out bool stored) || stored != enabled)
        {
            return null;
        }
        return settings.Version;
    }

    internal Task<UploadSetting> SetAsync(AdminActor actor, bool enabled, string version, CancellationToken token) =>
        http.SendOnceAsAccountProfileAsync(HttpMethod.Put, actor.Server, Settings + SettingKey, actor.AccountId, actor.ProfileId,
            DiagnosticsJsonContext.Default.UploadSetting, token, JsonContent.Create(new UploadSetting(enabled ? "true" : "false"),
                DiagnosticsJsonContext.Default.UploadSetting), version);

    internal Task<DiagnosticReports> ListAsync(AdminActor actor, DiagnosticFilter filter, string? cursor, CancellationToken token)
    {
        var query = new QueryBuilder().Add("limit", 25).Add("cursor", cursor).Add("user_id", filter.UserId?.Trim())
            .Add("platform", filter.Platform).Add("report_type", filter.ReportType).Add("from", Stamp(filter.From))
            .Add("to", Stamp(filter.To)).Add("short_id", filter.ShortId?.Trim());
        return http.GetAsAccountProfileAsync(actor.Server, Root + query, actor.AccountId, actor.ProfileId,
            DiagnosticsJsonContext.Default.DiagnosticReports, token);

        static string? Stamp(DateTimeOffset? instant) => instant?.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
    }

    internal Task<DiagnosticReport> DetailAsync(AdminActor actor, string id, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, Path(id), actor.AccountId, actor.ProfileId, DiagnosticsJsonContext.Default.DiagnosticReport, token);

    internal Task DeleteAsync(AdminActor actor, string id, CancellationToken token) =>
        http.DeleteOnceAsAccountProfileAsync(actor.Server, Path(id), actor.AccountId, actor.ProfileId, token);

    /// <summary>Fetch the server's proxy stream. Never open a URL from the manifest or unpack a client archive.</summary>
    internal async Task<byte[]> BundleAsync(AdminActor actor, DiagnosticReport report, CancellationToken token)
    {
        using var response = await http.OpenAsAccountProfileAsync(actor.Server, Path(report.Id) + "/download", actor.AccountId,
            actor.ProfileId, null, null, token).ConfigureAwait(false);
        await SiloHttp.EnsureSuccessAsync(response, token).ConfigureAwait(false);
        var headers = response.Content.Headers;
        if (response.StatusCode != System.Net.HttpStatusCode.OK ||
            !string.Equals(headers.ContentType?.MediaType, "application/gzip", StringComparison.OrdinalIgnoreCase)
            || headers.ContentLength > MaximumBytes || report.BlobBytes > MaximumBytes)
        {
            throw new IOException();
        }
        // ResponseHeadersRead stops HttpClient's deadline at the headers. Bound the transfer itself too.
        using var transfer = CancellationTokenSource.CreateLinkedTokenSource(token);
        transfer.CancelAfter(TimeSpan.FromMinutes(2));
        await response.Content.LoadIntoBufferAsync(MaximumBytes, transfer.Token).ConfigureAwait(false);
        var bytes = await response.Content.ReadAsByteArrayAsync(transfer.Token).ConfigureAwait(false);
        if (bytes is not [0x1f, 0x8b, 0x08, ..] || (report.BlobBytes is { } expected && bytes.Length != expected)
            || (!string.IsNullOrEmpty(report.BlobSha256) &&
                !Convert.ToHexString(SHA256.HashData(bytes)).Equals(report.BlobSha256, StringComparison.OrdinalIgnoreCase)))
        {
            throw new IOException();
        }
        return bytes;
    }
}
