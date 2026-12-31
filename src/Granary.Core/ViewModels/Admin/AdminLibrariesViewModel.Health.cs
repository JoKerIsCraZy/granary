using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using static Granary.Core.Api.Admin.AdminLibrariesApi;

namespace Granary.Core.ViewModels.Admin;

public sealed partial class AdminLibrariesViewModel
{
    private readonly HashSet<string> _healthCursors = new(StringComparer.Ordinal);
    private readonly HashSet<string> _backlogCursors = new(StringComparer.Ordinal);
    private string? _nextHealth;
    private string? _nextBacklog;
    private CatalogIssue? _match;
    private readonly Dictionary<string, long> _counts = new(StringComparer.Ordinal);

    public long? HealthCount(string area) => area switch
    {
        "unmatched-items" => Unmatched,
        "metadata-match-queue" => MatcherCount,
        _ => _counts.TryGetValue(area, out long count) ? count : null,
    };

    public static LibraryRootOverride OverrideDraft(CatalogIssue item) => item.ActiveOverride ??
        new(item.InferredType, item.Title, item.Year > 0 ? item.Year : null, item.TmdbId, item.TvdbId, item.ImdbId);

    public Task OpenHealthAsync(LibraryHealthQuery? query = null) => ExecuteAsync(async (a, token) =>
    {
        _counts.Clear();
        query ??= new("unmatched-items");
        if (Support?.UnlinkedEpisodeFiles == true && query.Area != "unlinked-episode-files")
        {
            var files = await OptionalAsync(api.HealthAsync(a, new("unlinked-episode-files"), null, token), token);
            if (!Live(token))
            {
                return;
            }
            if (files?.Total is { } count)
            {
                _counts["unlinked-episode-files"] = count;
            }
        }
        await LoadHealthAsync(a, query, token);
    });

    public LibraryHealthQuery Query { get; private set; } = new("unmatched-items");
    public IReadOnlyList<CatalogIssue> Issues { get; private set; } = [];
    public IReadOnlyList<CatalogBacklog> Queues { get; private set; } = [];
    public IReadOnlyList<BacklogEntry> Backlog { get; private set; } = [];
    public CatalogBacklog? ExpandedQueue { get; private set; }
    public bool Truncated { get; private set; }
    public IReadOnlyList<LibraryMatch> Candidates { get; private set; } = [];
    public long? Unmatched { get; private set; }
    public long? MatcherCount { get; private set; }
    public long IssueTotal { get; private set; }
    public bool MoreHealth => _nextHealth is not null;
    public bool MoreBacklog => _nextBacklog is not null;

    private void ClearHealth()
    {
        _counts.Clear();
        Unmatched = MatcherCount = null;
        Queues = [];
        BeginHealth(new("unmatched-items"));
    }

    private void BeginHealth(LibraryHealthQuery query)
    {
        Query = query;
        _healthCursors.Clear();
        _nextHealth = null;
        Issues = [];
        _match = null;
        Candidates = [];
        Truncated = false;
        IssueTotal = 0;
        CollapseQueue();
    }

    private void CollapseQueue()
    {
        _backlogCursors.Clear();
        _nextBacklog = null;
        Backlog = [];
        ExpandedQueue = null;
    }

    private void SetQueues(LibraryPageResult<CatalogBacklog>? result)
    {
        CollapseQueue();
        Queues = (result?.Items ?? []).Where(q => q is not null && Valid(q.LibraryId)).ToArray();
        MatcherCount = result?.Items is null ? null : Queues.Sum(q => q.TotalCount);
    }

    public Task HealthAsync(LibraryHealthQuery query) => ExecuteAsync((a, token) => LoadHealthAsync(a, query, token));
    public Task MoreHealthAsync() => MoreHealth ? ExecuteAsync(NextHealthAsync) : Task.CompletedTask;

