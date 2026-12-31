using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using static Granary.Core.Texts.AppText;
using static Granary.Core.ViewModels.Admin.DownloadStorageText;

namespace Granary.Core.ViewModels.Admin;

public sealed partial class AdminDownloadsViewModel
{
    private sealed record Result(string Text, bool Failed = false);

    private Task ChangeAsync(Func<AdminActor, CancellationToken, Task<Result>> change) => ExecuteAsync(async (actor, token) =>
    {
        Result outcome;
        try
        {
            outcome = await change(actor, token);
        }
        catch (Exception ex) when ((Optional(ex) || ex is IOException) && Live(token))
        {
            // A batch may have succeeded before a disconnect. Re-read authoritative rows before another selection.
            outcome = new(LibraryErrors.Describe(ex), true);
        }
        if (!Live(token))
        {
            return;
        }
        await ReadAsync(actor, token);
        if (Live(token))
        {
            Notify(outcome.Text, outcome.Failed);
        }
    });

    private static async Task<List<DownloadOutcome>> CollectAsync(IEnumerable<string> targets,
        Func<string[], Task<ActionOutcomes>> send, CancellationToken token)
    {
        var results = new List<DownloadOutcome>();
        foreach (var batch in targets.Distinct(StringComparer.Ordinal).Chunk(500))
        {
            token.ThrowIfCancellationRequested();
            var reply = await send(batch);
            if (reply.Results is null || reply.Results.Count != batch.Length || reply.Results.Any(r => r is null)
                || !batch.ToHashSet(StringComparer.Ordinal).SetEquals(reply.Results.Select(r => r.Id)))
            {
                throw new JsonException();
            }
            results.AddRange(reply.Results);
        }
        return results;
    }

    public Task ActionAsync(string action, IReadOnlyList<AdminDownloadPreparation> jobs)
    {
        if (!Ready || Query.Tab != "preparation")
        {
            return Task.CompletedTask;
        }
        var selected = jobs.Where(j => ReferenceEquals(j.VisitIdentity, _visitIdentity))
            .Select(j => (j.Id, j.StartedAt)).ToHashSet();
        var targets = VisibleJobs.Where(j => selected.Contains((j.Id, j.StartedAt)) && DownloadPreparationText.Can(action, j))
            .Select(j => j.Id).ToArray();
        if (targets.Length == 0)
        {
            return Task.CompletedTask;
        }

        return ChangeAsync(async (actor, token) =>
        {
            var results = await CollectAsync(targets, ids => api.ActAsync(actor, action, ids, token), token);
            var messages = new List<string>();
            foreach (var group in results.GroupBy(r => r.Outcome))
            {
                string key = group.Key switch
                {
                    "applied" => action switch { "pause" => "paused", "resume" => "resumed", _ => "canceled" },
                    "unchanged" => action == "pause" ? "alreadyPaused" : "notPaused",
                    "not_applicable" => "skippedFailed",
                    "not_found" => "alreadyFinished",
                    _ => throw new JsonException(),
                };
                messages.Add(Count("preparation.summary." + key, group.Count()));
            }
            return new(string.Join(" ", messages));
        });
    }

    public Task DeleteFilesAsync(IReadOnlyList<PreparedFile> rows, bool includeInUse)
    {
        if (!Ready || Query.Tab != "files")
        {
            return Task.CompletedTask;
        }
        var selected = rows.ToHashSet(ReferenceEqualityComparer.Instance);
        var ids = Files.Where(f => selected.Contains(f) && (f.State == "cached" || (includeInUse && f.State == "in_use")))
            .Select(f => f.Id).ToArray();
        if (ids.Length == 0)
        {
            return Task.CompletedTask;
        }
        return ChangeAsync(async (actor, token) =>
        {
            var outcomes = await CollectAsync(ids, batch => api.DeleteFilesAsync(actor, batch, includeInUse, token), token);
            var deleted = outcomes.Where(r => r.Outcome is "deleted" or "requeued").ToArray();
            int failed = outcomes.Count(r => r.Outcome == "failed");
            int skipped = outcomes.Count - deleted.Length - failed;
            if (failed > 0)
            {
                return new(deleted.Length == 0 ? Count("preparedFiles.deleteFailed", failed)
                    : Get("web.admin.downloads.preparedFiles.deleteFailedSome", "failed", Count("preparedFiles.deleteFailedPart", failed),
                        "deleted", Count("preparedFiles.deleteDeletedPart", deleted.Length)), true);
            }
            if (deleted.Length == 0)
            {
                return new(Get("web.admin.downloads.preparedFiles.nothingDeleted"));
            }
            var summary = Get("web.admin.downloads.preparedFiles.deleted", ("count", deleted.Length),
                ("count_text", Number(deleted.Length)), ("size", Size(deleted.Sum(d => (decimal)d.Bytes))));
            return new(skipped == 0 ? summary : Get("web.admin.downloads.preparedFiles.deletedSkipped", "deleted", summary,
                "skipped", Count("preparedFiles.skippedPart", skipped)));
        });
    }

