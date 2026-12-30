using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.Api.Requests;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>A snapshot from the current queue. A form opened over a previous snapshot cannot act on its replacement.</summary>
public sealed class AdminRequestRow
{
    internal AdminRequestRow(MediaRequest request, string? username, TimeProvider time)
    {
        Id = request.Id;
        Title = string.IsNullOrWhiteSpace(request.Title) ? AppText.Get("web.admin.requests.detail.tmdbId") + " " + request.TmdbId : request.Title;
        Poster = TmdbImages.Poster(request.PosterPath, "w154");
        UserId = string.IsNullOrWhiteSpace(request.RequestedByUserId) ? null : request.RequestedByUserId;
        Requester = !string.IsNullOrWhiteSpace(username) ? username : UserId is null
            ? AppText.Get("web.admin.requests.unknownAccount") : AppText.Get("web.admin.requests.userFallback", ("id", UserId));
        string? origin = request.Source == "watchlist" ? AppText.Get("web.admin.requests.viaWatchlist") : null;
        string? seasons = request.Seasons.Count > 0 ? RequestText.SeasonList(request.Seasons) :
            request.MediaType == "series" ? AppText.Get("web.admin.requests.detail.wholeSeries") : null;
        string? created = request.CreatedAt == default ? null : RequestText.Date(request.CreatedAt, time.LocalTimeZone);
        Subtitle = Join(RequestText.MediaTypeLabel(request.MediaType), request.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture), seasons);
        When = Join(created, origin);
        string state = RequestText.DisplayState(request.Status, request.Outcome, request.State) ?? "";
        State = RequestText.StateLabel(state);
        Look = RequestText.Look(state);
        Note = Join(request.OutcomeReason, request.Outcome == "failed" ? request.LastError : null);
        Progress = Join(request.Download is { } download ? RequestText.Download(download, time.GetUtcNow()) : null,
            RequestText.SeasonProgress(request.SeasonProgress));
        Targets = [.. request.Targets.Select(TargetOf)];
        Servers = Targets.Length == 0 ? AppText.Get("web.admin.requests.queue.notSent") :
            string.Join(", ", Targets.Select(t => t.Name).Distinct(StringComparer.Ordinal));

        // requestQueueModel.ts and lib/mediaRequests.ts. A failed submission may be closed. An approved one
        // can only be withdrawn before anything was sent, including when all attempted targets failed.
        CanApprove = CanDecline = request is { Outcome: "active", Status: "pending" };
        CanRetry = request.Outcome == "failed";
        CanCancel = CanRetry || (request is { Outcome: "active", Status: "approved" } &&
            request.Targets.All(t => Read(t, "status") == "failed"));
    }

    public string Id { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public Uri? Poster { get; }
    public string? UserId { get; }
    public string Requester { get; }
    public string When { get; }
    public string State { get; }
    public RequestBadgeLook Look { get; }
    public string Progress { get; }
    public string Servers { get; }
    public string Note { get; }
    public AdminRequestTarget[] Targets { get; }
    public bool CanApprove { get; }
    public bool CanDecline { get; }
    public bool CanRetry { get; }
    public bool CanCancel { get; }
    public bool HasNote => Note.Length != 0;
    public bool HasProgress => Progress.Length != 0;
    public bool HasUser => UserId is not null;
    public bool HasNoUser => !HasUser;
    public string DetailLabel => AppText.Get("web.admin.requests.queue.details", ("title", Title));
    public string ApproveLabel => AppText.Get("web.admin.requests.action.approve");
    public string DeclineLabel => AppText.Get("web.admin.requests.action.decline");
    public string RetryLabel => AppText.Get("common.retry");
    public string CancelLabel => CanRetry ? AppText.Get("web.admin.requests.reasonDialog.close.confirm") : AppText.Get("web.admin.requests.action.cancel");

    internal bool Allows(AdminRequestAction action) => action switch
    {
        AdminRequestAction.Approve => CanApprove,
        AdminRequestAction.Decline => CanDecline,
        AdminRequestAction.Cancel => CanCancel,
        AdminRequestAction.Retry => CanRetry,
        _ => false,
    };

    private static string? Read(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            && value.GetString() is { Length: > 0 } text ? text : null;

    private static AdminRequestTarget TargetOf(JsonElement target)
    {
        string? status = Read(target, "status");
        string label = status switch
        {
            "failed" => AppText.Get("web.admin.requests.target.failed"),
            "queued" => AppText.Get("web.admin.requests.event.queued"),
            "downloading" => AppText.Get("web.admin.requests.event.downloading"),
            "completed" => AppText.Get("web.admin.requests.event.downloaded"),
            _ => status ?? AdminText.None,
        };
        return new(Read(target, "instance_name") ?? Read(target, "integration_kind") ?? AppText.Get("web.admin.requests.target.unknownServer"),
            Read(target, "route_name") ?? AdminText.None, Read(target, "quality") ?? AdminText.None, label);
    }

    private static string Join(params string?[] values) => string.Join(" · ", values.Where(v => !string.IsNullOrWhiteSpace(v)));
}

public sealed record AdminRequestTarget(string Name, string Route, string Quality, string State);

public sealed record AdminRequestHistoryRow(string Title, string When, string? Message)
{
    internal static AdminRequestHistoryRow Of(RequestQueueEvent entry, TimeZoneInfo zone)
    {
        string label = entry.Type switch
        {
            "created" => AppText.Get("web.admin.requests.event.created"),
            "approved" or "status_approved" => AppText.Get("web.admin.requests.event.approved"),
            "status_queued" => AppText.Get("web.admin.requests.event.queued"),
            "status_downloading" => AppText.Get("web.admin.requests.event.downloading"),
            "status_completed" => AppText.Get("web.admin.requests.event.downloaded"),
            "available_in_library" => AppText.Get("web.admin.requests.event.inLibrary"),
            "outcome_declined" => AppText.Get("web.admin.requests.event.declined"),
            "outcome_cancelled" => AppText.Get("web.admin.requests.event.cancelled"),
            "outcome_failed" => AppText.Get("web.admin.requests.event.failed"),
            "retried" => AppText.Get("web.admin.requests.event.retried"),
            "submit_deferred" => AppText.Get("web.admin.requests.event.deferred"),
            _ => entry.Type ?? AdminText.None,
        };
        if (!string.IsNullOrWhiteSpace(entry.ActorUsername))
        {
            label += "  " + AppText.Get("web.admin.requests.history.byActor", ("actor", entry.ActorUsername));
        }
        return new(label, DateText.DateTime(TimeZoneInfo.ConvertTime(entry.CreatedAt, zone).DateTime), entry.Message);
    }
}