    private async Task LoadHealthAsync(AdminActor actor, LibraryHealthQuery query, CancellationToken token)
    {
        BeginHealth(query);
        if (query.Area == "metadata-match-queue")
        {
            var page = await api.QueuesAsync(actor, token);
            if (Live(token))
            {
                SetQueues(page);
            }
            return;
        }
        if (query.Area == "roots" && !Libraries.Any(l => l.Id == query.LibraryId))
        {
            return;
        }
        await NextHealthAsync(actor, token);
    }

    private async Task NextHealthAsync(AdminActor actor, CancellationToken token)
    {
        var page = await api.HealthAsync(actor, Query, _nextHealth, token);
        if (!Live(token))
        {
            return;
        }
        if (page.Items is null || page.Items.Any(issue => issue is null || !Valid(issue.LibraryId) ||
            (Query.Area == "roots" && (issue.LibraryId != Query.LibraryId || string.IsNullOrWhiteSpace(issue.RootPath)))))
        {
            throw new JsonException();
        }
        bool first = _nextHealth is null;
        _nextHealth = Cursor(page.Page, _healthCursors);
        Issues = Issues.Concat(page.Items).DistinctBy(row =>
            (row.LibraryId, row.ContentId, row.FileId, row.RootPath, row.Provider, row.ProviderId)).ToArray();
        if (first)
        {
            IssueTotal = page.Total ?? Issues.Count;
        }
        IssueTotal = Math.Max(IssueTotal, Issues.Count);
        if (string.IsNullOrWhiteSpace(Query.Search) && !Query.Ignored)
        {
            _counts[Query.Area] = IssueTotal;
        }
        if (Query.Area == "unmatched-items" && !Query.Ignored && string.IsNullOrWhiteSpace(Query.Search))
        {
            Unmatched = IssueTotal;
        }
    }