    public Task RevokeDeviceAsync(CopyDevice device, bool pauseMonitors, string reason)
    {
        if (!Ready || reason.Length > 500 || !Devices.Any(d => ReferenceEquals(d, device)))
        {
            return Task.CompletedTask;
        }
        return ChangeAsync(async (actor, token) =>
        {
            var response = await api.RevokeAsync(actor, device, pauseMonitors, reason.Trim(), token);
            return Revoked(device, response.Revoked);
        });
    }

    public Task RevokeEntriesAsync(IReadOnlyList<CopyEntry> rows, string reason)
    {
        if (!Ready || Expanded is not { } device || reason.Length > 500)
        {
            return Task.CompletedTask;
        }
        var selected = rows.ToHashSet(ReferenceEqualityComparer.Instance);
        var ids = Entries.Where(row => selected.Contains(row) && row.Status != "revoked").Select(row => row.Id).ToArray();
        if (ids.Length == 0)
        {
            return Task.CompletedTask;
        }
        return ChangeAsync(async (actor, token) =>
        {
            long total = 0;
            foreach (var batch in ids.Chunk(500))
            {
                token.ThrowIfCancellationRequested();
                total += (await api.RevokeAsync(actor, batch, reason.Trim(), token)).Revoked;
            }
            return Revoked(device, total);
        });
    }

    private static Result Revoked(CopyDevice device, long n) => n == 0
        ? new(Get("web.admin.downloads.deviceCopies.revokeDialog.alreadyRevoked"))
        : new(Get("web.admin.downloads.deviceCopies.revokeDialog.revoked", ("count", n), ("count_text", Number(n)),
            ("device", string.IsNullOrWhiteSpace(device.DeviceName)
                ? Get("web.admin.downloads.deviceCopies.revokeDialog.toastDevice") : device.DeviceName)));

    private bool CurrentLocation(StorageLocation row) => Ready && Query.Tab == "storage"
        && Storage?.Locations.Any(l => ReferenceEquals(l, row)) == true;

    public Task CleanAsync(StorageLocation row, bool untracked)
    {
        if (!CurrentLocation(row) || row.Offline || (untracked && row.UntrackedFiles <= 0))
        {
            return Task.CompletedTask;
        }
        return ChangeAsync(async (actor, token) =>
        {
            if (!untracked)
            {
                long freed = (await api.CleanupAsync(actor, row.Key, token)).FreedBytes;
                return new(freed == 0 ? Get("web.admin.downloads.storage.cleanUp.nothing", "name", row.Name)
                    : Get("web.admin.downloads.storage.cleanUp.freed", "name", row.Name, "size", Size(freed)));
            }
            var result = await api.DeleteUntrackedAsync(actor, row.Key, token);
            string deleted = Get("web.admin.downloads.storage.untracked.deleted", ("count", result.Files),
                ("count_text", Number(result.Files)), ("size", Size(result.Bytes)));
            if (result.FailedFiles == 0)
            {
                return new(result.Files > 0 ? deleted : Get("web.admin.downloads.storage.untracked.noneLeft"));
            }
            string failed = Get("web.admin.downloads.storage.untracked.failed", ("count", result.FailedFiles),
                ("count_text", Number(result.FailedFiles)), ("name", row.Name));
            return new(result.Files == 0 ? failed
                : Get("web.admin.downloads.storage.untracked.failedAndDeleted", "failed", failed, "deleted", deleted), true);
        });
    }

    public Task EditAsync(StorageLocation row) => CurrentLocation(row) && row.Kind == "node" && Id(row.NodeId)
        ? ExecuteAsync(async (actor, token) =>
        {
            Editing = null;
            var node = await api.NodeAsync(actor, row.NodeId!, token);
            if (Live(token))
            {
                Editing = node;
            }
        }, Get("web.admin.downloads.location.nodeError")) : Task.CompletedTask;

    public Task SaveNodeAsync(DownloadNode node, string? directory, long? budget)
    {
        if (!Ready || !ReferenceEquals(Editing, node) || budget is < 0)
        {
            return Task.CompletedTask;
        }
        string? path = string.IsNullOrWhiteSpace(directory) ? null : directory.Trim();
        if (path is not null && (!path.StartsWith('/') || path.Contains('\0')))
        {
            Notify(Get("web.admin.downloads.location.dirError"), error: true);
            return Task.CompletedTask;
        }
        if (path == node.DownloadArtifactDirOverride && budget == node.DownloadArtifactMaxBytesOverride)
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, token) =>
        {
            Editing = null;
            await api.SaveAsync(actor, node, path, budget, token);
            if (Live(token))
            {
                await ReadAsync(actor, token);
            }
        });
    }
}
