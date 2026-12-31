using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

public sealed record DownloadQuery(string Tab, string? Search = null, string? Location = null, string? Kind = null,
    string? Format = null, string? Sort = null, bool Stale = false, int Days = 30);

/// <summary>Administrative server storage and offline device copies. Never touches Granary's local download queue.</summary>
public sealed class AdminDownloadsApi(SiloHttp http)
{
    private const string Root = "api/v2/admin/downloads/";
    private const string Nodes = "api/v2/admin/nodes";
    private static AdminDownloadsJsonContext Json => AdminDownloadsJsonContext.Default;

    private Task<T> ReadAsync<T>(AdminActor actor, string path, JsonTypeInfo<T> type, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, path, actor.AccountId, actor.ProfileId, type, token);

    private Task<T> PostAsync<T>(AdminActor actor, string path, JsonTypeInfo<T> type, CancellationToken token, HttpContent? body = null) =>
        http.SendOnceAsAccountProfileAsync(HttpMethod.Post, actor.Server, Root + path, actor.AccountId, actor.ProfileId, type, token, body);

    private static QueryBuilder Page(string? cursor) => new QueryBuilder().Add("limit", 50).Add("cursor", cursor);

    internal Task<DownloadStorage> StorageAsync(AdminActor actor, CancellationToken token) =>
        ReadAsync(actor, Root + "storage", Json.DownloadStorage, token);

    internal Task<AdminDownloadPreparationList> JobsAsync(AdminActor actor, CancellationToken token) =>
        ReadAsync(actor, Root + "preparations?limit=200", AdminJsonContext.Default.AdminDownloadPreparationList, token);

    internal Task<DownloadPage<PreparedFile>> FilesAsync(AdminActor actor, DownloadQuery q, string? cursor, CancellationToken token) =>
        ReadAsync(actor, Root + "storage/files" + Page(cursor).Add("location", q.Location).Add("state", q.Kind)
            .Add("format", q.Format).Add("q", q.Search?.Trim()).Add("sort", q.Sort), Json.Files, token);

    internal Task<DownloadPage<CopyDevice>> DevicesAsync(AdminActor actor, DownloadQuery q, string? cursor, CancellationToken token) =>
        ReadAsync(actor, Root + "devices" + Page(cursor).Add("q", q.Search?.Trim()).AddFlag("stale", q.Stale)
            .Add("sort", q.Sort), Json.Devices, token);

    internal Task<DownloadPage<CopyEntry>> EntriesAsync(AdminActor actor, CopyDevice device, string? cursor, CancellationToken token) =>
        ReadAsync(actor, Root + "entries" + Page(cursor).Add("user_id", device.UserId).Add("profile_id", device.ProfileId)
            .Add("device_id", device.DeviceId), Json.Entries, token);

    internal Task<DownloadPage<StorageEvent>> HistoryAsync(AdminActor actor, DownloadQuery q, string? cursor, CancellationToken token) =>
        ReadAsync(actor, Root + "storage/events" + Page(cursor).Add("location", q.Location).Add("reason", q.Kind)
            .Add("days", q.Days), Json.History, token);

    internal Task<DownloadPage<PreparationLog>> LogsAsync(AdminActor actor, string sessionId, CancellationToken token) =>
        ReadAsync(actor, "api/v2/admin/logs/app" + new QueryBuilder().Add("playback_session_id", sessionId)
            .Add("component", "ffmpeg").Add("limit", 12), Json.Logs, token);

    internal Task<ActionOutcomes> ActAsync(AdminActor actor, string action, string[] ids, CancellationToken token) =>
        PostAsync(actor, "preparations/" + action, Json.ActionOutcomes, token, JsonContent.Create(new JobActionBody(ids), Json.JobActionBody));

