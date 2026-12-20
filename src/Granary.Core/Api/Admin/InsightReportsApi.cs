using System.Text.Json.Serialization.Metadata;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

/// <summary>Reads the web's Insights reports on behalf of the administrator who opened the page.</summary>
public sealed class InsightReportsApi(SiloHttp http)
{
    private const string Root = "api/v2/admin/";

    private Task<T> ReadAsync<T>(AdminActor actor, string path, JsonTypeInfo<T> type, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, Root + path, actor.AccountId, actor.ProfileId, type, token);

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

    internal Task<InsightHistory> HistoryAsync(AdminActor actor, string? cursor, CancellationToken token) =>
        ReadAsync(actor, "playback-history" + new QueryBuilder().Add("limit", 50).Add("cursor", cursor),
            AdminJsonContext.Default.InsightHistory, token);

    internal Task<InsightJobHistory> RecentAsync(AdminActor actor, string period, CancellationToken token) =>
        ReadAsync(actor, "subtitle-jobs/history" + new QueryBuilder().Add("period", period), AdminJsonContext.Default.InsightJobHistory, token);

    internal async Task<InsightJobs?> JobsAsync(AdminActor actor, string? cursor, CancellationToken token)
    {
        var access = await ReadAsync(actor, "subtitle-jobs/capabilities", AdminJsonContext.Default.InsightJobAccess, token);
        if (!access.Allowed || !access.Available || access.State != "available")
        {
            return null;
        }
        return await ReadAsync(actor, "subtitle-jobs" + new QueryBuilder().Add("limit", 10).Add("cursor", cursor),
            AdminJsonContext.Default.InsightJobs, token);
    }
}
