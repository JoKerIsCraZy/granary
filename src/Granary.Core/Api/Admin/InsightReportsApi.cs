using System.Text.Json.Serialization.Metadata;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

/// <summary>Reads the web's Insights reports on behalf of the administrator who opened the page.</summary>
public sealed class InsightReportsApi(SiloHttp http)
{
    private const string Root = "api/v2/admin/";
    private const string LayoutPath = Root + "dashboard/layout";

    internal Task<Versioned<InsightLayout>> ReadLayoutAsync(AdminActor actor, CancellationToken token) =>
        http.GetVersionedAsAccountProfileAsync(actor.Server, LayoutPath, actor.AccountId, actor.ProfileId,
            AdminJsonContext.Default.InsightLayout, token);

    internal Task SaveLayoutAsync(AdminActor actor, string version, InsightLayout updated, CancellationToken token) =>
        http.SendIfMatchAsAccountProfileAsync(HttpMethod.Put, actor.Server, LayoutPath, actor.AccountId, actor.ProfileId,
            version, updated, AdminJsonContext.Default.InsightLayout, token);

    private Task<T> ReadAsync<T>(AdminActor actor, string path, JsonTypeInfo<T> type, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, Root + path, actor.AccountId, actor.ProfileId, type, token);

    internal Task<InsightUserProfiles> ProfilesAsync(AdminActor actor, string id, CancellationToken token) =>
        ReadAsync(actor, "users/" + Uri.EscapeDataString(id) + "/profiles", AdminJsonContext.Default.InsightUserProfiles, token);

    internal Task<InsightPlayback> PlaybackAsync(AdminActor actor, QueryBuilder query, CancellationToken token) =>
        ReadAsync(actor, "insights/activity" + query, AdminJsonContext.Default.InsightPlayback, token);

    internal Task<InsightTitles> TitlesAsync(AdminActor actor, QueryBuilder query, CancellationToken token) =>
        ReadAsync(actor, "insights/titles" + query, AdminJsonContext.Default.InsightTitles, token);

    internal Task<InsightTitleDetail> TitleAsync(AdminActor actor, QueryBuilder query, string id, CancellationToken token) =>
        ReadAsync(actor, "insights/titles/" + Uri.EscapeDataString(id) + query, AdminJsonContext.Default.InsightTitleDetail, token);

    internal Task<InsightLibrary> LibraryAsync(AdminActor actor, QueryBuilder query, CancellationToken token) =>
        ReadAsync(actor, "insights/library" + query, AdminJsonContext.Default.InsightLibrary, token);

    internal Task<InsightPeople> PeopleAsync(AdminActor actor, QueryBuilder query, CancellationToken token) =>
        ReadAsync(actor, "insights/people" + query, AdminJsonContext.Default.InsightPeople, token);

    internal Task<InsightDevices> DevicesAsync(AdminActor actor, QueryBuilder query, CancellationToken token) =>
        ReadAsync(actor, "insights/devices" + query, AdminJsonContext.Default.InsightDevices, token);

    internal Task<InsightBandwidth> BandwidthAsync(AdminActor actor, QueryBuilder query, CancellationToken token) =>
        ReadAsync(actor, "insights/bandwidth" + query, AdminJsonContext.Default.InsightBandwidth, token);

    internal Task<InsightAi> AiAsync(AdminActor actor, QueryBuilder query, CancellationToken token) =>
        ReadAsync(actor, "insights/ai" + query, AdminJsonContext.Default.InsightAi, token);

    internal Task<InsightDownloads> DownloadsAsync(AdminActor actor, QueryBuilder query, CancellationToken token) =>
        ReadAsync(actor, "media-transfers" + query, AdminJsonContext.Default.InsightDownloads, token);

    internal Task<InsightHistory> HistoryAsync(AdminActor actor, string? cursor, InsightHistoryFilter? filter, CancellationToken token)
    {
        var query = new QueryBuilder().Add("limit", 50).Add("cursor", cursor);
        return ReadAsync(actor, "playback-history" + (filter?.Apply(query) ?? query), AdminJsonContext.Default.InsightHistory, token);
    }

    internal Task CancelJobAsync(AdminActor actor, string id, CancellationToken token) =>
        http.SendAsAccountProfileAsync(HttpMethod.Post, actor.Server, Root + "subtitle-jobs/" + Uri.EscapeDataString(id) + "/cancel",
            actor.AccountId, actor.ProfileId, token);

    internal Task<InsightJobHistory> RecentAsync(AdminActor actor, string period, CancellationToken token) =>
        ReadAsync(actor, "subtitle-jobs/history" + new QueryBuilder().Add("period", period), AdminJsonContext.Default.InsightJobHistory, token);

    internal async Task<InsightJobs?> JobsAsync(AdminActor actor, string? cursor, CancellationToken token)
    {
        InsightJobAccess access;
        try
        {
            access = await ReadAsync(actor, "subtitle-jobs/capabilities", AdminJsonContext.Default.InsightJobAccess, token);
        }
        catch (SiloApiException ex) when (ex.Status == 404)
        {
            // An older server may predate the optional queue.
            return null;
        }
        if (!access.Allowed || !access.Available || access.State != "available")
        {
            return null;
        }
        return await ReadAsync(actor, "subtitle-jobs" + new QueryBuilder().Add("limit", 10).Add("cursor", cursor),
            AdminJsonContext.Default.InsightJobs, token);
    }
}