    internal Task<ActionOutcomes> DeleteFilesAsync(AdminActor actor, string[] ids, bool includeInUse, CancellationToken token) =>
        PostAsync(actor, "storage/files/delete", Json.ActionOutcomes, token,
            JsonContent.Create(new DeleteFilesBody(ids, includeInUse), Json.DeleteFilesBody));

    internal Task<RevokeResult> RevokeAsync(AdminActor actor, CopyDevice device, bool pause, string reason, CancellationToken token) =>
        PostAsync(actor, "revoke", Json.RevokeResult, token, JsonContent.Create(new RevokeDeviceBody(
            device.UserId, device.ProfileId, device.DeviceId, pause, reason), Json.RevokeDeviceBody));

    internal Task<RevokeResult> RevokeAsync(AdminActor actor, string[] ids, string reason, CancellationToken token) =>
        PostAsync(actor, "revoke", Json.RevokeResult, token, JsonContent.Create(new RevokeIdsBody(ids, reason), Json.RevokeIdsBody));

    private static string Location(string key) => "storage/locations/" + Uri.EscapeDataString(key) + "/";

    internal Task<CleanupResult> CleanupAsync(AdminActor actor, string key, CancellationToken token) =>
        PostAsync(actor, Location(key) + "cleanup", Json.CleanupResult, token);

    internal Task<UntrackedResult> DeleteUntrackedAsync(AdminActor actor, string key, CancellationToken token) =>
        PostAsync(actor, Location(key) + "untracked/delete", Json.UntrackedResult, token);

    internal async Task<DownloadNode> NodeAsync(AdminActor actor, string id, CancellationToken token)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await ReadAsync(actor, Nodes + new QueryBuilder().Add("limit", 200).Add("cursor", cursor), Json.Nodes, token)
                .ConfigureAwait(false);
            if (page.Items is null || page.Items.Any(item => item is null))
            {
                throw new JsonException();
            }
            if (page.Items.FirstOrDefault(node => node.Id == id) is { } match)
            {
                if (!EntityTagHeaderValue.TryParse(match.ConfigEtag, out var tag) || tag.IsWeak || tag.Tag == "*")
                {
                    throw new JsonException();
                }
                return match;
            }
            cursor = Next(page.Page, seen);
        }
        while (cursor is not null);
        throw new JsonException();
    }

    internal static string? Next(PageInfo? page, HashSet<string> seen)
    {
        if (page is null)
        {
            throw new JsonException();
        }
        if (!page.HasMore)
        {
            return null;
        }
        if (string.IsNullOrWhiteSpace(page.NextCursor) || !seen.Add(page.NextCursor))
        {
            throw new JsonException();
        }
        return page.NextCursor;
    }

    internal async Task SaveAsync(AdminActor actor, DownloadNode node, string? directory, long? budget, CancellationToken token)
    {
        // Omission preserves the other override. Explicit null reverts to the installation default.
        using var bytes = new MemoryStream();
        using (var writer = new Utf8JsonWriter(bytes))
        {
            writer.WriteStartObject();
            if (directory != node.DownloadArtifactDirOverride)
            {
                writer.WriteString("download_artifact_dir_override", directory);
            }
            if (budget != node.DownloadArtifactMaxBytesOverride)
            {
                const string name = "download_artifact_max_bytes_override";
                if (budget.HasValue)
                {
                    writer.WriteNumber(name, budget.Value);
                }
                else
                {
                    writer.WriteNull(name);
                }
            }
            writer.WriteEndObject();
        }
        using var body = new ByteArrayContent(bytes.ToArray());
        body.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var saved = await http.SendOnceVersionedAsAccountProfileAsync(HttpMethod.Put, actor.Server, Nodes + "/" +
            Uri.EscapeDataString(node.Id), actor.AccountId, actor.ProfileId, node.ConfigEtag!, body, Json.DownloadNode, token)
            .ConfigureAwait(false);
        if (saved.Value.Id != node.Id || saved.Value.ConfigEtag != saved.Version)
        {
            throw new JsonException();
        }
    }
}
