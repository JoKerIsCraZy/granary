using System.Text.Json.Serialization;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Issues;

/// <summary>The viewer's own reports (docs/api-contract.md 7.20). Each request goes out only as the original viewer.</summary>
public sealed class IssueInboxApi(SiloHttp http)
{
    private static IssueInboxJsonContext Json => IssueInboxJsonContext.Default;

    public Task<IssuePage<ViewerIssue>> ListAsync(IssueOwner viewer, string? status, string? cursor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var query = new QueryBuilder().Add("status", status).Add("cursor", cursor).Add("limit", 25);
        return http.GetAsAccountProfileAsync(viewer.Server, IssuesApi.IssuesPath + query, viewer.AccountId, viewer.ProfileId, Json.Reports, token);
    }

    public Task<ViewerIssue> ReadAsync(IssueOwner viewer, string id, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        return http.GetAsAccountProfileAsync(viewer.Server, Path(id), viewer.AccountId, viewer.ProfileId, Json.ViewerIssue, token);
    }

    public Task<IssueActivity> CommentAsync(IssueOwner viewer, string id, string body, bool disclosureShown, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        return http.SendAsAccountProfileAsync(HttpMethod.Post, viewer.Server, Path(id) + "/comments", viewer.AccountId, viewer.ProfileId,
            new IssueComment(body, disclosureShown ? true : null), Json.IssueComment, Json.IssueActivity, token);
    }

    public Task<ViewerIssue> ChangeAsync(IssueOwner viewer, string id, bool reopen, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        return http.SendAsAccountProfileAsync(HttpMethod.Post, viewer.Server, Path(id) + (reopen ? "/reopen" : "/resolve"),
            viewer.AccountId, viewer.ProfileId, Json.ViewerIssue, token);
    }

    public Task WithdrawAsync(IssueOwner viewer, string id, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        return http.SendAsAccountProfileAsync(HttpMethod.Delete, viewer.Server, Path(id), viewer.AccountId, viewer.ProfileId, token);
    }

    private static string Path(string id) => IssuesApi.IssuesPath + "/" + SiloHttp.PathSegment(id, nameof(id));
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(IssuePage<ViewerIssue>), TypeInfoPropertyName = "Reports")]
[JsonSerializable(typeof(ViewerIssue))]
[JsonSerializable(typeof(IssueActivity))]
[JsonSerializable(typeof(IssueComment))]
internal sealed partial class IssueInboxJsonContext : JsonSerializerContext;
