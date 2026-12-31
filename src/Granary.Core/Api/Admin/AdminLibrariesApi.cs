using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

/// <summary>Library management follows hooks/queries/admin/libraries.ts and scanControls.ts. Every call pins the actor.</summary>
public sealed class AdminLibrariesApi(SiloHttp http)
{
    private const string Root = "api/v2/libraries";
    private static LibrariesAdminJsonContext Json => LibrariesAdminJsonContext.Default;
    internal static bool Valid(string? id) => !string.IsNullOrWhiteSpace(id) && id is not ("." or "..");
    private static string Esc(string value) => Valid(value) ? Uri.EscapeDataString(value) : throw new JsonException();
    private static string Library(string id) => Root + "/" + Esc(id);

    private Task<T> Read<T>(AdminActor a, string path, JsonTypeInfo<T> type, CancellationToken ct) =>
        http.GetAsAccountProfileAsync(a.Server, path, a.AccountId, a.ProfileId, type, ct);

    private Task<T> Send<T>(AdminActor a, HttpMethod method, string path, JsonTypeInfo<T> result, CancellationToken ct,
        HttpContent? body = null) =>
        http.SendOnceAsAccountProfileAsync(method, a.Server, path, a.AccountId, a.ProfileId, result, ct, body);

    private Task Empty(AdminActor a, HttpMethod method, string path, CancellationToken ct, HttpContent? body = null) =>
        http.SendOnceEmptyAsAccountProfileAsync(method, a.Server, path, a.AccountId, a.ProfileId, ct, body);

    internal Task<LibraryPageResult<ManagedLibrary>> ListAsync(AdminActor a, CancellationToken ct) => Read(a, Root, Json.Libraries, ct);

    internal Task<LibrarySupport> SupportAsync(AdminActor a, CancellationToken ct) =>
        Read(a, Root + "/capabilities", Json.LibrarySupport, ct);

    internal Task<LibraryMonitoring> MonitoringAsync(AdminActor a, CancellationToken ct) =>
        Read(a, Root + "/realtime-monitoring", Json.LibraryMonitoring, ct);

    internal Task<LibraryPageResult<LibraryPreviews>> PreviewsAsync(AdminActor a, CancellationToken ct) =>
        Read(a, "api/v2/admin/trickplay/libraries", Json.Previews, ct);

    internal Task<LibraryPageResult<LibraryJob>> JobsAsync(AdminActor a, string? cursor, CancellationToken ct) =>
        Read(a, "api/v2/admin/jobs" + new QueryBuilder().Add("kind", "library_refresh").Add("limit", 50).Add("cursor", cursor), Json.Jobs, ct);

    internal Task<LibraryJob> JobAsync(AdminActor a, string id, CancellationToken ct) =>
        Read(a, "api/v2/admin/jobs/" + Esc(id), Json.LibraryJob, ct);

    internal Task<LibraryScanResponse> ScanAsync(AdminActor a, string id, bool cancel, CancellationToken ct) =>
        Send(a, HttpMethod.Post, cancel ? "api/v2/scan/cancel" : "api/v2/scan", Json.LibraryScanResponse, ct,
            JsonContent.Create(new LibraryScanRequest(id), Json.LibraryScanRequest));

    internal Task<AdminTask> ScanAllAsync(AdminActor a, CancellationToken ct) =>
        Send(a, HttpMethod.Post, "api/v2/admin/tasks/scan_libraries/run", Json.AdminTask, ct);

    internal Task<LibraryJob> RefreshAsync(AdminActor a, string id, string mode, CancellationToken ct) =>
        Send(a, HttpMethod.Post, Library(id) + "/refresh-metadata", Json.LibraryJob, ct,
            JsonContent.Create(new LibraryRefreshRequest(mode), Json.LibraryRefreshRequest));

    internal Task<LibraryJob> CancelJobAsync(AdminActor a, string id, CancellationToken ct) =>
        Send(a, HttpMethod.Post, "api/v2/library-jobs/" + Esc(id) + "/cancel", Json.LibraryJob, ct);

