using System.Text.Json.Serialization;

namespace Granary.Core.Api.Admin;

public enum AdminRequestView
{
    Pending,
    InProgress,
    Failed,
    Done,
}

public enum AdminRequestAction
{
    Approve,
    Decline,
    Retry,
    Cancel,
}

internal sealed record AdminRequestFilter(AdminRequestView View, string? Search = null, string? MediaType = null, string? UserId = null);

internal sealed record RequestQueueAccess(bool Available, bool Allowed, string? State);
internal sealed record RequestQueueCounts(int NeedsApproval, int InProgress, int Failed, int Done);
internal sealed record RequestQueueEvents(RequestQueueEvent[]? Items);
internal sealed record RequestQueueEvent(string Type, DateTimeOffset CreatedAt, string? ActorUsername, string? Message);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(RequestQueueAccess))]
[JsonSerializable(typeof(RequestQueueCounts))]
[JsonSerializable(typeof(RequestQueueEvents))]
internal sealed partial class AdminRequestsJsonContext : JsonSerializerContext;
