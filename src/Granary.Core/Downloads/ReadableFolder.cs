using Microsoft.Extensions.Logging;

namespace Granary.Core.Downloads;

/// <summary>
/// Readable file names (Settings → Downloads, <see cref="IDownloadPreferences.ReadableNames"/>, off by default): each finished
/// download on this PC also shows under its title in <c>Readable</c> in its downloads folder, for other players
/// (docs/architecture.md, "The Readable folder"). Each name is a hard link to the media file in the download's own folder, so
/// it takes no space, and Granary's folders stay as they are. A download's link is made once it is finished and taken away
/// when it is deleted, downloaded again or its media file is deleted by hand; turning the switch off takes every link and
/// every folder Granary made there away. A drive without hard links (FAT32, exFAT, a share) gets none, and its downloads
/// work as ever.
/// </summary>
/// <remarks>
/// Granary's own; no Silo client has it. Every link and folder made is listed in <see cref="ReadableLedger"/>, and only those
/// are ever deleted: a link only while the file there is still the download's (<see cref="IHardLinks.IdentityOf"/>), a
/// folder only once it is empty, and never through a junction or symbolic link. Each run compares the downloads with that
/// list on the thread pool, one at a time, after a change of the downloads or the settings.
/// </remarks>
public sealed partial class ReadableFolder : IDisposable
{
    private readonly DownloadStore _store;
    private readonly IDownloadPreferences _preferences;
    private readonly IHardLinks _links;
    private readonly ILogger<ReadableFolder> _logger;
    private readonly ReadableLedger _ledger;
    private readonly Lock _gate = new();
    private Task _latest = Task.CompletedTask;
    private bool _queued;
    private bool _loaded;

    // Only the runs use these, one at a time. The downloads that could not be linked are not tried again until the switch is
    // turned on again, or the next start: a drive without hard links would otherwise be tried at each change.
    private readonly HashSet<(DownloadScope Scope, string DownloadId, string Media)> _failed = [];
    private bool _wasOn;

    public ReadableFolder(DownloadStore store, IDownloadPreferences preferences, IHardLinks links, string ledgerPath, ILogger<ReadableFolder> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ledgerPath);
        _store = store;
        _preferences = preferences;
        _links = links;
        _logger = logger;
        _ledger = new ReadableLedger(Path.GetFullPath(ledgerPath), logger);
    }

    /// <summary><c>readable-names.json</c> in the data folder.</summary>
    public static string DefaultLedgerPath => Path.Combine(AppPaths.DataDirectory, "readable-names.json");

    /// <summary>Follows the downloads and the settings from now on, and brings the folder up to date once.</summary>
    public void Start()
    {
        _store.Changed += OnChanged;
        _preferences.Changed += OnChanged;
        _ = SyncAsync();
    }

    /// <summary>A run that sees the downloads and the settings as they are now; done once it is. It never fails.</summary>
    public Task SyncAsync()
    {
        lock (_gate)
        {
            // A run that has not started yet will see this change too.
            if (_queued)
            {
                return _latest;
            }
            _queued = true;
            return _latest = _latest.ContinueWith(_ => RunAsync(), CancellationToken.None, TaskContinuationOptions.DenyChildAttach,
                TaskScheduler.Default).Unwrap();
        }
    }

    public void Dispose()
    {
        _store.Changed -= OnChanged;
        _preferences.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, EventArgs e) => _ = SyncAsync();

    private async Task RunAsync()
    {
        lock (_gate)
        {
            _queued = false;
        }
        try
        {
            // Before the store has read the disk it lists no download, which would take every link away.
            await _store.LoadAsync(CancellationToken.None).ConfigureAwait(false);
            if (!_loaded)
            {
                _ledger.Load();
                _loaded = true;
            }
            Run();
        }
        catch (Exception ex)
        {
            // Never the downloads' to fail: the next change tries again.
            _logger.LogWarning("The Readable folder could not be brought up to date ({Failure})", DownloadLog.Failure(ex));
        }
    }

    private void Run()
    {
        bool on = _preferences.ReadableNames;
        if (on && !_wasOn)
        {
            _failed.Clear();
        }
        _wasOn = on;
        var downloads = new Dictionary<(DownloadScope, string), StoredDownload>();
        foreach (var download in _store.All)
        {
            downloads.TryAdd((download.Record.Scope, download.Record.DownloadId), download);
        }
        int removed = TakeAwayOld(on, downloads);
        var made = on ? Plan(downloads.Values) : [];
        if (made.Count > 0)
        {
            // Listed before they are made: a link Granary made is never one it does not know of.
            _ledger.Save();
            made = [.. made.Where(Make)];
        }
        bool foldersChanged = CleanFolders();
        if (removed > 0 || made.Count > 0 || foldersChanged)
        {
            _ledger.Save();
            _logger.LogInformation("Readable folder: {Made} names made, {Removed} taken away", made.Count, removed);
        }
    }

    // The links whose download is gone, not finished, downloaded again or without its media file; all of them with the switch
    // off. A download whose drive is away keeps its link.
    private int TakeAwayOld(bool on, Dictionary<(DownloadScope, string), StoredDownload> downloads)
    {
        int removed = 0;
        foreach (var link in _ledger.Links.ToList())
        {
            if (on && downloads.TryGetValue((link.Scope, link.DownloadId), out var download)
                && (download.FilesMissing || (download.CanPlay && SamePath(download.MediaPath, link.Media))))
            {
                continue;
            }
            if (TakeAway(link))
            {
                _ledger.Links.Remove(link);
                removed++;
            }
        }
        return removed;
    }

    // A name for each finished download that has none yet, with the folders it goes in.
    private List<ReadableLink> Plan(IEnumerable<StoredDownload> downloads)
    {
        var known = _ledger.Links.Select(l => (l.Scope, l.DownloadId)).ToHashSet();
        List<ReadableLink> planned = [];
        foreach (var download in downloads)
        {
            if (!download.CanPlay || known.Contains((download.Record.Scope, download.Record.DownloadId))
                || _failed.Contains((download.Record.Scope, download.Record.DownloadId, download.MediaPath!)))
            {
                continue;
            }
            // A file not there yet, or deleted by hand before the store saw it, is tried again with the next change.
            if (!File.Exists(download.MediaPath))
            {
                continue;
            }
            if (PlanFor(download) is { } link)
            {
                _ledger.Links.Add(link);
                planned.Add(link);
            }
            else
            {
                _failed.Add((download.Record.Scope, download.Record.DownloadId, download.MediaPath!));
            }
        }
        return planned;
    }

    private bool Make(ReadableLink link)
    {
        if (_links.TryCreate(link.Path, link.Media, out int error))
        {
            return true;
        }
        _ledger.Links.Remove(link);
        _failed.Add((link.Scope, link.DownloadId, link.Media));
        // Error 1 (ERROR_INVALID_FUNCTION) is a file system without hard links, 17 another drive, 5 no access.
        _logger.LogWarning("A download could not be linked in the Readable folder (error {Error}); it stays in its own folder", error);
        return false;
    }

    private static bool SamePath(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