    internal Task<LibraryMount> CheckAsync(AdminActor a, string id, CancellationToken ct) =>
        Send(a, HttpMethod.Post, Library(id) + "/check-mount", Json.LibraryMount, ct);

    internal Task<LibraryCleanupResult> CleanupAsync(AdminActor a, string id, CancellationToken ct) =>
        Send(a, HttpMethod.Post, Library(id) + "/confirm-empty-root-cleanup", Json.LibraryCleanupResult, ct);

    internal Task<LibraryJob> DeleteAsync(AdminActor a, string id, CancellationToken ct) =>
        Send(a, HttpMethod.Delete, Library(id), Json.LibraryJob, ct);

    internal Task ReorderAsync(AdminActor a, IEnumerable<ManagedLibrary> libraries, CancellationToken ct)
    {
        var entries = libraries.Select((l, i) => new LibraryOrderEntry(l.Id, i)).ToArray();
        return Empty(a, HttpMethod.Post, Root + "/reorder", ct, JsonContent.Create(new LibraryOrdering(entries), Json.LibraryOrdering));
    }

    internal Task<ManagedLibrary> SaveAsync(AdminActor a, string? id, LibraryWrite body, CancellationToken ct) =>
        Send(a, id is null ? HttpMethod.Post : HttpMethod.Patch, id is null ? Root : Library(id), Json.ManagedLibrary, ct,
            JsonContent.Create(body, Json.LibraryWrite));

    internal Task<FolderPage> BrowseAsync(AdminActor a, string path, string prefix, string? cursor, CancellationToken ct) =>
        Read(a, "api/v2/admin/filesystem/browse" + new QueryBuilder().Add("path", path).Add("name_prefix", prefix)
            .Add("limit", 50).Add("cursor", cursor), Json.FolderPage, ct);

    internal Task<LibraryProviders> ProvidersAsync(AdminActor a, string? id, string type, CancellationToken ct) =>
        Read(a, id is null ? Root + "/provider-defaults" + new QueryBuilder().Add("library_type", type)
            : Library(id) + "/providers", Json.LibraryProviders, ct);

    internal Task SaveProvidersAsync(AdminActor a, string id, LibraryChainWrite body, CancellationToken ct) =>
        Empty(a, HttpMethod.Put, Library(id) + "/providers", ct, JsonContent.Create(body, Json.LibraryChainWrite));

    internal async Task<ManagedLibrary> PosterAsync(AdminActor a, string id, byte[] bytes, string mediaType, CancellationToken ct)
    {
        using var body = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        string suffix = mediaType switch { "image/jpeg" => ".jpg", "image/png" => ".png", _ => ".webp" };
        body.Add(file, "poster", "poster" + suffix);
        return await Send(a, HttpMethod.Put, Library(id) + "/poster", Json.ManagedLibrary, ct, body).ConfigureAwait(false);
    }

    internal Task RemovePosterAsync(AdminActor a, string id, CancellationToken ct) =>
        http.DeleteOnceAsAccountProfileAsync(a.Server, Library(id) + "/poster", a.AccountId, a.ProfileId, ct);

    internal Task<LibraryAiCapability> CapabilityAsync(AdminActor a, bool companion, CancellationToken ct) =>
        Read(a, "api/v2/capabilities/" + (companion ? "watch-companion" : "metadata-ai"), Json.LibraryAiCapability, ct);

    internal Task<LibraryAiProviders> AiProvidersAsync(AdminActor a, CancellationToken ct) =>
        Read(a, "api/v2/admin/ai/providers", Json.LibraryAiProviders, ct);

    private static string Translation(string id) => "api/v2/admin/libraries/" + Esc(id) + "/metadata-translation";

    internal Task<LibraryTranslations> TranslationsAsync(AdminActor a, string id, CancellationToken ct) =>
        Read(a, Translation(id) + "/jobs", Json.LibraryTranslations, ct);

