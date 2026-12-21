using System.Text.Json.Serialization;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Issues;

namespace Granary.Core.Api.Admin;

/// <summary>The acting administrator's queue. A guarded change uses the validator returned with that issue's detail.</summary>
public sealed class AdminIssuesApi(SiloHttp http)
{
    private const string Queue = "api/v2/admin/issues";
    private static AdminIssuesJsonContext Json => AdminIssuesJsonContext.Default;

    public Task<AdminIssueCounts> CountsAsync(AdminActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return http.GetAsAccountProfileAsync(actor.Server, Queue + "/counts", actor.AccountId, actor.ProfileId, Json.AdminIssueCounts, token);
    }

    public Task<IssuePage<AdminIssue>> ListAsync(AdminActor actor, string status, string? category, string? search, string? cursor,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var query = new QueryBuilder().Add("status", status).Add("category", category).Add("q", search).Add("cursor", cursor).Add("limit", 25);
        return http.GetAsAccountProfileAsync(actor.Server, Queue + query, actor.AccountId, actor.ProfileId, Json.Queue, token);
    }

    public Task<Versioned<AdminIssue>> ReadAsync(AdminActor actor, string id, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return http.GetVersionedAsAccountProfileAsync(actor.Server, Path(id), actor.AccountId, actor.ProfileId, Json.AdminIssue, token);
    }

    public Task<AdminIssue> ChangeAsync(AdminActor actor, string id, string version, string status, string? note, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return http.SendIfMatchAsAccountProfileAsync(HttpMethod.Patch, actor.Server, Path(id), actor.AccountId, actor.ProfileId, version,
            new AdminIssueChange(status, note), Json.AdminIssueChange, Json.AdminIssue, token);
    }

    public Task<AdminIssueActivity> ReplyAsync(AdminActor actor, string id, string body, string? reportId, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return http.SendAsAccountProfileAsync(HttpMethod.Post, actor.Server, Path(id) + "/replies", actor.AccountId, actor.ProfileId,
            new AdminIssueReply(body, reportId), Json.AdminIssueReply, Json.AdminIssueActivity, token);
    }

    public Task ForwardAsync(AdminActor actor, string id, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return http.SendAsAccountProfileAsync(HttpMethod.Post, actor.Server, Path(id) + "/forward", actor.AccountId, actor.ProfileId, token);
    }

    public Task DeleteAsync(AdminActor actor, string id, string version, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return http.SendIfMatchAsAccountProfileAsync(HttpMethod.Delete, actor.Server, Path(id), actor.AccountId, actor.ProfileId, version, token);
    }

    private static string Path(string id) => Queue + "/" + SiloHttp.PathSegment(id, nameof(id));
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(IssuePage<AdminIssue>), TypeInfoPropertyName = "Queue")]
[JsonSerializable(typeof(AdminIssue))]
[JsonSerializable(typeof(AdminIssueCounts))]
[JsonSerializable(typeof(AdminIssueChange))]
[JsonSerializable(typeof(AdminIssueReply))]
[JsonSerializable(typeof(AdminIssueActivity))]
internal sealed partial class AdminIssuesJsonContext : JsonSerializerContext;
