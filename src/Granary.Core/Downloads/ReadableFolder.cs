using Microsoft.Extensions.Logging;

namespace Granary.Core.Downloads;

/// <summary>
/// Readable file names (Settings → Downloads, <see cref="IDownloadPreferences.ReadableNames"/>, off by default): each finished
/// download on this PC also shows under its title in <c>Readable</c> in its downloads folder, for other players
/// (docs/architecture.md, "The Readable folder"). Each name is a hard link to the media file in the download's own folder, so
/// it takes no space, and Granary's folders stay as they are. A download's link is made once it is finished and taken away
/// when it is deleted or downloaded again; turning the switch off takes every link and every folder Granary made there
/// away. One link is never taken away: that of a download still there whose media file or folder was deleted by hand. It
/// is the copy that is left, so it stays where it is and is no longer listed. A drive without hard links (FAT32, exFAT, a
/// share) gets none, and its downloads work as ever.
/// </summary>
/// <remarks>
/// Granary's own; no Silo client has it. Only two things are ever deleted. A link listed in <see cref="ReadableLedger"/>,
/// and only while the file there is still the download's: looked at and deleted through one open file
/// (<see cref="IHardLinks.TryRemove"/>), so a file someone put at the name stays. And a folder a link left, in the Readable
/// folder, only when it is empty, which a folder with someone's files in it never is. Neither through a junction or symbolic
/// link. Each run compares the downloads with that
/// list on the thread pool, one at a time, after a change of the downloads or the settings that matters to it; one that
/// left something to do (a link a player holds open, a list that could not be read) is tried again after
/// <see cref="RetryAfter"/>.
/// </remarks>
public sealed partial class ReadableFolder : IDisposable
{
    /// <summary>How long a run that left something to do waits before it tries again, also without a change.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    /// <summary>The longest wait between tries: each one that still leaves something to do waits twice as long, up to this.</summary>
    public static readonly TimeSpan MaxRetryAfter = TimeSpan.FromMinutes(15);

    private readonly DownloadStore _store;
    private readonly IDownloadPreferences _preferences;
    private readonly IHardLinks _links;
    private readonly ILogger<ReadableFolder> _logger;
    private readonly TimeProvider _time;
    private readonly ReadableLedger _ledger;
    private readonly Lock _gate = new();
    private Task _latest = Task.CompletedTask;
    private bool _queued;
    private bool _loaded;
    private bool _disposed;
    private ITimer? _retry;
    private TimeSpan _retryAfter = RetryAfter;

    // Only the runs use these, one at a time. The downloads that could not be linked are not tried again until the switch is
    // turned on again, or the next start: a drive without hard links would otherwise be tried at each change.
    private readonly HashSet<(DownloadScope Scope, string DownloadId, string Media)> _failed = [];
    private bool _wasOn;
    private bool _saidNoLinks;

    // What the last run saw of what matters here, and whether it left something to do: the store changes at every bit of a
    // download's progress, and a run that would find nothing new reads no disk. What a run left to do waits for the retry
    // (_retryDue), not for the next change: a download that plays changes the store every few seconds.
    private List<Seen>? _seen;
    private bool _unfinished;
    private volatile bool _retryDue;

    // The list changed since it was last written.
    private bool _dirty;

    // The folders links left (ReadableFolder.Files.cs, LeftFolderOf), each with its Readable folder: where to look for empty
    // ones. Not kept across a start: an empty folder then stays until a link leaves it again, and harms nothing.
    private readonly Dictionary<string, string> _left = new(StringComparer.OrdinalIgnoreCase);

