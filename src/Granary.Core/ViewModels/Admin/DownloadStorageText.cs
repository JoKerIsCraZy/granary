using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using static Granary.Core.Texts.AppText;

namespace Granary.Core.ViewModels.Admin;

public sealed record StoragePart(string Label, long Bytes, double Fraction);
public sealed record StorageWarning(string Title, string Body, string Action, StorageLocation? Location = null);

public static class DownloadStorageText
{
    private static readonly string[] Units = ["bytes", "kb", "mb", "gb", "tb", "pb"];

    public static string Size(decimal bytes)
    {
        double size = Math.Max(0, (double)bytes);
        int unit = 0;
        while (size >= 999.5 && unit < Units.Length - 1)
        {
            unit++;
            size /= 1000;
        }
        return Get($"web.common.format.size.{Units[unit]}", "size", NumberText.Decimal(size, unit == 0 || size >= 10 ? 0 : 1));
    }

    public static bool TryBudget(double number, out long bytes)
    {
        bytes = 0;
        double scaled = Math.Round(number * 1e9, MidpointRounding.AwayFromZero);
        if (!double.IsFinite(scaled) || scaled < 1 || scaled >= (double)long.MaxValue)
        {
            return false;
        }
        bytes = (long)scaled;
        return true;
    }

    public static string Count(string name, long value) => Get($"web.admin.downloads.{name}", ("count", value), ("count_text", Number(value)));
    public static decimal DirectorySize(DiskReading disk) => (decimal)disk.Bytes + disk.PartialBytes + disk.OtherBytes;
    public static decimal? MeasuredTotal(IReadOnlyList<StorageLocation> locations)
    {
        decimal total = 0;
        foreach (var location in locations)
        {
            if (location.Usage is not { Stale: false } disk || !string.IsNullOrWhiteSpace(disk.Error))
            {
                return null;
            }
            total += DirectorySize(disk);
        }
        return locations.Count == 0 ? null : total;
    }

    public static decimal Prepared(StorageLocation row) => (decimal)row.CachedBytes + row.InUseBytes;
    public static double? Fill(StorageLocation row) => row.Usage is { FsTotalBytes: > 0 } disk
        ? Math.Clamp(disk.FsUsedBytes * 100d / disk.FsTotalBytes, 0, 100) : null;
    public static string Percent(double fill) => NumberText.Decimal(fill, 0) + "%";

    /// <summary>Fit the indexed files to the measured disk, retaining their ratio when the readings disagree.</summary>
    public static IReadOnlyList<StoragePart> Meter(StorageLocation row)
    {
        if (row.Usage is not { FsTotalBytes: > 0 } disk)
        {
            return [];
        }
        long total = disk.FsTotalBytes;
        long used = Math.Clamp(disk.FsUsedBytes, 0, total);
        long onDisk = (long)Math.Clamp(DirectorySize(disk), 0, used);
        long untracked = Math.Clamp(row.UntrackedBytes, 0, onDisk);
        long room = onDisk - untracked;
        long inUse = Math.Max(0, row.InUseBytes);
        long cached = Math.Max(0, row.CachedBytes);
        decimal tracked = (decimal)inUse + cached;
        if (tracked > room)
        {
            inUse = (long)Math.Round((inUse / tracked) * room, MidpointRounding.AwayFromZero);
            cached = room - inUse;
        }
        return
        [
            Part("inUse", inUse), Part("cached", cached), Part("untracked", untracked),
            Part("otherData", used - inUse - cached - untracked), Part("free", total - used),
        ];

        StoragePart Part(string name, long bytes) => new(Get($"web.admin.downloads.presentation.segment.{name}"), bytes, (double)bytes / total);
    }

