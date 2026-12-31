using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.WatchParty;
using Granary.Core.Realtime;

namespace Granary.Core.Api.Admin;

/// <summary>Shared filters have the same meaning in a live stream and in its HTTP history.</summary>
public sealed record LogFilter(bool Audit = false, string? PlaybackSession = null, string? RequestId = null,
    string? Level = null, string? Component = null, string? Message = null, string? Action = null, string? Actor = null,
    string? TargetType = null, string? TargetId = null, string? Method = null, string? ClientIp = null)
{
    internal string Stream => Audit ? "audit" : "app";

    internal string Query(bool socket, string? cursor = null)
    {
        var query = new QueryBuilder().Add("stream", socket ? Stream : null).Add("limit", 100)
            .Add("cursor", cursor).Add("playback_session_id", PlaybackSession?.Trim()).Add("request_id", RequestId?.Trim());
        return Audit
            ? query.Add("action", Action?.Trim()).Add("actor_user_id", Actor?.Trim()).Add("target_type", TargetType?.Trim())
                .Add("target_id", TargetId?.Trim()).Add("method", Method?.Trim()).Add("client_ip", ClientIp?.Trim()).ToString()
            : query.Add("level", Level == "all" ? null : Level).Add("component", Component == "all" ? null : Component?.Trim())
                .Add("q", Message?.Trim()).ToString();
    }
}

/// <summary>HTTP uses string IDs and the live bridge can send whole numbers.</summary>
public sealed record ServerLog
{
    [JsonConverter(typeof(FlexibleIdConverter))]
    public string Id { get; init; } = "";

    public DateTimeOffset? Timestamp { get; init; }
    public string? Level { get; init; }
    public string? Component { get; init; }
    public string? Message { get; init; }
    public string? NodeId { get; init; }
    public string? RequestId { get; init; }
    public string? SessionId { get; init; }
    public string? PlaybackSessionId { get; init; }
    public string? ClientIp { get; init; }
    public JsonElement Attrs { get; init; }
    public string? Method { get; init; }
    public string? Path { get; init; }
    public int? StatusCode { get; init; }
    public long? DurationMs { get; init; }
    public string? Action { get; init; }
    public string? TargetType { get; init; }
    public IReadOnlyList<AuditChange>? Changes { get; init; }

    [JsonConverter(typeof(FlexibleIdConverter))]
    public string? UserId { get; init; }

    [JsonConverter(typeof(FlexibleIdConverter))]
    public string? ImpersonatorUserId { get; init; }

    [JsonConverter(typeof(FlexibleIdConverter))]
    public string? TargetId { get; init; }
}

public sealed record AuditChange(string Field, string? Before, string? After);
internal sealed record LogHistory(IReadOnlyList<ServerLog> Items, PageInfo? Page);
internal sealed record LogFrame(string Type, IReadOnlyList<ServerLog>? Entries, ServerLog? Entry);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true)]
[JsonSerializable(typeof(LogHistory))]
[JsonSerializable(typeof(LogFrame))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class ServerLogsJsonContext : JsonSerializerContext;

/// <summary>Admin log history and the separate, single-use handshake in api/v2/adminLogsSocket.ts.</summary>
public sealed class AdminLogsApi(SiloHttp http)
{
    internal const string Protocol = "silo.admin-logs.v2";
    private const string Root = "api/v2/admin/logs/";
    private readonly Func<IRealtimeSocket> _socket = static () => new WebSocketRealtimeSocket(4 * 1024 * 1024);

    internal AdminLogsApi(SiloHttp http, Func<IRealtimeSocket> socket) : this(http) => _socket = socket;

    internal async Task<LogHistory> HistoryAsync(AdminActor actor, LogFilter filter, string? cursor, CancellationToken token)
    {
        var page = await http.GetAsAccountProfileAsync(actor.Server, Root + filter.Stream + filter.Query(false, cursor),
            actor.AccountId, actor.ProfileId, ServerLogsJsonContext.Default.LogHistory, token).ConfigureAwait(false);
        Validate(page);
        return page;
    }

    internal static void Validate(LogHistory history)
    {
        if (history.Items is null || history.Page is null ||
            (history.Page.HasMore && string.IsNullOrEmpty(history.Page.NextCursor)))
        {
            throw new JsonException();
        }
    }

    internal async Task<IRealtimeSocket> ConnectAsync(AdminActor actor, LogFilter filter, CancellationToken token)
    {
        var receipt = await http.SendOnceAsAccountProfileAsync(HttpMethod.Post, actor.Server, Root + "ws-ticket",
            actor.AccountId, actor.ProfileId, SiloJsonContext.Default.EventsTicket, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (receipt.Protocol != Protocol || receipt.Ticket is not { Length: 43 } ticket ||
            ticket.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
        {
            throw new JsonException();
        }

        var uri = new UriBuilder(WebSocketAddress.For(actor.Server, Root + "ws")) { Query = filter.Query(true) }.Uri;
        var socket = _socket();
        try
        {
            await socket.ConnectAsync(uri, [Protocol, "silo.ticket." + ticket], token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (socket.SubProtocol != Protocol)
            {
                throw new JsonException();
            }
            return socket;
        }
        catch
        {
            await socket.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