    internal Task<LibraryTranslation> TranslateAsync(AdminActor a, string id, string language, CancellationToken ct) =>
        Send(a, HttpMethod.Post, Translation(id), Json.LibraryTranslation, ct,
            JsonContent.Create(new TranslationInput(language), Json.TranslationInput));

    internal Task CancelTranslationAsync(AdminActor a, string id, string jobId, CancellationToken ct) =>
        Empty(a, HttpMethod.Post, Translation(id) + "/jobs/" + Esc(jobId) + "/cancel", ct);

    internal Task<LibraryPageResult<CatalogIssue>> HealthAsync(AdminActor a, LibraryHealthQuery query, string? cursor, CancellationToken ct)
    {
        string area = query.Area switch
        {
            "unmatched-items" or "skipped-roots" or "stale-ids" or "unlinked-episode-files" or "roots" => query.Area,
            _ => throw new JsonException(),
        };
        var args = new QueryBuilder().Add("limit", area == "unmatched-items" ? 10 : 50)
            .Add("cursor", cursor).Add("q", query.Search?.Trim());
        if (area == "unmatched-items")
        {
            args.AddFlag("ignored", query.Ignored);
        }
        if (area == "roots")
        {
            args.Add("library_id", query.LibraryId).Add("state", "ambiguous");
        }
        return Read(a, Root + "/" + area + args, Json.Issues, ct);
    }

    internal Task<LibraryPageResult<CatalogBacklog>> QueuesAsync(AdminActor a, CancellationToken ct) =>
        Read(a, Root + "/metadata-match-queue", Json.Queues, ct);

    internal Task<BacklogPage> BacklogAsync(AdminActor a, string id, string? cursor, CancellationToken ct) =>
        Read(a, Library(id) + "/metadata-match-queue" + new QueryBuilder().Add("limit", 10).Add("cursor", cursor),
            Json.BacklogPage, ct);

    internal Task<BacklogAction> RetryAsync(AdminActor a, string id, CancellationToken ct) =>
        Send(a, HttpMethod.Post, Library(id) + "/metadata-match-queue/retry", Json.BacklogAction, ct);

    internal Task IgnoreAsync(AdminActor a, string contentId, bool ignore, CancellationToken ct) =>
        Empty(a, ignore ? HttpMethod.Put : HttpMethod.Delete, Root + "/unmatched-items/" + Esc(contentId) + "/ignore", ct);

    internal Task OverrideAsync(AdminActor a, CatalogIssue issue, LibraryRootOverride? edit, CancellationToken ct)
    {
        const string path = Root + "/roots/override";
        if (edit is null)
        {
            return Empty(a, HttpMethod.Delete, path + new QueryBuilder().Add("library_id", issue.LibraryId)
                .Add("root_path", issue.RootPath), ct);
        }
        var input = new RootInput(issue.LibraryId, issue.RootPath!, edit.ForcedType, edit.ForcedTitle, edit.ForcedYear,
            edit.ForcedTmdbId, edit.ForcedTvdbId, edit.ForcedImdbId, edit.Note);
        return Empty(a, HttpMethod.Put, path, ct, JsonContent.Create(input, Json.RootInput));
    }

    private static string Match(CatalogIssue item) => "api/v2/admin/items/" + Esc(item.ContentId!) + "/match/";
    private static string? Scope(CatalogIssue item) => item.LibraryId == "0" ? null : item.LibraryId;

    internal Task<LibraryMatches> SearchAsync(AdminActor a, CatalogIssue item, string title, int? year,
        Dictionary<string, string>? providers, CancellationToken ct) =>
        Send(a, HttpMethod.Post, Match(item) + "search", Json.LibraryMatches, ct,
            JsonContent.Create(new MatchRequest(Scope(item), title, year, 500, providers), Json.MatchRequest));

    internal Task<MatchResult> ApplyAsync(AdminActor a, CatalogIssue item, LibraryMatch option, CancellationToken ct) =>
        Send(a, HttpMethod.Post, Match(item) + "apply", Json.MatchResult, ct,
            JsonContent.Create(new ApplyMatch(Scope(item), option.ProviderIds), Json.ApplyMatch));
}