    public static IEnumerable<StorageWarning> Warnings(DownloadStorage storage)
    {
        int ceiling = storage.DiskCeilingPercent;
        foreach (var row in storage.Locations)
        {
            if (ceiling > 0 && Fill(row) is { } fill && fill >= ceiling - 5)
            {
                yield return new(Get("web.admin.downloads.presentation.warning.fill.title", "name", row.Name, "percent", Percent(fill)),
                    row.Usage?.SharesScratch == true
                        ? Get("web.admin.downloads.presentation.warning.fill.bodyScratch", "ceiling", ceiling, "scratch", 95)
                        : Get("web.admin.downloads.presentation.warning.fill.body", "ceiling", ceiling), "edit", row);
            }
            if (row.Usage is { Ephemeral: true } usage)
            {
                yield return new(Get("web.admin.downloads.presentation.warning.ephemeral.title", "name", row.Name),
                    string.IsNullOrWhiteSpace(usage.FsType) ? Get("web.admin.downloads.presentation.warning.ephemeral.body")
                        : Get("web.admin.downloads.presentation.warning.ephemeral.bodyWithType", "fs_type", usage.FsType), "edit", row);
            }
            if (row.Offline && Prepared(row) > 0)
            {
                yield return new(Get("web.admin.downloads.presentation.warning.offline.title", "name", row.Name),
                    Get("web.admin.downloads.presentation.warning.offline.body", ("count", row.WaitingDownloads),
                        ("count_text", Number(row.WaitingDownloads)), ("size", Size(Prepared(row)))), "files", row);
            }
            if (row.UntrackedBytes > 0)
            {
                yield return new(Get("web.admin.downloads.presentation.warning.untracked.title",
                    "size", Size(row.UntrackedBytes), "name", row.Name),
                    Get("web.admin.downloads.presentation.warning.untracked.body"), "untracked", row);
            }
            if (row.ReplicasDisagree)
            {
                yield return new(Get("web.admin.downloads.presentation.warning.replicas.title"),
                    Get("web.admin.downloads.presentation.warning.replicas.body"), "edit", row);
            }
        }

        decimal stale = storage.Locations.Sum(row => (decimal)row.StaleWaitingBytes);
        if (stale > 0)
        {
            yield return new(Get("web.admin.downloads.presentation.warning.stale.title", ("size", Size(stale)),
                ("days", storage.StaleDeviceDays), ("days_text", Number(storage.StaleDeviceDays))),
                Get("web.admin.downloads.presentation.warning.stale.body"), "devices");
        }
    }
}

public static class DownloadPreparationText
{
    public static double? Percent(AdminDownloadPreparation job) => job.Progress is { DurationSeconds: > 0 } p
        ? Math.Clamp(p.EncodedSeconds / p.DurationSeconds * 100, 0, 100) : null;

    public static bool Can(string action, AdminDownloadPreparation job) => action switch
    {
        "pause" => job.State is "running" or "queued" or "retrying",
        "resume" => job.State == "paused",
        "cancel" => job.State is "running" or "queued" or "retrying" or "paused" or "failed",
        _ => false,
    };

    public static string Worker(AdminDownloadPreparation job) => job.Worker switch
    {
        null => Get("web.admin.downloads.preparation.notAssigned"),
        { Name.Length: > 0 } worker => worker.Name,
        { Kind: "node", NodeId: { } id } => Get("web.admin.downloads.preparation.worker.nodeWithId", "id", id),
        { Kind: "node" } => Get("web.admin.downloads.preparation.worker.node"),
        _ => Get("web.admin.downloads.preparation.worker.localServer"),
    };

    public static string Title(AdminDownloadPreparation job) => job.EpisodeName is { Length: > 0 } title ? title
        : job.MediaTitle.Length > 0 ? job.MediaTitle : Get("web.admin.downloads.preparation.fileFallback", "id", job.MediaFileId);

    public static bool Matches(AdminDownloadPreparation job, DownloadQuery query)
    {
        if (!string.IsNullOrEmpty(query.Kind) && job.State != query.Kind)
        {
            return false;
        }
        if (!string.IsNullOrEmpty(query.Location) && Worker(job) != query.Location)
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(query.Search))
        {
            return true;
        }
        string words = string.Join(" ", job.Requesters.Select(r => $"{r.Username} {r.ProfileName} {r.DeviceName}"));
        return $"{Title(job)} {job.SeriesName} {job.MediaTitle} {Worker(job)} {job.Worker?.Kind} {words}"
            .Contains(query.Search.Trim(), StringComparison.CurrentCultureIgnoreCase);
    }
}
