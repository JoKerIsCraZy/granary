using System.Text.Json;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Auth;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>Each tab owns its filters, cursor and checked rows. The nested copy list has a separate cursor.</summary>
public sealed partial class AdminDownloadsViewModel(ISessionManager session, IUiDispatcher ui, AdminDownloadsApi api)
    : AdminPageModel(session, ui)
{
    private readonly HashSet<string> _cursors = new(StringComparer.Ordinal);
    private readonly HashSet<string> _entryCursors = new(StringComparer.Ordinal);
    private readonly HashSet<string> _chosen = new(StringComparer.Ordinal);
    private object _visitIdentity = new();
    private string? _next;
    private string? _nextEntry;

    public DownloadQuery Query { get; private set; } = new("storage");
    public DownloadStorage? Storage { get; private set; }
    public AdminDownloadPreparationList Jobs { get; private set; } = new();
    public bool QueueKnown { get; private set; }
    public IReadOnlyList<PreparedFile> Files { get; private set; } = [];
    public IReadOnlyList<CopyDevice> Devices { get; private set; } = [];
    public IReadOnlyList<StorageEvent> History { get; private set; } = [];
    public IReadOnlyList<CopyEntry> Entries { get; private set; } = [];
    public IReadOnlyList<string> LogLines { get; private set; } = [];
    public CopyDevice? Expanded { get; private set; }
    public DownloadNode? Editing { get; private set; }
    public bool HasMore => _next is not null;
    public bool HasMoreEntries => _nextEntry is not null;
    public IReadOnlySet<string> Chosen => _chosen;
    public IReadOnlyList<PreparedFile> SelectedFiles => Files.Where(row => _chosen.Contains(row.Id)).ToArray();
    public IReadOnlyList<CopyEntry> SelectedEntries => Entries.Where(row => _chosen.Contains(row.Id)).ToArray();
    public IReadOnlyList<AdminDownloadPreparation> VisibleJobs =>
        Jobs.Items.Where(job => DownloadPreparationText.Matches(job, Query)).ToArray();
    public IReadOnlyList<AdminDownloadPreparation> SelectedJobs => VisibleJobs.Where(row => _chosen.Contains(row.Id)).ToArray();

    protected override void Clear()
    {
        _visitIdentity = new();
        Query = new("storage");
        Storage = null;
        Jobs = new();
        QueueKnown = false;
        ResetTab();
    }

    private void ResetTab()
    {
        _cursors.Clear();
        _next = null;
        Editing = null;
        Files = [];
        Devices = [];
        History = [];
        LogLines = [];
        Collapse();
    }

    private void Collapse()
    {
        Expanded = null;
        _entryCursors.Clear();
        _nextEntry = null;
        Entries = [];
        _chosen.Clear();
    }

    protected override async Task ReadAsync(AdminActor actor, CancellationToken token)
    {
        ResetTab();
        Storage = null;
        try
        {
            var data = await api.StorageAsync(actor, token);
            if (!Live(token))
            {
                return;
            }
            if (data.Locations is null || data.Locations.Any(l => l is null || !Id(l.Key))
                || data.Locations.DistinctBy(l => l.Key).Count() != data.Locations.Count)
            {
                throw new JsonException();
            }
            Storage = data;
        }
        catch (Exception ex) when (Query.Tab != "storage" && Optional(ex) && Live(token))
        {
            // A missing location filter must not block device revocation or queue management.
        }

        Jobs = new();
        QueueKnown = false;
        try
        {
            await ReadQueueAsync(actor, token);
        }
        catch (Exception ex) when (Query.Tab != "preparation" && Optional(ex) && Live(token))
        {
            // Queue badges are optional on servers without the preparation API.
        }
        if (Live(token))
        {
            await LoadPageAsync(actor, token);
        }
    }

    private static bool Optional(Exception ex) => LibraryErrors.IsExpected(ex) && ex is not SiloApiException { Status: 401 or 403 };
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value is not ("." or "..");
    private static bool Identified(CopyDevice row) => Id(row.UserId) && Id(row.ProfileId) && Id(row.DeviceId);

    private async Task ReadQueueAsync(AdminActor actor, CancellationToken token)
    {
        var jobs = await api.JobsAsync(actor, token);
        if (!Live(token))
        {
            return;
        }
        if (jobs.Items.Any(j => j is null || !Id(j.Id) || j.Requesters.Any(r => r is null))
            || jobs.Items.DistinctBy(j => j.Id).Count() != jobs.Items.Count)
        {
            throw new JsonException();
        }
        Jobs = jobs with { Items = jobs.Items.Select(j => j with { VisitIdentity = _visitIdentity }).ToArray() };
        QueueKnown = true;
        if (Query.Tab == "preparation")
        {
            _chosen.IntersectWith(VisibleJobs.Select(j => j.Id));
        }
    }

    public Task OpenAsync(DownloadQuery query) => ExecuteAsync(async (actor, token) =>
    {
        bool same = query.Tab == Query.Tab;
        Query = query;
        if (!same || query.Tab == "storage")
        {
            await ReadAsync(actor, token);
        }
        else
        {
            ResetTab();
            await LoadPageAsync(actor, token);
        }
    });

    public Task RefreshSearchAsync(string? search) => ExecuteAsync(async (actor, token) =>
    {
        if (search is not null)
        {
            Query = Query with { Search = search.Trim() };
        }
        await ReadAsync(actor, token);
    });

    public AdminDownloadPreparation? Resolve(AdminDownloadPreparation snapshot) =>
        ReferenceEquals(snapshot.VisitIdentity, _visitIdentity) && Query.Tab == "preparation"
            ? Jobs.Items.FirstOrDefault(job => job.Id == snapshot.Id && job.StartedAt == snapshot.StartedAt)
            : null;

    public Task RefreshQueueAsync() => ExecuteAsync(ReadQueueAsync);

    // The indicator receives the server's progress events. Never install an unrelated actor's list or an old attempt.
    public bool ApplyProgress(AdminDownloadPreparationList readings)
    {
        if (!Ready || Query.Tab != "preparation" || Server is null)
        {
            return false;
        }
        bool changed = false;
        var items = Jobs.Items.ToArray();
        for (int i = 0; i < items.Length; i++)
        {
            var job = items[i];
            if (!job.IsRunning)
            {
                continue;
            }
            var newer = readings.Items.FirstOrDefault(j => j is not null && j.Id == job.Id && j.IsRunning && j.StartedAt == job.StartedAt);
            if (newer?.Progress is { UpdatedAt: { } stamp } progress && stamp > (job.Progress?.UpdatedAt ?? DateTimeOffset.MinValue))
            {
                items[i] = job with { Progress = progress };
                changed = true;
            }
        }
        if (changed)
        {
            Jobs = Jobs with { Items = items };
        }
        return changed;
    }

    public Task MoreAsync() => HasMore ? ExecuteAsync(LoadPageAsync) : Task.CompletedTask;

    private async Task LoadPageAsync(AdminActor actor, CancellationToken token)
    {
        switch (Query.Tab)
        {
            case "files":
                var files = await api.FilesAsync(actor, Query, _next, token);
                if (!Live(token))
                {
                    return;
                }
                Files = Append(Files, files, row => Id(row.Id), row => row.Id);
                break;
            case "devices":
                var devices = await api.DevicesAsync(actor, Query, _next, token);
                if (!Live(token))
                {
                    return;
                }
                Devices = Append(Devices, devices, Identified, row => row.Identity);
                break;
            case "history":
                var events = await api.HistoryAsync(actor, Query, _next, token);
                if (!Live(token))
                {
                    return;
                }
                History = Append(History, events, row => Id(row.Id), row => row.Id);
                break;
        }
    }

    private IReadOnlyList<T> Append<T, TKey>(IReadOnlyList<T> first, DownloadPage<T> page, Func<T, bool> valid, Func<T, TKey> key)
    {
        if (page.Items is null || page.Items.Any(row => row is null || !valid(row)))
        {
            throw new JsonException();
        }
        _next = AdminDownloadsApi.Next(page.Page, _cursors);
        return first.Concat(page.Items).DistinctBy(key).ToArray();
    }

    public Task ExpandAsync(CopyDevice row) => ExecuteAsync(async (actor, token) =>
    {
        if (!Devices.Any(item => ReferenceEquals(item, row)))
        {
            return;
        }
        bool closing = ReferenceEquals(Expanded, row);
        Collapse();
        if (!closing)
        {
            await LoadEntriesAsync(actor, row, token);
        }
    });

    public Task MoreEntriesAsync() => Expanded is { } row && HasMoreEntries
        ? ExecuteAsync((actor, token) => LoadEntriesAsync(actor, row, token)) : Task.CompletedTask;

    private async Task LoadEntriesAsync(AdminActor actor, CopyDevice device, CancellationToken token)
    {
        var page = await api.EntriesAsync(actor, device, _nextEntry, token);
        if (!Live(token))
        {
            return;
        }
        if (page.Items is null || page.Items.Any(e => e is null || !Id(e.Id) || (e.UserId, e.ProfileId, e.DeviceId) != device.Identity))
        {
            throw new JsonException();
        }
        _nextEntry = AdminDownloadsApi.Next(page.Page, _entryCursors);
        Expanded = device;
        Entries = Entries.Concat(page.Items).DistinctBy(e => e.Id).ToArray();
    }

    private IEnumerable<string> Selectable() => Query.Tab switch
    {
        "preparation" => VisibleJobs.Select(j => j.Id),
        "files" => Files.Where(f => f.Deletable).Select(f => f.Id),
        "devices" => Entries.Where(row => row.Status != "revoked").Select(row => row.Id),
        _ => [],
    };

    public void Select(string id, bool chosen)
    {
        if (!Ready)
        {
            return;
        }
        if (!chosen)
        {
            _chosen.Remove(id);
        }
        else if (Selectable().Contains(id))
        {
            _chosen.Add(id);
        }
    }

    public void SelectAll(bool chosen)
    {
        if (!Ready)
        {
            return;
        }
        _chosen.Clear();
        if (chosen)
        {
            _chosen.UnionWith(Selectable());
        }
    }

    public Task LogsAsync(AdminDownloadPreparation job) => ExecuteAsync(async (actor, token) =>
    {
        LogLines = [];
        if (!Id(job.LogSessionId) || Resolve(job)?.LogSessionId != job.LogSessionId)
        {
            return;
        }
        var logs = await api.LogsAsync(actor, job.LogSessionId!, token);
        if (!Live(token))
        {
            return;
        }
        LogLines = (logs.Items ?? throw new JsonException()).Where(row => row is not null).Select(row =>
            Attribute(row.Attrs, "ffmpeg_line") ?? Attribute(row.Attrs, "ffmpeg_event") ?? row.Message ?? "").Reverse().ToArray();

        static string? Attribute(JsonElement attrs, string name) => attrs.ValueKind == JsonValueKind.Object
            && attrs.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    });
}