    public ReadableFolder(DownloadStore store, IDownloadPreferences preferences, IHardLinks links, string ledgerPath, ILogger<ReadableFolder> logger,
        TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ledgerPath);
        _store = store;
        _preferences = preferences;
        _links = links;
        _logger = logger;
        _time = time ?? TimeProvider.System;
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
            if (_disposed)
            {
                return Task.CompletedTask;
            }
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
        lock (_gate)
        {
            _disposed = true;
            _retry?.Dispose();
            _retry = null;
        }
    }

    private void OnChanged(object? sender, EventArgs e) => _ = SyncAsync();

    private async Task RunAsync()
    {
        lock (_gate)
        {
            _queued = false;
            if (_disposed)
            {
                return;
            }
        }
        try
        {
            // Before the store has read the disk it lists no download, which would take every link away.
            await _store.LoadAsync(CancellationToken.None).ConfigureAwait(false);
            if (!_loaded)
            {
                // A list that cannot be read now is read again later: made without it, every link it names would be lost.
                if (!_ledger.Load())
                {
                    TryAgainLater();
                    return;
                }
                _loaded = true;
            }
            Run();
        }
        catch (Exception ex)
        {
            // Never the downloads' to fail: the next run does it all again, after a change or a while.
            _logger.LogWarning("The Readable folder could not be brought up to date ({Failure})", DownloadLog.Failure(ex));
            _seen = null;
            TryAgainLater();
        }
    }

    private void Run()
    {
        bool on = _preferences.ReadableNames;
        var all = _store.All;
        List<Seen> seen = [new(null, on.ToString(), DownloadState.Completed, null, 0, false, false), .. all.Select(Seen.Of)];
        if (!_retryDue && _seen is not null && _seen.SequenceEqual(seen))
        {
            return;
        }
        _retryDue = false;
        _unfinished = false;
        if (on && !_wasOn)
        {
            _failed.Clear();
            _saidNoLinks = false;
        }
        _wasOn = on;
        var downloads = new Dictionary<(DownloadScope, string), StoredDownload>();
        foreach (var download in all)
        {
            downloads.TryAdd((download.Record.Scope, download.Record.DownloadId), download);
        }
        int removed = TakeAwayOld(on, downloads);
        var made = on ? Plan(downloads.Values) : [];
        if (made.Count > 0)
        {
            // Listed before they are made: a link Granary made is never one it does not know of. A list that could not be
            // written makes none.
            if (!_ledger.Save())
            {
                made.ForEach(link => _ledger.Links.Remove(link));
                made.ForEach(LeftFolderOf);
                made = [];
                _unfinished = true;
            }
            made = [.. made.Where(Make)];
        }
        CleanFolders();
        // A list that could not be written stays to be written: the next run writes it, even when it finds nothing new.
        if (_dirty)
        {
            _dirty = !_ledger.Save();
            _unfinished |= _dirty;
        }
        if (removed > 0 || made.Count > 0)
        {
            _logger.LogInformation("Readable folder: {Made} names made, {Removed} taken away", made.Count, removed);
        }
        // What this run saw; what it left to do waits for the retry.
        _seen = seen;
        if (_unfinished)
        {
            TryAgainLater();
        }
        else
        {
            _retryAfter = RetryAfter;
        }
    }

    // The links whose download is gone, not finished or downloaded again (a new file or revision); all of them with the
    // switch off. A link of a download that keeps it but is no longer there (deleted by hand, or listed just before Granary
    // closed) leaves the list to be made again; a download whose drive is away keeps its link.
    private int TakeAwayOld(bool on, Dictionary<(DownloadScope, string), StoredDownload> downloads)
    {
        int removed = 0;
        foreach (var link in _ledger.Links.ToList())
        {
            downloads.TryGetValue((link.Scope, link.DownloadId), out var download);
            bool mediaGone = !IsAway(link.Media) && IsThere(link.Media) == false;
            if (mediaGone)
            {
                // Asked again, after the look at the disk: the run's downloads are from when it began, and a download
                // deleted in Granary since (one of a season deleted at once) lost its row before its files. Only a row
                // still there says the file went by hand.
                download = _store.Find(link.Scope, link.DownloadId);
            }
            // Still the finished download the link was made for, or one whose own folder is missing.
            bool stillIts = download is { Record.State: DownloadState.Completed } && SamePath(download.MediaPath, link.Media)
                && download.Record.Revision == link.Revision;
            bool keepsItsCopy = download is not null && (stillIts || download.FilesMissing);
            // Granary deletes a media file only with its download or to download it again, and neither is so here: it was
            // deleted by hand, as two names of one file look like a file kept twice. The link is the copy that is left,
            // also when the file only went into the Recycle Bin and so still has a name there. Never deleted then, only no
            // longer listed: it is the user's own file from now on.
            if (keepsItsCopy && mediaGone && IsThere(link.Path) == true)
            {
                _ledger.Links.Remove(link);
                _dirty = true;
                continue;
            }
            if (on && download is not null && (download.FilesMissing || (download.CanPlay && stillIts)))
            {
                if (IsThere(link.Path) != false || IsAway(link.Path))
                {
                    continue;
                }
                _ledger.Links.Remove(link);
                _dirty = true;
                continue;
            }
            if (TakeAway(link, evenTheLastName: !keepsItsCopy))
            {
                _ledger.Links.Remove(link);
                _dirty = true;
                LeftFolderOf(link);
                removed++;
            }
            else
            {
                _unfinished = true;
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
            // A file not there yet, or deleted by hand before the store saw it, is tried again later.
            if (!File.Exists(download.MediaPath))
            {
                _unfinished = true;
                continue;
            }
            // Before any folder is made: a drive that tells no file apart (FAT32, exFAT) has no hard links either. One that
            // tells its folders apart does: the file went that moment, and is tried again later.
            if (_links.IdentityOf(download.MediaPath!) is not { } identity)
            {
                if (_links.IdentityOf(download.Folder) is not null)
                {
                    _unfinished = true;
                    continue;
                }
                _failed.Add((download.Record.Scope, download.Record.DownloadId, download.MediaPath!));
                if (!_saidNoLinks)
                {
                    _saidNoLinks = true;
                    _logger.LogWarning("A downloads folder has no hard links; its downloads stay in their own folders");
                }
                continue;
            }
            if (PlanFor(download, identity) is { } link)
            {
                _ledger.Links.Add(link);
                _dirty = true;
                planned.Add(link);
            }
            else
            {
                // A folder that could not be made or a file that could not be read now: tried again later.
                _unfinished = true;
            }
        }
        return planned;
    }

    private bool Make(ReadableLink link)
    {
        int error;
        try
        {
            // The download's own file there already: a link Granary made before its list was lost, taken back.
            if (File.Exists(link.Path) && _links.IdentityOf(link.Path) == link.Identity)
            {
                return true;
            }
            if (_links.TryCreate(link.Path, link.Media, out error))
            {
                // The file the link names now, in case the media file was replaced in between.
                if (_links.IdentityOf(link.Path) is { } made && made != link.Identity)
                {
                    _ledger.Links[_ledger.Links.IndexOf(link)] = link with { Identity = made };
                }
                return true;
            }
        }
        catch (Exception ex)
        {
            // Listed, but not made: never left in the list as if it were.
            error = ex.HResult;
        }
        _ledger.Links.Remove(link);
        _dirty = true;
        LeftFolderOf(link);
        if (NoHardLinksHere(error))
        {
            _failed.Add((link.Scope, link.DownloadId, link.Media));
            _logger.LogWarning("A download could not be linked in the Readable folder (error {Error}); it stays in its own folder", error);
        }
        else
        {
            _unfinished = true;
            _logger.LogWarning("A download could not be linked in the Readable folder yet (error {Error}); it is tried again later", error);
        }
        return false;
    }

    // Errors that say this drive takes no such link, so trying again changes nothing until the switch is turned on again:
    // ERROR_INVALID_FUNCTION (FAT32, exFAT), ERROR_NOT_SAME_DEVICE, ERROR_NOT_SUPPORTED, ERROR_TOO_MANY_LINKS.
    private static bool NoHardLinksHere(int error) => error is 1 or 17 or 50 or 1142;

    // One run after a while, also without a change; a later one replaces an earlier one, and each waits longer.
    private void TryAgainLater()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _retry?.Dispose();
            _retry = _time.CreateTimer(_ =>
            {
                _retryDue = true;
                _ = SyncAsync();
            }, null, _retryAfter, Timeout.InfiniteTimeSpan);
            _retryAfter = TimeSpan.FromTicks(Math.Min(_retryAfter.Ticks * 2, MaxRetryAfter.Ticks));
        }
    }

    private static bool SamePath(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // A download as far as its name in the Readable folder goes.
    private sealed record Seen(DownloadScope? Scope, string Id, DownloadState State, string? Media, long Revision, bool FilesMissing,
        bool MediaMissing)
    {
        public static Seen Of(StoredDownload d) =>
            new(d.Record.Scope, d.Record.DownloadId, d.Record.State, d.MediaPath, d.Record.Revision, d.FilesMissing, d.MediaMissing);
    }
}
