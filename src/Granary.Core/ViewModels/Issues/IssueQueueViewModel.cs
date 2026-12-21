using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Issues;
using Granary.Core.Auth;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Issues;

public sealed record IssueFilter(string Value, string Label, bool IsSelected);

/// <summary>
/// The two queues share paging, the status tabs, and how the page follows its viewer. Only the derived pages know how
/// to read their own kind of detail or act on it. As on the web, switching filters discards an older read.
/// </summary>
public abstract partial class IssueQueueViewModel(ISessionManager session, IUiDispatcher dispatcher, INavigationService navigation,
    ILogger logger) : ObservableObject
{
    private CancellationTokenSource? _work;
    private IssueOwner? _owner;
    private string? _cursor;
    private readonly HashSet<string> _cursors = [];
    private string? _requestedId;
    private bool _ready;
    private bool _writing;

    protected IssueOwner Owner => _owner ?? throw new InvalidOperationException("The issues page has closed.");

    protected bool MenuOnly { get; set; }

    public abstract bool IsAdminQueue { get; }

    public abstract string Title { get; }

    public abstract string Subtitle { get; }

    public abstract string EmptyText { get; }

    public string StatusLabel => AppText.Get(IsAdminQueue ? "web.admin.issues.queue.tabsLabel" : "web.issues.list.filter.label");

    public string MoreLabel => AppText.Get(IsAdminQueue ? "web.admin.issues.queue.loadMore" : "web.issues.list.loadMore");

    public string RefreshLabel => AppText.Get("web.admin.issues.queue.refresh");

    public string TimelineLabel => AppText.Get(IsAdminQueue ? "web.admin.issues.sheet.timeline" : "web.issues.detail.timeline");

    public string NoteLabel => AppText.Get(IsAdminQueue ? "web.admin.issues.sheet.note" : "web.issues.detail.adminNote");

    public string Filter { get; private set; } = "";

    public IReadOnlyList<IssueFilter> Filters =>
        [.. (IsAdminQueue ? new[] { "open", "resolved", "dismissed" } : ["", "open", "resolved", "dismissed"])
            .Select(status => new IssueFilter(status, FilterLabel(status), status == Filter))];

    protected virtual string FilterLabel(string status) => status.Length == 0 ? AppText.Get("web.issues.list.filter.all") : IssueText.Status(status);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsAvailable { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows), nameof(IsEmpty), nameof(ShowSkeleton))]
    public partial IReadOnlyList<IssueRow> Rows { get; private set; } = [];

    public bool HasRows => Rows.Count != 0;

    public bool IsEmpty => _ready && IsAvailable && !IsBusy && !HasRows && !HasError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLoadMore))]
    public partial bool HasMore { get; private set; }

    public bool CanLoadMore => HasMore && !IsBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanLoadMore), nameof(IsEmpty), nameof(ShowSkeleton))]
    [NotifyCanExecuteChangedFor(nameof(LoadMoreCommand))]
    public partial bool IsBusy { get; private set; }

    public bool IsIdle => !IsBusy;

    public bool ShowSkeleton => IsBusy && !HasRows && !HasDetail;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(IsEmpty))]
    public partial string Error { get; protected set; } = "";

    public bool HasError => Error.Length > 0;

    public bool CanRefresh => _owner is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; protected set; } = "";

    public bool HasNotice => Notice.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail), nameof(ShowsQueue), nameof(ShowSkeleton), nameof(HasTimeline), nameof(NoActivity))]
    public partial IssueThread Thread { get; protected set; } = IssueThread.Empty;

    public bool HasDetail => Thread.Id.Length != 0;

    public bool HasTimeline => IsAdminQueue || Thread.HasActivity;

    public bool NoActivity => !Thread.HasActivity;

    public bool ShowsQueue => !HasDetail;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TooLong))]
    public partial string Message { get; set; } = "";

    public bool TooLong => Message.Length > IssueReportCreate.DescriptionMax;

    public string TooLongText => AppText.Get("web.admin.issues.reply.tooLong", ("max", IssueReportCreate.DescriptionMax));

    protected bool HasMessage => !TooLong && !string.IsNullOrWhiteSpace(Message);

    partial void OnMessageChanged(string value) => NotifyActions();

    partial void OnIsBusyChanged(bool value) => NotifyActions();

    partial void OnThreadChanged(IssueThread value) => NotifyActions();

    protected abstract void NotifyActions();

    protected abstract void ClearDetail();

    protected abstract Task<bool> AuthorizeAsync(CancellationToken token);

    protected abstract Task ReadRowsAsync(string? cursor, CancellationToken token);

    protected abstract Task ReadDetailAsync(string id, CancellationToken token);

    /// <summary>A notification opens one viewer report directly. The capability check still comes first.</summary>
    public Task OpenAsync(string? id = null) => StartAsync(id, menuOnly: false);

    protected Task StartAsync(string? id, bool menuOnly)
    {
        Close();
        MenuOnly = menuOnly;
        _owner = Current();
        OnPropertyChanged(nameof(CanRefresh));
        if (_owner is null)
        {
            Error = LibraryErrors.Denied;
            return Task.CompletedTask;
        }
        session.Changed += SessionChanged;
        _requestedId = ValidId(id) ? id : null;
        return ReadAsync(menuOnly);
    }

    public void Close()
    {
        session.Changed -= SessionChanged;
        _owner = null;
        OnPropertyChanged(nameof(CanRefresh));
        IsAvailable = false;
        ClearPage();
    }

    protected virtual void ClearPage()
    {
        _work?.Cancel();
        _work = null;
        _writing = false;
        IsBusy = false;
        Filter = IsAdminQueue ? "open" : "";
        Error = Notice = "";
        ResetDetail();
        ResetRows();
    }

    private IssueOwner? Current() =>
        session is { State: SessionState.Ready, ActiveServer: { } server, Account: { Id.Length: > 0 } account, ProfileId.Length: > 0 }
            && (!IsAdminQueue || account.IsAdmin)
            ? new IssueOwner(server.Id, server.BaseUri, account.Id, session.ProfileId)
            : null;

    private void SessionChanged(object? sender, EventArgs e) => dispatcher.Post(() =>
    {
        if (_owner != Current())
        {
            Close();
        }
    });

    protected static bool ValidId(string? value) => value is { Length: > 0 and <= 64 } and not ("." or "..") && !string.IsNullOrWhiteSpace(value);

    /// <summary>Checked after each await, including a confirmation. No late answer may repopulate a closed page.</summary>
    protected void Check(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_owner is null || _owner != Current())
        {
            throw new ProfileChangedException();
        }
    }

    [RelayCommand]
    private void OpenTitle()
    {
        if (_owner is not null && _owner == Current() && Thread.ContentId is { Length: > 0 } id)
        {
            navigation.NavigateTo(AppRoute.Item, id);
        }
    }

    public Task FilterAsync(string status)
    {
        if (MenuOnly || !IsAvailable || !Filters.Any(choice => choice.Value == status) || _writing)
        {
            return Task.CompletedTask;
        }
        Filter = status;
        return BackCommand.ExecuteAsync(null);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task BackAsync() => RunAsync(async token =>
    {
        ResetDetail();
        ResetRows();
        await ReadRowsAsync(null, token);
    });

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RefreshAsync() => MenuOnly ? Task.CompletedTask : ReadAsync(menuOnly: false);

    private Task ReadAsync(bool menuOnly) => RunAsync(async token =>
    {
        bool allowed = await AuthorizeAsync(token);
        Check(token);
        IsAvailable = allowed;
        if (!allowed)
        {
            Unavailable();
            return;
        }
        if (menuOnly)
        {
            return;
        }
        if (_requestedId is { } id)
        {
            await ReadDetailAsync(id, token);
        }
        else
        {
            ResetRows();
            await ReadRowsAsync(null, token);
        }
    }, initial: true);

    [RelayCommand(CanExecute = nameof(CanLoadMore))]
    private Task LoadMoreAsync() => CanLoadMore && _cursor is { } cursor ? RunAsync(token => ReadRowsAsync(cursor, token)) : Task.CompletedTask;

    public Task ShowAsync(string id)
    {
        if (!ValidId(id) || MenuOnly || _writing || !IsAvailable)
        {
            return Task.CompletedTask;
        }
        ResetDetail();
        _requestedId = id;
        return RunAsync(token => ReadDetailAsync(id, token));
    }

    protected void ShowRows(IEnumerable<IssueRow> rows, PageInfo? page)
    {
        _ready = true;
        Rows = [.. Rows.Concat(rows).Where(row => ValidId(row.Id)).DistinctBy(row => row.Id)];
        _cursor = page is { HasMore: true, NextCursor: { Length: > 0 } cursor } && _cursors.Add(cursor) ? cursor : null;
        HasMore = _cursor is not null;
    }

    protected async Task RemovedAsync(string notice, CancellationToken token)
    {
        Check(token);
        ResetDetail();
        ResetRows();
        Notice = notice;
        await ReadRowsAsync(null, token);
    }

    protected void ResetRows()
    {
        _cursor = null;
        _cursors.Clear();
        _ready = false;
        HasMore = false;
        Rows = [];
        OnPropertyChanged(nameof(Filters));
        OnPropertyChanged(nameof(EmptyText));
    }

    private void ResetDetail()
    {
        _requestedId = null;
        Thread = IssueThread.Empty;
        Message = "";
        ClearDetail();
    }

    protected virtual void Unavailable()
    {
        IsAvailable = false;
        ResetRows();
        ResetDetail();
        Error = AppText.Get("web.issues.report.error.disabled");
    }

    protected Task WriteAsync(Func<CancellationToken, Task> action) =>
        !IsBusy && HasDetail ? RunAsync(action, write: true) : Task.CompletedTask;

    private async Task RunAsync(Func<CancellationToken, Task> action, bool write = false, bool initial = false)
    {
        if (_owner is null || _writing || (!initial && (!IsAvailable || MenuOnly)))
        {
            return;
        }
        _work?.Cancel();
        using var run = _work = new CancellationTokenSource();
        _writing = write;
        IsBusy = true;
        Error = Notice = "";
        try
        {
            Check(run.Token);
            await action(run.Token);
            Check(run.Token);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            if (run.IsCancellationRequested)
            {
                return;
            }
            // No reporter text, addresses, identifiers or HTTP detail in the log.
            logger.LogInformation("The issues page could not complete its request: {Failure}", ex.GetType().Name);
            if (ex is ProfileChangedException or SiloApiException { Status: 401 or 403 } || _owner != Current())
            {
                Close();
                Error = LibraryErrors.Denied;
            }
            else if (ex is SiloApiException { Code: ProblemCodes.CapabilityDisabled } || (ex is SiloApiException { Status: 404 } && _requestedId is null))
            {
                Unavailable();
            }
            else if (ex is SiloApiException { Status: 404 })
            {
                ResetDetail();
                Error = AppText.Get(IsAdminQueue ? "web.admin.issues.sheet.notFound" : "web.issues.detail.notFound");
            }
            else
            {
                Error = Failure(ex, write);
            }
        }
        finally
        {
            if (ReferenceEquals(_work, run))
            {
                _work = null;
                _writing = false;
                IsBusy = false;
            }
        }
    }

    private string Failure(Exception error, bool write) => error switch
    {
        SiloApiException { Status: 429 } when !IsAdminQueue => AppText.Get("web.issues.report.error.later"),
        SiloApiException or JsonException when write => AppText.Get(IsAdminQueue ? "web.admin.issues.toast.failed" : "web.issues.detail.actionFailed"),
        _ => LibraryErrors.Describe(error),
    };
}
