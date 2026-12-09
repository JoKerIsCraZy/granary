using Granary.Core.Api.Downloads;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Downloads;

// The files and folders of the Readable folder: where a download's name goes, and what may be taken away.
public sealed partial class ReadableFolder
{
    // A name that is taken gets (2), (3) and so on; past this many, something is wrong, and the download gets none.
    private const int MaxNumber = 10_000;

    // A download's folder is <root>\<server>\acct-<account>\<profile>\<download>\, its media file in it (DownloadPaths.Folder).
    private const int FoldersAboveMedia = 5;

    // Its link, in the Readable folder of the downloads folder the download is in, so on the same drive: a movie's in Movies,
    // an episode's in its series' folder and its season's. Null when it cannot have one.
    private ReadableLink? PlanFor(StoredDownload download, string identity)
    {
        string media = download.MediaPath!;
        if (DownloadsFolderOf(media) is not { } root)
        {
            return null;
        }
        string readable = Path.Combine(root, ReadableNaming.Folder);
        var record = download.Record;
        string name;
        List<string> folders;
        if (record.SeriesId is not null)
        {
            name = ReadableNaming.Episode(record.SeasonNumber, record.EpisodeNumber, record.Title);
            if (SeriesFolder(readable, record) is not { } seriesFolder)
            {
                return null;
            }
            folders = [ReadableNaming.Series, seriesFolder];
            if (record.SeasonNumber is { } season)
            {
                folders.Add(ReadableNaming.Season(season));
            }
        }
        else
        {
            name = ReadableNaming.Movie(record.Title, YearOf(download));
            folders = [ReadableNaming.Movies];
        }
        string folder = readable;
        if (!MakeFolder(folder))
        {
            return null;
        }
        foreach (string part in folders)
        {
            folder = Path.Combine(folder, part);
            if (!MakeFolder(folder))
            {
                return null;
            }
        }
        if (FreeName(folder, name, Path.GetExtension(media), identity) is not { } path)
        {
            _logger.LogWarning("No free name was found for a download in the Readable folder");
            return null;
        }
        return new ReadableLink(record.Scope.ServerEntryId, record.Scope.AccountId, record.Scope.ProfileId, record.DownloadId, path, media,
            identity, record.SeriesId, record.Revision);
    }

    // The series' folder: the one its episodes already have in this Readable folder, or its title; (2) and on when another
    // series of the same title has that, or something of someone else's is there. An episode's year is the episode's own,
    // so a series' folder is not told apart by it.
    private string? SeriesFolder(string readable, DownloadRecord record)
    {
        string series = Path.Combine(readable, ReadableNaming.Series);
        foreach (var link in _ledger.Links)
        {
            if (link.ServerEntryId == record.Scope.ServerEntryId && link.SeriesId == record.SeriesId && FolderUnder(series, link.Path) is { } own)
            {
                return own;
            }
        }
        string title = ReadableNaming.Clean(record.SeriesTitle ?? record.Title);
        for (int number = 1; number <= MaxNumber; number++)
        {
            string candidate = number == 1 ? title : ReadableNaming.Numbered(title, number);
            string path = Path.Combine(series, candidate);
            bool taken = _ledger.Links.Any(link => (link.ServerEntryId != record.Scope.ServerEntryId || link.SeriesId != record.SeriesId)
                    && string.Equals(FolderUnder(series, link.Path), candidate, StringComparison.OrdinalIgnoreCase))
                || IsSomeoneElses(path);
            if (!taken)
            {
                return candidate;
            }
        }
        return null;
    }