    public Task InspectAsync(CatalogBacklog queue)
    {
        if (!Ready || Query.Area != "metadata-match-queue" || !Current(Queues, queue))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (a, token) =>
        {
            bool hide = ReferenceEquals(queue, ExpandedQueue);
            CollapseQueue();
            if (!hide)
            {
                await BacklogAsync(a, queue, token);
            }
        });
    }

    public Task MoreBacklogAsync() => MoreBacklog && ExpandedQueue is { } queue
        ? ExecuteAsync((a, token) => BacklogAsync(a, queue, token)) : Task.CompletedTask;

    private async Task BacklogAsync(AdminActor actor, CatalogBacklog queue, CancellationToken token)
    {
        var page = await api.BacklogAsync(actor, queue.LibraryId, _nextBacklog, token);
        if (!Live(token))
        {
            return;
        }
        if (page.LibraryId != queue.LibraryId || page.Movies is null || page.Series is null || page.RawFiles is null)
        {
            throw new JsonException();
        }
        var entries = page.Movies.Concat(page.Series).Concat(page.RawFiles).ToArray();
        if (entries.Any(e => e is null || e.LibraryId != queue.LibraryId))
        {
            throw new JsonException();
        }
        _nextBacklog = Cursor(page.Page, _backlogCursors);
        Backlog = Backlog.Concat(entries).Distinct().ToArray();
        ExpandedQueue = queue;
    }

    public Task RetryQueueAsync(CatalogBacklog queue)
    {
        if (!Ready || Query.Area != "metadata-match-queue" || !Current(Queues, queue))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (a, token) =>
        {
            var result = await api.RetryAsync(a, queue.LibraryId, token);
            if (!Live(token))
            {
                return;
            }
            if (result.LibraryId != queue.LibraryId || result.Queue?.LibraryId != queue.LibraryId)
            {
                throw new JsonException();
            }
            SetQueues(new(Queues.Select(q => q.LibraryId == queue.LibraryId ? result.Queue : q).ToArray(), null, null));
            Notify(Text("matcherBacklogQueued"));
        }, Text("matcherBacklogFailed"));
    }

    public Task ToggleIgnoredAsync(CatalogIssue issue)
    {
        if (!Ready || Query.Area != "unmatched-items" || !Current(Issues, issue) ||
            Support?.IgnoreUnmatched != true || !Valid(issue.ContentId))
        {
            return Task.CompletedTask;
        }
        bool ignore = !Query.Ignored;
        return ExecuteAsync(async (a, token) =>
        {
            await api.IgnoreAsync(a, issue.ContentId!, ignore, token);
            if (!Live(token))
            {
                return;
            }
            await ReloadAfterSaveAsync(a, token, ignore ? AppText.Get("web.admin.libraries.toast.ignored", "title", issue.Title ?? issue.ContentId)
                : AppText.Get("web.admin.libraries.toast.restored", "title", issue.Title ?? issue.ContentId));
        }, Text(ignore ? "ignoreFailed" : "restoreFailed"));
    }

    public static string SavedWarning => AppText.Get("granary.admin.libraries.refreshAfterSave");

    // A successful write must close its dialog even if the next GET fails. Access loss still invalidates the visit.
    private async Task ReloadAfterSaveAsync(AdminActor actor, CancellationToken token, string? success = null)
    {
        try
        {
            if (Query.Area == "roots")
            {
                await LoadHealthAsync(actor, Query, token);
            }
            else
            {
                await ReloadIssuesAsync(actor, token);
            }
        }
        catch (Exception ex) when (Live(token) && Expected(ex))
        {
            Notify(SavedWarning);
            return;
        }
        if (success is not null && Live(token))
        {
            Notify(success);
        }
    }

    private async Task ReloadIssuesAsync(AdminActor actor, CancellationToken token)
    {
        await LoadHealthAsync(actor, Query, token);
        if (!Live(token) || (Query.Area == "unmatched-items" && !Query.Ignored && string.IsNullOrWhiteSpace(Query.Search)))
        {
            return;
        }
        var summary = await OptionalAsync(api.HealthAsync(actor, new("unmatched-items"), null, token), token);
        if (Live(token))
        {
            Unmatched = summary?.Total;
        }
    }

    public Task OverrideAsync(CatalogIssue issue, LibraryRootOverride? edit)
    {
        if (!Ready || Query.Area != "roots" || !Current(Issues, issue) || issue.LibraryId != Query.LibraryId ||
            (edit is null && issue.ActiveOverride is null) || edit?.ForcedType is not (null or "movie" or "series"))
        {
            return Task.CompletedTask;
        }

        return ExecuteAsync(async (a, token) =>
        {
            await api.OverrideAsync(a, issue, edit, token);
            if (!Live(token))
            {
                return;
            }
            await ReloadAfterSaveAsync(a, token, Text(edit is null ? "rootOverrideRemoved" : "rootOverrideSaved"));
        }, Text(edit is null ? "rootOverrideRemoveFailed" : "rootOverrideSaveFailed"));
    }

    public Task SearchAsync(CatalogIssue issue, string title, int? year, Dictionary<string, string>? providers = null)
    {
        if (!Ready || Query.Area is not ("unmatched-items" or "stale-ids") || !Current(Issues, issue)
            || !Valid(issue.ContentId) || (string.IsNullOrWhiteSpace(title) && providers is not { Count: > 0 })
            || providers?.Any(p => !Valid(p.Key) || !Valid(p.Value)) == true)
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (a, token) =>
        {
            _match = null;
            Candidates = [];
            Truncated = false;
            var result = await api.SearchAsync(a, issue, title.Trim(), year, providers, token);
            if (!Live(token))
            {
                return;
            }
            Candidates = (result.Candidates ?? throw new JsonException()).Where(c =>
                c is not null && c.ProviderIds is { Count: > 0 } && c.ProviderIds.All(p => Valid(p.Key) && Valid(p.Value))).ToArray();
            Truncated = result.Truncated;
            _match = issue;
        });
    }

    public Task MatchAsync(CatalogIssue issue, LibraryMatch option)
    {
        if (!Ready || !ReferenceEquals(_match, issue) || !Current(Issues, issue) || !Current(Candidates, option))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (a, token) =>
        {
            var result = await api.ApplyAsync(a, issue, option, token);
            if (!Live(token))
            {
                return;
            }
            if (!result.Updated || result.ContentId != issue.ContentId)
            {
                throw new JsonException();
            }
            await ReloadAfterSaveAsync(a, token);
        });
    }
}
