using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Auth;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>One visit to Scheduled Tasks. The execution on this server and the saved schedule have separate lifetimes.</summary>
public sealed partial class AdminTasksViewModel(ISessionManager session, AdminTasksApi api, TimeProvider clock) : ObservableObject
{
    private CancellationTokenSource? _visit;
    private AdminActor? _actor;
    private bool _historyPending;
    private string? _cursor;
    private DateTimeOffset _metricsRead;
    private TaskMetrics? _metrics;
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

    [ObservableProperty]
    public partial IReadOnlyList<TaskGroup> Groups { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsList), nameof(IsDetail))]
    public partial AdminTaskRow? Selected { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<TaskHistoryRow> History { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasOlder { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ready))]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsError { get; private set; }

    partial void OnBusyChanged(bool value)
    {
        foreach (var row in Groups.SelectMany(g => g.Rows))
        {
            row.SetBusy(value);
        }
    }

    public bool IsList => Selected is null;
    public bool IsDetail => Selected is not null;
    public bool Ready => !Busy;
    public bool HasMessage => Message.Length > 0;
    public bool Running => Groups.SelectMany(group => group.Rows).Any(row => row.Active);

    private bool Current => _visit is not null && _actor is not null && session.State == SessionState.Ready
        && session.Account?.IsAdmin == true && AdminActors.Of(session) == _actor;

    public Task ActivateAsync()
    {
        Deactivate();
        _actor = AdminActors.Of(session);
        _visit = new CancellationTokenSource();
        return RefreshAsync();
    }

    public void Deactivate()
    {
        var visit = _visit;
        _visit = null;
        _actor = null;
        visit?.Cancel();
        visit?.Dispose();
        Busy = false;
        Groups = [];
        _metrics = null;
        _metricsRead = default;
        ClearDetail();
    }

    public Task RefreshAsync(bool automatic = false) => ExecuteAsync(async (actor, token) =>
    {
        if (Selected is { } detail)
        {
            await LoadDetailAsync(actor, detail, token, force: !automatic);
            return;
        }
        var list = await api.ListAsync(actor, token);
        if (!Live(token))
        {
            return;
        }
        var tasks = list.Items.Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Key) && t.Key is not ("." or ".."))
            .DistinctBy(t => t.Key).ToArray();
        if (tasks.Any(t => t.Key == "refresh_metadata"))
        {
            await ReadMetricsAsync(actor, token, !automatic);
        }
        if (Live(token))
        {
            ShowGroups(tasks);
        }
    }, automatic: automatic);

    private void ShowGroups(AdminTask[] tasks)
    {
        var previous = Groups.SelectMany(g => g.Rows).ToDictionary(r => r.Key, StringComparer.Ordinal);
        var next = new List<TaskGroup>();
        Add("web.admin.tasks.category.library", tasks.Where(t => !t.ManualOnly && t.Category == "library"));
        Add("web.admin.tasks.category.metadata", tasks.Where(t => !t.ManualOnly && t.Category == "metadata"));
        Add("web.admin.tasks.category.system", tasks.Where(t => !t.ManualOnly && t.Category is not ("library" or "metadata")));
        Add("web.admin.tasks.onDemand.label", tasks.Where(t => t.ManualOnly), AppText.Get("web.admin.tasks.onDemand.description"));
        // Reuse rows during a poll so the keyboard stays on the same action.
        if (Groups.Count != next.Count || Groups.Where((g, i) => g.Title != next[i].Title || !g.Rows.SequenceEqual(next[i].Rows)).Any())
        {
            Groups = next;
        }

        void Add(string label, IEnumerable<AdminTask> items, string hint = "")
        {
            var rows = new List<AdminTaskRow>();
            foreach (var task in items)
            {
                var row = previous.GetValueOrDefault(task.Key) ?? new AdminTaskRow(task, clock.GetUtcNow());
                row.Show(task, clock.GetUtcNow(), task.Key == "refresh_metadata" ? _metrics : null);
                row.SetBusy(Busy);
                rows.Add(row);
            }
            if (rows.Count > 0)
            {
                next.Add(new TaskGroup(AppText.Upper(AppText.Get(label)), hint, rows));
            }
        }
    }

    public Task ShowAsync(AdminTaskRow row) => IsList && Contains(row) ? ExecuteAsync(async (actor, token) =>
    {
        ClearDetail();
        Selected = row;
        await LoadDetailAsync(actor, row, token, force: true);
    }) : Task.CompletedTask;

    public Task BackAsync()
    {
        if (Busy)
        {
            return Task.CompletedTask;
        }
        ClearDetail();
        return RefreshAsync();
    }

    private void ClearDetail()
    {
        CancelEdit();
        Selected = null;
        _historyPending = false;
        _cursor = null;
        _seen.Clear();
        History = [];
        HasOlder = false;
        Message = "";
    }

    private async Task LoadDetailAsync(AdminActor actor, AdminTaskRow row, CancellationToken token, bool force)
    {
        var task = await api.GetAsync(actor, row.Key, token);
        if (!Live(token))
        {
            return;
        }
        if (task.Key != row.Key)
        {
            throw new JsonException();
        }
        if (row.Key == "refresh_metadata")
        {
            await ReadMetricsAsync(actor, token, force);
        }
        if (Live(token))
        {
            bool reload = force || _historyPending || (row.Active && task.State == "idle") || row.Task.LastExecution?.CompletedAt != task.LastExecution?.CompletedAt;
            row.Show(task, clock.GetUtcNow(), row.Key == "refresh_metadata" ? _metrics : null);
            if (reload)
            {
                await LoadHistoryAsync(actor, row.Key, null, token);
            }
        }
    }

    private async Task ReadMetricsAsync(AdminActor actor, CancellationToken token, bool force)
    {
        if (!force && clock.GetUtcNow() - _metricsRead < TimeSpan.FromSeconds(30))
        {
            return;
        }
        try
        {
            var data = await api.MetricsAsync(actor, token);
            if (Live(token))
            {
                _metrics = data;
                _metricsRead = clock.GetUtcNow();
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) && ex is not SiloApiException { Status: 401 or 403 } && Live(token))
        {
            // The supplementary queue report may be unavailable independently of the task.
            _metrics = null;
            _metricsRead = clock.GetUtcNow();
        }
    }

    public Task OlderAsync() => Selected is { } row && HasOlder && _cursor is { } cursor
        ? ExecuteAsync((actor, token) => LoadHistoryAsync(actor, row.Key, cursor, token)) : Task.CompletedTask;

    private async Task LoadHistoryAsync(AdminActor actor, string key, string? cursor, CancellationToken token)
    {
        if (cursor is null)
        {
            _historyPending = true;
        }
        var page = await api.HistoryAsync(actor, key, cursor, token);
        if (!Live(token))
        {
            return;
        }
        if (cursor is null)
        {
            _seen.Clear();
            _historyPending = false;
            if (IsError)
            {
                Message = "";
                IsError = false;
            }
        }
        var rows = (page.Items ?? []).Where(e => e is not null).Select(e => new TaskHistoryRow(e));
        History = (cursor is null ? rows : History.Concat(rows)).DistinctBy(e => e.Id).ToArray();
        _cursor = page.Page is { HasMore: true, NextCursor.Length: > 0 } more && _seen.Add(more.NextCursor) ? more.NextCursor : null;
        HasOlder = _cursor is not null;
    }

    private bool Contains(AdminTaskRow row) => Groups.Any(group => group.Rows.Contains(row)) && (IsList || ReferenceEquals(row, Selected));

    public Task ChangeRunAsync(AdminTaskRow row)
    {
        if (!Contains(row) || !row.CanRunOrStop)
        {
            return Task.CompletedTask;
        }
        bool cancel = row.Task.IsRunning;
        return ExecuteAsync(async (actor, token) =>
        {
            var result = await api.RunAsync(actor, row.Key, cancel, token);
            if (result.Key != row.Key)
            {
                throw new JsonException();
            }
            if (Live(token))
            {
                row.Show(result, clock.GetUtcNow(), row.Metrics);
                Message = AppText.Get(cancel ? "web.admin.tasks.hooks.tasks.cancelRequested" : "web.admin.tasks.hooks.tasks.started");
                if (IsDetail && row.Idle)
                {
                    await LoadHistoryAsync(actor, row.Key, null, token);
                }
            }
        }, write: true);
    }

    private bool Live(CancellationToken token) => !token.IsCancellationRequested && Current;

    private async Task ExecuteAsync(Func<AdminActor, CancellationToken, Task> action, bool write = false, bool automatic = false)
    {
        if (Busy || (automatic && Editing))
        {
            return;
        }
        if (!Current || _actor is not { } actor || _visit is not { } visit)
        {
            Denied();
            return;
        }
        var token = visit.Token;
        Busy = true;
        if (!automatic || IsError)
        {
            IsError = false;
            Message = "";
        }
        try
        {
            await action(actor, token);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            if (Live(token))
            {
                if (ex is ProfileChangedException or SiloApiException { Status: 401 or 403 })
                {
                    Denied();
                    return;
                }
                IsError = true;
                Message = write ? AppText.Get("web.admin.tasks.hooks.tasks.outcomeUnknown") : LibraryErrors.Describe(ex);
            }
        }
        finally
        {
            if (ReferenceEquals(_visit, visit))
            {
                Busy = false;
                if (!Current)
                {
                    Denied();
                }
            }
        }
    }

    private void Denied()
    {
        Deactivate();
        IsError = true;
        Message = LibraryErrors.Denied;
    }
}