    // Something at a series' folder name that is not this series': a file, a junction or symbolic link, or a folder with
    // anything in it (no listed link of the series is there, or it would have its folder already). An empty folder is free.
    private static bool IsSomeoneElses(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                return true;
            }
            return Directory.Exists(path)
                && (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) || Directory.EnumerateFileSystemEntries(path).Any());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not to be looked at: not Granary's to use.
            return true;
        }
    }

    // The first name in folder that no listed link and no file or folder has: the name, then (2), (3) and on. A name that
    // holds the download's own file already (its link, from before a list that was lost) is that one.
    private string? FreeName(string folder, string name, string extension, string identity)
    {
        for (int number = 1; number <= MaxNumber; number++)
        {
            string path = Path.Combine(folder, (number == 1 ? name : ReadableNaming.Numbered(name, number)) + extension);
            if (_ledger.Links.Any(link => SamePath(link.Path, path)) || Directory.Exists(path))
            {
                continue;
            }
            if (!File.Exists(path) || (!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) && _links.IdentityOf(path) == identity))
            {
                return path;
            }
        }
        return null;
    }

    // A folder for links: one that is there and no junction or symbolic link, or one Granary makes.
    private bool MakeFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                return !File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint);
            }
            if (File.Exists(folder))
            {
                return false;
            }
            Directory.CreateDirectory(folder);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("A folder in the Readable folder could not be made ({Failure})", DownloadLog.Failure(ex));
            return false;
        }
    }

    // True once the link is no longer there, or is not Granary's to take away: a file someone else put at its name stays, and
    // so does the only name a file has left unless that is to go too. False while it cannot be told or deleted yet (its drive
    // is away, a program holds it): a later run tries again.
    private bool TakeAway(ReadableLink link, bool evenTheLastName)
    {
        try
        {
            string? readable = DownloadsFolderOf(link.Media) is { } root ? Path.Combine(root, ReadableNaming.Folder) : null;
            if (readable is null || FolderUnder(readable, link.Path) is null)
            {
                // Not a name Granary makes: never touched, and no longer listed.
                _logger.LogInformation("A listed name is not in a Readable folder; it is left as it is");
                return true;
            }
            if (IsAway(link.Path))
            {
                // Its drive is away: the link stays listed until it is back.
                return false;
            }
            // Gone (a downloads folder that is gone took it along), or not to be told now: then it stays listed.
            if (IsThere(link.Path) is not { } there)
            {
                return false;
            }
            if (!there || PassesReparsePoint(readable, link.Path))
            {
                return true;
            }
            // Only the download's own file goes, looked at and deleted through one open file; anything else there stays.
            return _links.TryRemove(link.Path, link.Identity, evenTheLastName) != LinkRemoval.NotNow;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("A name in the Readable folder could not be taken away yet ({Failure})", DownloadLog.Failure(ex));
            return false;
        }
    }

    // A link left this folder (taken away, or never made): it and the folders above it, up to the Readable folder, are looked
    // at for being empty once the run's links are done.
    private void LeftFolderOf(ReadableLink link)
    {
        if (DownloadsFolderOf(link.Media) is { } root && Path.GetDirectoryName(link.Path) is { Length: > 0 } folder)
        {
            string readable = Path.Combine(root, ReadableNaming.Folder);
            if (FolderUnder(readable, link.Path) is not null)
            {
                _left[folder] = readable;
            }
        }
    }

    // The folders links left, and those above them up to their Readable folder: each goes once it is empty. Nothing with
    // anything in it can go (the delete is never recursive), and nothing at or behind a junction or symbolic link is touched.
    // One that cannot be looked at or deleted now is tried again later.
    private void CleanFolders()
    {
        foreach (var (start, readable) in _left.OrderByDescending(f => f.Key.Length).ToList())
        {
            if (IsAway(start))
            {
                // Its drive is away: looked at once it is back.
                continue;
            }
            bool done = true;
            try
            {
                if (!PassesReparsePoint(readable, start))
                {
                    for (string? folder = start; folder is not null && IsIn(readable, folder); folder = Path.GetDirectoryName(folder))
                    {
                        if (IsThere(folder) is not { } there)
                        {
                            done = false;
                            break;
                        }
                        if (!there)
                        {
                            continue;
                        }
                        var attributes = File.GetAttributes(folder);
                        if (!attributes.HasFlag(FileAttributes.Directory) || attributes.HasFlag(FileAttributes.ReparsePoint)
                            || Directory.EnumerateFileSystemEntries(folder).Any())
                        {
                            // Granary's links, someone's own files, or a junction put there meanwhile: it stays, and so do the
                            // folders above it.
                            break;
                        }
                        Directory.Delete(folder, recursive: false);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Something holds it, or it cannot be looked at now.
                done = false;
            }
            if (done)
            {
                _left.Remove(start);
            }
            else
            {
                _unfinished = true;
            }
        }
    }

    // Whether something is at path: true, false when nothing is (Windows says not found), null when it cannot be told, as
    // when access is denied. File.Exists says false for both.
    private static bool? IsThere(string path)
    {
        try
        {
            File.GetAttributes(path);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The drive of path is not there, as one that is not plugged in.
    private static bool IsAway(string path) => Path.GetPathRoot(path) is not { Length: > 0 } drive || !Directory.Exists(drive);

    // The film's year, as its manifest beside the media says it; null when it does not.
    private int? YearOf(StoredDownload download)
    {
        try
        {
            return OfflineManifest.Read(File.ReadAllBytes(Path.Combine(download.Folder, DownloadPaths.Manifest))).Year;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            _logger.LogInformation("A download's year could not be read ({Failure}); its name has none", DownloadLog.Failure(ex));
            return null;
        }
    }

    // The downloads folder a media file is in, five folders up; null for a path not that deep.
    private static string? DownloadsFolderOf(string media)
    {
        string? folder = media;
        for (int i = 0; i < FoldersAboveMedia && folder is not null; i++)
        {
            folder = Path.GetDirectoryName(folder);
        }
        return string.IsNullOrEmpty(folder) ? null : folder;
    }

    // The first folder below parent on path's way (Movies under Readable, a series under Series); null when path is not under
    // parent.
    private static string? FolderUnder(string parent, string path)
    {
        string relative = Path.GetRelativePath(parent, path);
        if (relative == "." || LeadsOut(relative))
        {
            return null;
        }
        int separator = relative.IndexOf(Path.DirectorySeparatorChar, StringComparison.Ordinal);
        return separator < 0 ? null : relative[..separator];
    }

    // path is the folder readable or in it.
    private static bool IsIn(string readable, string path)
    {
        string relative = Path.GetRelativePath(readable, path);
        return relative == "." || !LeadsOut(relative);
    }

    // A relative path that leaves the folder it is from: "..", one that starts with that folder, or none at all (another
    // drive). A folder whose own name starts with dots does not.
    private static bool LeadsOut(string relative) =>
        relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative);

    // A junction or symbolic link at the path or a folder on its way from the Readable folder: what is behind it is not
    // Granary's. A part of the way that is not there is none.
    private static bool PassesReparsePoint(string readable, string path)
    {
        for (string? current = path; current is not null && IsIn(readable, current); current = Path.GetDirectoryName(current))
        {
            try
            {
                if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
            }
        }
        return false;
    }
}
