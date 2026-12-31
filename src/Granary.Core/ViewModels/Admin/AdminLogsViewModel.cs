using System.Net.WebSockets;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Auth;
using Granary.Core.Realtime;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>The web's AdminLogs and useAdminLogStream. History owns its cursors. Reconnect always needs a new ticket.</summary>
public sealed partial class AdminLogsViewModel(ISessionManager session, IUiDispatcher ui, AdminLogsApi api, TimeProvider time)
    : AdminPageModel(session, ui)
{
    private CancellationTokenSource? _stream;
    private string?[] _pages = [];
    private string? _older;
    private string?[]? _retry;
    private bool _loaded;
    private LogFilter _filter = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Empty))]
    public partial IReadOnlyList<LogRow> Rows { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BrowsingLive), nameof(StreamLabel))]
    public partial bool History { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Empty), nameof(LiveStream), nameof(Disconnected), nameof(StreamLabel))]
    private partial string State { get; set; } = "";

    [ObservableProperty]
    public partial bool OlderAvailable { get; private set; }

    [ObservableProperty]
    public partial bool NewerAvailable { get; private set; }

    [ObservableProperty]
    public partial string PageLabel { get; private set; } = "";

    [ObservableProperty]
    public partial bool CanRetry { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ApplicationLog), nameof(EmptyText))]
    public partial bool Audit { get; private set; }

    [ObservableProperty]
    public partial LogSessionSummary? Summary { get; private set; }

    public string? InitialPlayback { get; set; }
    public bool ApplicationLog => !Audit;
    public bool BrowsingLive => !History;
    public bool Disconnected => State == "disconnected";
    public bool LiveStream => State == "live";
    public bool Empty => _loaded && Rows.Count == 0;
    public string EmptyText => AppText.Get(Audit ? "web.admin.logs.audit.empty" : "web.admin.logs.app.empty");
    public string StreamLabel => History ? AppText.Get("web.admin.logs.page.historicalResults") : State switch
    {
        "live" => AppText.Get("web.admin.logs.connection.live"),
        "connecting" => AppText.Get("web.admin.logs.connection.connecting"),
        _ => AppText.Get("web.admin.logs.connection.disconnected"),
    };

    protected override void Clear()
    {
        Stop();
        _filter = new LogFilter(PlaybackSession: InitialPlayback);
        Audit = false;
        ResetRows();
        History = false;
        State = "";
    }

    private void ResetRows()
    {
        _older = null;
        _pages = [];
        _retry = null;
        CanRetry = NewerAvailable = OlderAvailable = _loaded = false;
        PageLabel = "";
        Rows = [];
        Summary = null;
        OnPropertyChanged(nameof(Empty));
    }

    private void Stop()
    {
        var stream = _stream;
        _stream = null;
        stream?.Cancel();
        stream?.Dispose();
    }

    public Task SetAsync(LogFilter filter)
    {
        if (!Ready || _filter == filter)
        {
            return Task.CompletedTask;
        }
        _filter = filter;
        Audit = filter.Audit;
        return RefreshAsync();
    }

    public Task ReconnectAsync() => RefreshAsync();

    protected override async Task ReadAsync(AdminActor actor, CancellationToken token)
    {
        Stop();
        ResetRows();
        State = "connecting";
        History = false;
        _stream = CancellationTokenSource.CreateLinkedTokenSource(token);
        var connection = _stream.Token;
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10), time);
            using var handshake = CancellationTokenSource.CreateLinkedTokenSource(connection, deadline.Token);
            var socket = await api.ConnectAsync(actor, _filter, handshake.Token);
            if (!Live(connection))
            {
                await socket.DisposeAsync();
                return;
            }
            State = "live";
            _ = ReceiveAsync(socket, connection);
        }
        catch (Exception ex) when (StreamFailure(ex) && ex is not SiloApiException { Status: 401 or 403 })
        {
            if (Live(connection))
            {
                State = "disconnected";
                Notify(AppText.Get("web.admin.logs.stream.openFailed"), error: true);
            }
        }
    }

    private static bool StreamFailure(Exception ex) =>
        LibraryErrors.IsExpected(ex) || ex is IOException or WebSocketException or InvalidOperationException;

    private async Task ReceiveAsync(IRealtimeSocket socket, CancellationToken token)
    {
        var buffer = new List<ServerLog>();
        Task? flush = null;
        await using var owned = socket;
        try
        {
            while (Live(token))
            {
                var incoming = socket.ReceiveAsync(token);
                if (flush is not null && (flush.IsCompleted || await Task.WhenAny(incoming, flush) == flush))
                {
                    Flush();
                }
                var text = await incoming;
                if (text is null || !Live(token))
                {
                    break;
                }
                var frame = JsonSerializer.Deserialize(text, ServerLogsJsonContext.Default.LogFrame);
                if (frame is { Type: "snapshot", Entries: { } entries })
                {
                    buffer.Clear();
                    flush = null;
                    Present(entries);
                }
                else if (frame is { Type: "append", Entry: { } entry } && _loaded)
                {
                    buffer.Add(entry);
                    flush ??= Task.Delay(TimeSpan.FromMilliseconds(75), time, token);
                    if (buffer.Count >= 100)
                    {
                        Flush();
                        await Task.Yield();
                    }
                }
                else if (frame?.Type == "error")
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (StreamFailure(ex))
        {
            // Server text, log attributes and the delegated ticket must never enter Granary's own log.
        }
        finally
        {
            if (Live(token))
            {
                Flush();
                State = "disconnected";
                if (socket.CloseStatus is 4001 or 4003 or 4401 or 4403)
                {
                    Deactivate();
                    Notify(LibraryErrors.Denied, error: true);
                }
                else
                {
                    Notify(AppText.Get("web.admin.logs.stream.disconnected"), error: true);
                }
            }
        }

        void Flush()
        {
            if (buffer.Count > 0 && Live(token))
            {
                Present(Append(Rows.Select(row => row.Entry), buffer));
            }
            buffer.Clear();
            flush = null;
        }
    }

    internal static IReadOnlyList<ServerLog> Append(IEnumerable<ServerLog> current, IReadOnlyList<ServerLog> appended) =>
        Valid(appended.Reverse().Concat(current)).ToArray();

    private static IEnumerable<ServerLog> Valid(IEnumerable<ServerLog> source) =>
        source.Where(entry => entry is not null && !string.IsNullOrWhiteSpace(entry.Id)).DistinctBy(entry => entry.Id).Take(100);

    private void Present(IEnumerable<ServerLog> entries)
    {
        _loaded = true;
        Rows = Valid(entries).Select(entry => new LogRow(entry)).ToArray();
        Summary = !string.IsNullOrWhiteSpace(_filter.PlaybackSession)
            ? LogSessionSummary.For(_filter.PlaybackSession.Trim(), Audit, Rows) : null;
        OnPropertyChanged(nameof(Empty));
    }

    public Task BrowseAsync() => ReadPageAsync([null]);
    public Task RetryAsync() => History ? ReadPageAsync(_retry ?? _pages) : ReconnectAsync();
    public Task OlderAsync() => OlderAvailable ? ReadPageAsync([.. _pages, _older]) : Task.CompletedTask;
    public Task NewerAsync() => NewerAvailable ? ReadPageAsync(_pages[..^1]) : Task.CompletedTask;

    private Task ReadPageAsync(string?[] pages) => ExecuteAsync(async (actor, token) =>
    {
        Stop();
        bool entering = !History;
        if (entering)
        {
            ResetRows();
            _pages = [null];
        }
        History = true;
        State = "";
        CanRetry = false;
        try
        {
            var page = await api.HistoryAsync(actor, _filter, pages[^1], token);
            if (!Live(token))
            {
                return;
            }
            _retry = null;
            _pages = pages;
            _older = page.Page is { HasMore: true } next && !pages.Contains(next.NextCursor) ? next.NextCursor : null;
            OlderAvailable = _older is not null;
            NewerAvailable = pages.Length > 1;
            PageLabel = AppText.Get("web.admin.logs.history.page", "page", pages.Length);
            Present(page.Items);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) && Live(token))
        {
            _retry = pages;
            CanRetry = true;
            throw;
        }
    }, AppText.Get("web.admin.logs.history.loadError"));
}

/// <summary>Only rows actually loaded for this playback session count. The other stream is unknown until opened.</summary>
public sealed record LogSessionSummary(string Session, string Application, string Ffmpeg, string Audit, string First, string Last, string Nodes)
{
    internal static LogSessionSummary For(string session, bool audit, IReadOnlyList<LogRow> rows)
    {
        var related = rows.Where(r => r.Playback == session).ToArray();
        var stamps = related.Select(r => r.Entry.Timestamp).OfType<DateTimeOffset>().Order().ToArray();
        string Date(int index) => stamps.Length == 0 ? "-" : DateText.DateTime(stamps[index].LocalDateTime);
        string nodes = string.Join(", ", related.Select(r => r.Entry.NodeId).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct());
        string unknown = AppText.Get("web.admin.common.diagnosticsSection.countNotLoaded");
        return new LogSessionSummary(session, audit ? unknown : AdminText.Count(related.Length),
            audit ? unknown : AdminText.Count(related.Count(r => r.Component == "ffmpeg")), audit ? AdminText.Count(related.Length) : unknown,
            Date(0), Date(stamps.Length - 1), nodes.Length > 0 ? nodes : "-");
    }
}
