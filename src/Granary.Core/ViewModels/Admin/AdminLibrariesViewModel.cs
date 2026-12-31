using System.Globalization;
using System.Text.Json;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Api.Catalog;
using Granary.Core.Auth;
using Granary.Core.Texts;
using static Granary.Core.Api.Admin.AdminLibrariesApi;

namespace Granary.Core.ViewModels.Admin;

/// <summary>One administrator visit. The server supplies the scan queue only through the existing scans channel.</summary>
public sealed partial class AdminLibrariesViewModel(ISessionManager session, IUiDispatcher ui, AdminLibrariesApi api)
    : AdminPageModel(session, ui)
{
    private readonly HashSet<string> _jobCursors = new(StringComparer.Ordinal);
    private string? _nextJob;
    private bool _loadedHistory;
    private bool _jobsUnsupported;
    public bool DirectoryLoaded { get; private set; }
    private IReadOnlyList<LibraryMonitor> _monitors = [];
    private IReadOnlyList<LibraryPreviews> _previews = [];

    public IReadOnlyList<ManagedLibrary> Libraries { get; private set; } = [];
    private IReadOnlyList<AdminScanRun> _lastKnown = [];
    public bool DirectoryStale { get; private set; }
    public bool ScansComplete { get; private set; }
    public IReadOnlyList<AdminScanRun> Scans { get; private set; } = [];
    public IReadOnlyList<LibraryJob> Jobs { get; private set; } = [];
    public LibrarySupport? Support { get; private set; }
    public bool? MonitoringEnabled { get; private set; }
    public bool MoreJobs => _nextJob is not null;
    public bool JobsAvailable { get; private set; }
    public LibraryMount? Mount { get; private set; }
    public LibraryMonitor? Monitor(string id) => _monitors.FirstOrDefault(row => row.LibraryId == id);
    public LibraryPreviews? Previews(string id) => _previews.FirstOrDefault(row => row.LibraryId == id);
    public IEnumerable<AdminScanRun> ScansFor(string id) => Scans.Where(s => s.LibraryId.ToString(CultureInfo.InvariantCulture) == id);
    public static bool Running(LibraryJob job) => job.State is "queued" or "running" && !job.Terminal;
    public LibraryJob? ActiveJob(string id) => Jobs.FirstOrDefault(j => j.Owner == id && Running(j));
    public long ActiveCount => Scans.Count + Jobs.LongCount(Running);
    public static double? Percent(AdminScanRun scan) => scan.Result is { TotalFiles: > 0 } result
        ? Math.Clamp(100d * result.FilesProcessed / result.TotalFiles, 0, 100) : null;

    private static string Text(string suffix) => AppText.Get($"web.admin.libraries.toast.{suffix}");
    private static bool Current<T>(IReadOnlyList<T> list, T item) where T : class => list.Any(row => ReferenceEquals(row, item));
    private bool Listed(ManagedLibrary row) => Ready && Current(Libraries, row);
    private static bool Expected(Exception ex) => LibraryErrors.IsExpected(ex) && ex is not SiloApiException { Status: 401 or 403 };

    private static async Task<T?> OptionalAsync<T>(Task<T> read, CancellationToken token) where T : class
    {
        try
        {
            return await read;
        }
        catch (Exception ex) when (!token.IsCancellationRequested && Expected(ex))
        {
            // Some releases do not offer every badge. Failure of one badge must not hide the library list.
            return null;
        }
    }

    private static string? Cursor(PageInfo? page, HashSet<string> cursors)
    {
        if (page is not { HasMore: true })
        {
            return null;
        }
        if (string.IsNullOrWhiteSpace(page.NextCursor) || !cursors.Add(page.NextCursor))
        {
            throw new JsonException();
        }
        return page.NextCursor;
    }

    protected override void Clear()
    {
        Libraries = [];
        DirectoryLoaded = false;
        _loadedHistory = false;
        _jobsUnsupported = false;
        Jobs = [];
        _nextJob = null;
        _jobCursors.Clear();
        JobsAvailable = false;
        _previews = [];
        _monitors = [];
        Support = null;
        MonitoringEnabled = null;
        Mount = null;
        Scans = [];
        ScansComplete = false;
        DirectoryStale = false;
        _lastKnown = [];
        ClearEditor();
        ClearHealth();
    }

    private static void Validate(ManagedLibrary? library)
    {
        if (library is null || !Valid(library.Id) || string.IsNullOrWhiteSpace(library.Type) || library.Name is null ||
            library.Paths is null || library.Paths.Any(p => p is null) || library.TrailerKinds is null || library.TrailerKinds.Any(k => k is null))
        {
            throw new JsonException();
        }
    }

    private async Task DirectoryAsync(AdminActor a, CancellationToken token)
    {
        var result = await api.ListAsync(a, token);
        if (!Live(token))
        {
            return;
        }
        foreach (var library in result.Items ?? throw new JsonException())
        {
            Validate(library);
        }
        if (result.Items.DistinctBy(l => l.Id).Count() != result.Items.Count)
        {
            throw new JsonException();
        }
        Libraries = result.Items.OrderBy(l => l.SortOrder).ToArray();
        DirectoryLoaded = true;
        DirectoryStale = false;
        Mount = null;
    }

    protected override async Task ReadAsync(AdminActor actor, CancellationToken token)
    {
        await DirectoryAsync(actor, token);
        if (!Live(token))
        {
            return;
        }

        var capabilities = OptionalAsync(api.SupportAsync(actor, token), token);
        var monitoring = OptionalAsync(api.MonitoringAsync(actor, token), token);
        var previews = OptionalAsync(api.PreviewsAsync(actor, token), token);
        _jobsUnsupported = false;
        var jobs = FirstJobsAsync(actor, token);
        var queues = OptionalAsync(api.QueuesAsync(actor, token), token);
        var unmatched = OptionalAsync(api.HealthAsync(actor, new("unmatched-items"), null, token), token);
        await Task.WhenAll(capabilities, monitoring, previews, jobs, queues, unmatched);
        if (!Live(token))
        {
            return;
        }

        Support = await capabilities;
        var watch = await monitoring;
        MonitoringEnabled = watch?.ServerEnabled;
        _monitors = (watch?.Libraries ?? []).Where(row => row is not null).ToArray();
        _previews = ((await previews)?.Items ?? []).Where(row => row is not null).ToArray();
        JobsAvailable = await jobs is not null;
        if (await jobs is { } page)
        {
            SetJobs(page, true);
        }
        else
        {
            Jobs = [];
            _nextJob = null;
        }
        SetQueues(await queues);
        Unmatched = (await unmatched)?.Total;
        ClearEditor();
    }

    public void ApplyScans(IEnumerable<AdminScanRun>? latest, bool mayBeMore = false)
    {
        if (!Active || Server is null)
        {
            return;
        }
        ScansComplete = latest is not null && !mayBeMore;
        Scans = (latest ?? []).Where(scan => scan is { IsActive: true }).ToArray();
        if (latest is not null)
        {
            DirectoryStale |= _lastKnown.Any(scan => !Scans.Any(row => row.Id == scan.Id));
            _lastKnown = Scans;
        }
    }

    private async Task<LibraryPageResult<LibraryJob>?> FirstJobsAsync(AdminActor actor, CancellationToken token)
    {
        try
        {
            return await api.JobsAsync(actor, null, token);
        }
        catch (Exception ex) when (Live(token) && Expected(ex))
        {
            // Only an explicit "not supported" response suppresses polling until a manual refresh.
            _jobsUnsupported = ex is SiloApiException { Status: 404 or 405 or 501 };
            return null;
        }
    }

    private void SetJobs(LibraryPageResult<LibraryJob> page, bool first)
    {
        if (page.Items is null || page.Items.Any(job => job is null || !Valid(job.Id) || job.Kind != "library_refresh"))
        {
            throw new JsonException();
        }
        if (first)
        {
            _jobCursors.Clear();
        }
        _nextJob = Cursor(page.Page, _jobCursors);
        _loadedHistory = !first;
        Jobs = (first ? page.Items : Jobs.Concat(page.Items)).DistinctBy(job => job.Id).ToArray();
        JobsAvailable = true;
    }

    public Task MoreJobsAsync() => MoreJobs ? ExecuteAsync(async (a, token) =>
    {
        var page = await api.JobsAsync(a, _nextJob, token);
        if (Live(token))
        {
            SetJobs(page, false);
        }
    }) : Task.CompletedTask;

    // The first page changes as jobs arrive. Keep the continuation for already opened pages and
    // fetch only retained active jobs by ID: a completed job must stop blocking a new refresh.
    public Task PollJobsAsync() => _jobsUnsupported ? Task.CompletedTask : ExecuteAsync(async (a, token) =>
    {
        var first = await FirstJobsAsync(a, token);
        if (!Live(token) || first?.Items is null || first.Items.Any(j => j is null || !Valid(j.Id) || j.Kind != "library_refresh"))
        {
            return;
        }
        var known = Jobs.ToDictionary(job => job.Id, StringComparer.Ordinal);
        var current = new List<LibraryJob>();
        foreach (var job in first.Items.DistinctBy(job => job.Id))
        {
            current.Add(known.Remove(job.Id, out var previous) ? WithOwner(job, previous) : job);
        }
        foreach (var retained in known.Values)
        {
            if (!Running(retained))
            {
                if (_loadedHistory)
                {
                    current.Add(retained);
                }
                continue;
            }
            LibraryJob fresh;
            try
            {
                fresh = await api.JobAsync(a, retained.Id, token);
            }
            catch (SiloApiException ex) when (ex.Status == 404 && Live(token))
            {
                // Silo pruned this job. Don't keep an invisible operation running forever.
                continue;
            }
            catch (Exception ex) when (Expected(ex) && Live(token))
            {
                current.Add(retained);
                continue;
            }
            if (!Live(token))
            {
                return;
            }
            current.Add(fresh is { Kind: "library_refresh" } && fresh.Id == retained.Id ? WithOwner(fresh, retained) : retained);
        }
        if (!Live(token))
        {
            return;
        }
        if (!_loadedHistory)
        {
            _jobCursors.Clear();
            _nextJob = Cursor(first.Page, _jobCursors);
        }
        Jobs = current;
        JobsAvailable = true;
    });

    private static LibraryJob WithOwner(LibraryJob job, LibraryJob previous) => job with
    {
        LibraryId = job.Owner ?? previous.Owner,
        LibraryName = job.LibraryName ?? previous.LibraryName,
    };

    public Task MoveAsync(ManagedLibrary row, int index)
    {
        if (!Listed(row) || index < 0 || index >= Libraries.Count || ReferenceEquals(Libraries[index], row))
        {
            return Task.CompletedTask;
        }
        var ordered = Libraries.ToList();
        ordered.Remove(row);
        ordered.Insert(index, row);
        return ExecuteAsync(async (a, token) =>
        {
            await api.ReorderAsync(a, ordered, token);
            if (Live(token))
            {
                Libraries = ordered.Select((library, i) => library with { SortOrder = i }).ToArray();
            }
        }, Text("reorderFailed"));
    }

    public Task ScanAllAsync() => !ScansComplete ? Task.CompletedTask : ExecuteAsync(async (a, token) =>
    {
        var task = await api.ScanAllAsync(a, token);
        if (task.Key != "scan_libraries")
        {
            throw new JsonException();
        }
        if (Live(token))
        {
            Notify(Text("scanAllStarted"));
        }
    }, Text("scanFailed"));

    public Task ScanAsync(ManagedLibrary row, bool cancel)
    {
        if (!Listed(row) || (!cancel && !ScansComplete) || cancel != ScansFor(row.Id).Any())
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (a, token) =>
        {
            var response = await api.ScanAsync(a, row.Id, cancel, token);
            if (response.LibraryId != row.Id || (!cancel && response.Status != "accepted"))
            {
                throw new JsonException();
            }
            if (Live(token))
            {
                Notify(cancel ? AppText.Get("web.common.scans.cancelRequested") : AppText.Get("web.common.scans.fullIngestStarted"));
            }
        }, cancel ? AppText.Get("web.common.scans.cancelFailed") : AppText.Get("web.common.scans.scanFailed"));
    }

    public Task CheckMountAsync(ManagedLibrary row) => !Listed(row) ? Task.CompletedTask : ExecuteAsync(async (a, token) =>
    {
        Mount = null;
        var result = await api.CheckAsync(a, row.Id, token);
        if (!Live(token))
        {
            return;
        }
        if (result.LibraryId != row.Id || result.Roots is null || result.Roots.Any(r => r is null))
        {
            throw new JsonException();
        }
        Mount = result;
        Notify(Text(result.Healthy ? "mountCheckPassed" : "mountCheckUnreachable"), !result.Healthy);
    }, Text("mountCheckFailed"));

    public Task ConfirmCleanupAsync(ManagedLibrary row) => !Listed(row) || !row.CanClean ? Task.CompletedTask : ExecuteAsync(async (a, token) =>
    {
        await api.CleanupAsync(a, row.Id, token);
        if (Live(token))
        {
            Notify(Text("cleanupConfirmed"));
        }
    }, Text("cleanupConfirmFailed"));

    public Task RefreshMetadataAsync(ManagedLibrary row, string mode)
    {
        if (!Listed(row) || mode is not ("quick" or "full") || ActiveJob(row.Id) is not null)
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (a, token) =>
        {
            var job = await api.RefreshAsync(a, row.Id, mode, token);
            if (!Live(token))
            {
                return;
            }
            if (!Valid(job.Id) || job.Kind != "library_refresh" || (job.Owner is not null && job.Owner != row.Id))
            {
                throw new JsonException();
            }
            Jobs = new[] { job with { LibraryId = row.Id, LibraryName = row.Name } }.Concat(Jobs).DistinctBy(j => j.Id).ToArray();
            Notify(Text(mode == "quick" ? "refreshQueued" : "fullRefreshQueued"));
        }, Text("refreshFailed"));
    }

    public Task CancelAsync(LibraryJob job)
    {
        if (!Ready || !Current(Jobs, job) || !job.Cancelable || !Running(job))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (a, token) =>
        {
            var result = await api.CancelJobAsync(a, job.Id, token);
            if (!Live(token))
            {
                return;
            }
            if (result.Id != job.Id || result.Kind != job.Kind)
            {
                throw new JsonException();
            }
            Jobs = Jobs.Select(j => j.Id == job.Id ? result with { LibraryId = job.Owner, LibraryName = job.LibraryName } : j).ToArray();
            Notify(Text("cancellationRequested"));
        }, Text("cancelJobFailed"));
    }

    public Task DeleteAsync(ManagedLibrary row) => !Listed(row) ? Task.CompletedTask : ExecuteAsync(async (a, token) =>
    {
        var job = await api.DeleteAsync(a, row.Id, token);
        if (!Live(token))
        {
            return;
        }
        if (!Valid(job.Id))
        {
            throw new JsonException();
        }
        Libraries = Libraries.Where(item => item.Id != row.Id).ToArray();
        if (Mount?.LibraryId == row.Id)
        {
            Mount = null;
        }
        Notify(Text("deletionStarted"));
    }, Text("deleteFailed"));
}
