using Granary.Core.Api.Catalog;
using Granary.Core.Api.Requests;

namespace Granary.Core.Api.Admin;

/// <summary>Silo's request queue, separate from the viewer's requests/mine and request settings.</summary>
public sealed class AdminRequestsApi(SiloHttp http)
{
    private const string Root = "api/v2/admin/requests";

    internal Task<RequestQueueAccess> CapabilitiesAsync(AdminActor actor, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, Root + "/capabilities", actor.AccountId, actor.ProfileId,
            AdminRequestsJsonContext.Default.RequestQueueAccess, token);

    internal Task<RequestQueueCounts> CountsAsync(AdminActor actor, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, Root + "/counts", actor.AccountId, actor.ProfileId,
            AdminRequestsJsonContext.Default.RequestQueueCounts, token);

    internal Task<MediaRequestPage> ListAsync(AdminActor actor, AdminRequestFilter filter, string? cursor, CancellationToken token)
    {
        string view = filter.View switch
        {
            AdminRequestView.Pending => "needs_approval",
            AdminRequestView.InProgress => "in_progress",
            AdminRequestView.Failed => "failed",
            AdminRequestView.Done => "done",
            _ => throw new ArgumentOutOfRangeException(nameof(filter)),
        };
        var query = new QueryBuilder().Add("view", view).Add("q", filter.Search)
            .Add("media_type", filter.MediaType).Add("requested_by_user_id", filter.UserId)
            .Add("limit", 25).Add("cursor", cursor);
        return http.GetAsAccountProfileAsync(actor.Server, Root + query, actor.AccountId, actor.ProfileId,
            SiloJsonContext.Default.MediaRequestPage, token);
    }

    internal Task<RequestQueueEvents> EventsAsync(AdminActor actor, string id, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, PathOf(id) + "events", actor.AccountId, actor.ProfileId,
            AdminRequestsJsonContext.Default.RequestQueueEvents, token);

    /// <summary>The web's adminRequests.ts sends an empty object for approval and retry, and an optional reason otherwise.</summary>
    internal Task<MediaRequest> ApplyAsync(AdminActor actor, string id, AdminRequestAction action, string? reason, CancellationToken token)
    {
        string operation = action switch
        {
            AdminRequestAction.Approve => "approve",
            AdminRequestAction.Decline => "decline",
            AdminRequestAction.Retry => "retry",
            AdminRequestAction.Cancel => "cancel",
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
        string? note = action is AdminRequestAction.Decline or AdminRequestAction.Cancel &&
            !string.IsNullOrWhiteSpace(reason) ? reason.Trim() : null;
        return http.SendAsAccountProfileAsync(HttpMethod.Post, actor.Server, PathOf(id) + operation, actor.AccountId,
            actor.ProfileId, new RequestCancel(note), SiloJsonContext.Default.RequestCancel, SiloJsonContext.Default.MediaRequest, token);
    }

    internal static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id is not ("." or "..");

    private static string PathOf(string id) => ValidId(id) ? Root + "/" + SiloHttp.Escape(id) + "/" :
        throw new ArgumentException("Expected a request id.", nameof(id));
}
