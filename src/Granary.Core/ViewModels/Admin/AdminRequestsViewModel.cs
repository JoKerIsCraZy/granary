using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Api.Requests;
using Granary.Core.Auth;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>Silo's RequestQueue.tsx. A view, media type, account and search own one cursor trail.</summary>
public sealed partial class AdminRequestsViewModel(ISessionManager session, AdminRequestsApi requests, AdminUsersApi users,
    TimeProvider time) : ObservableObject
{
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    private readonly HashSet<string> _cursors = new(StringComparer.Ordinal);
    private CancellationTokenSource? _visit;
    private CancellationTokenSource? _read;
    private AdminActor? _actor;
    private AdminRequestFilter _filter = new(AdminRequestView.Pending);
    private string? _cursor;
    private bool _checkingAccess;
    private bool _initial = true;
    private bool _loaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<AdminRequestRow> Rows { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAct), nameof(IsEmpty), nameof(CanRefresh), nameof(CanFilter))]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAct), nameof(CanRefresh), nameof(CanFilter))]
    public partial bool IsSaving { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAct), nameof(IsEmpty), nameof(CanFilter))]
    public partial bool IsAvailable { get; private set; }

    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(IsEmpty), nameof(CanAct))]
    public partial string Error { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = "";

    [ObservableProperty]
    public partial bool NoticeIsError { get; private set; }

    [ObservableProperty]
    public partial int Pending { get; private set; }

    [ObservableProperty]
    public partial int InProgress { get; private set; }

    [ObservableProperty]
    public partial int Failed { get; private set; }

    [ObservableProperty]
    public partial int Done { get; private set; }

    [ObservableProperty]
    public partial bool HasCounts { get; private set; }

    public AdminRequestView View => _filter.View;
    public string? MediaType => _filter.MediaType;
    public string? UserId => _filter.UserId;
    public string Search => _filter.Search ?? "";
    public Uri? Server => Current ? _actor?.Server : null;
    public bool CanFilter => IsAvailable && !IsSaving && !_checkingAccess;
    public bool CanRefresh => !IsLoading && !IsSaving;
    public bool CanAct => Current && IsAvailable && CanRefresh && _loaded && !HasError;
    public bool HasNotice => Notice.Length > 0;
    public bool HasError => Error.Length > 0;
    public bool IsEmpty => IsAvailable && !IsLoading && !HasError && Rows.Count == 0;
    public bool HasUser => UserId is not null;
    public string UserFilter => UserId is not { } id ? "" : AppText.Get("web.admin.requests.queue.requestedByFilter",
        ("name", _names.GetValueOrDefault(id) ?? AppText.Get("web.admin.requests.userFallback", ("id", id))));

    public string EmptyTitle => HasFilters ? AppText.Get("web.admin.requests.queue.noMatches.title") : AppText.Get("web.admin.requests.queue.allClear");
    public string EmptyMessage => HasFilters ? AppText.Get("web.admin.requests.queue.noMatches.detail") : View switch
    {
        AdminRequestView.Pending => AppText.Get("web.admin.requests.queue.view.needsApprovalEmpty"),
        AdminRequestView.InProgress => AppText.Get("web.admin.requests.queue.view.inProgressEmpty"),
        AdminRequestView.Failed => AppText.Get("web.admin.requests.queue.view.failedEmpty"),
        _ => AppText.Get("web.admin.requests.queue.view.doneEmpty"),
    };

    private bool HasFilters => HasUser || MediaType is not null || Search.Length != 0;
    private bool Current => _visit is not null && _actor is not null && session.State == SessionState.Ready &&
        session.Account?.IsAdmin == true && AdminActors.Of(session) == _actor;

    public Task ActivateAsync()
    {
        Deactivate();
        _actor = AdminActors.Of(session);
        _visit = new CancellationTokenSource();
        if (!Current)
        {
            Unavailable(LibraryErrors.Denied);
            return Task.CompletedTask;
        }
        return ReadAsync(refresh: true);
    }

    public void Deactivate()
    {
        _visit?.Cancel();
        _visit?.Dispose();
        _visit = null;
        _actor = null;
        EndRead();
        _checkingAccess = false;
        IsSaving = IsLoading = false;
        _initial = true;
        _filter = new(AdminRequestView.Pending);
        Unavailable("");
    }

    public Task RefreshAsync() => CanRefresh && Current ? ReadAsync(refresh: true) : Task.CompletedTask;

    public Task MoreAsync() => CanAct && HasMore ? ReadAsync(more: true) : Task.CompletedTask;

    public Task SelectAsync(AdminRequestView view) =>
        ChangeAsync(_filter with { View = view }, false);

    public Task FilterAsync(string search, string? mediaType, string? userId, bool debounce = false) => ChangeAsync(
        new(View, string.IsNullOrWhiteSpace(search) ? null : search.Trim(), mediaType is "movie" or "series" ? mediaType : null, userId),
        debounce);

    private Task ChangeAsync(AdminRequestFilter next, bool debounce)
    {
        if (!CanFilter || !Current || _filter == next)
        {
            return Task.CompletedTask;
        }
        _filter = next;
        NotifyFilter();
        return ReadAsync(debounce: debounce);
    }

    private void NotifyFilter()
    {
        OnPropertyChanged(nameof(View));
        OnPropertyChanged(nameof(MediaType));
        OnPropertyChanged(nameof(HasUser));
        OnPropertyChanged(nameof(UserFilter));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    private void EndRead()
    {
        _read?.Cancel();
        _read?.Dispose();
        _read = null;
    }

    private void ResetPage()
    {
        _loaded = false;
        Rows = [];
        HasMore = false;
        _cursor = null;
        _cursors.Clear();
    }

    private void Unavailable(string message)
    {
        IsAvailable = false;
        ResetPage();
        _names.Clear();
        ShowCounts(null);
        NotifyFilter();
        Error = message;
        Notice = "";
    }

    private void ShowCounts(RequestQueueCounts? counts)
    {
        Pending = counts?.NeedsApproval ?? 0;
        InProgress = counts?.InProgress ?? 0;
        Failed = counts?.Failed ?? 0;
        Done = counts?.Done ?? 0;
        HasCounts = counts is not null;
    }

    private async Task ReadAsync(bool refresh = false, bool more = false, bool debounce = false, bool afterWrite = false)
    {
        if (!Current || _actor is not { } actor || _visit is null)
        {
            return;
        }
        EndRead();
        _read = CancellationTokenSource.CreateLinkedTokenSource(_visit.Token);
        var token = _read.Token;
        _checkingAccess = refresh;
        IsLoading = true;
        Error = "";
        if (!afterWrite)
        {
            Notice = "";
        }
        if (!more)
        {
            ResetPage();
        }
        try
        {
            if (debounce)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300), time, token);
            }
            if (refresh)
            {
                await ReadOptionsAsync(actor, token, reuseNames: afterWrite);
            }
            if (!OnPage(token) || !IsAvailable)
            {
                return;
            }
            MediaRequestPage page;
            try
            {
                page = await requests.ListAsync(actor, _filter, _cursor, token);
            }
            catch (SiloApiException ex) when (more && ex.Code == ProblemCodes.InvalidCursor)
            {
                if (!OnPage(token))
                {
                    return;
                }
                // A server-side change invalidated this position. Restart the same filtered list once.
                more = false;
                ResetPage();
                page = await requests.ListAsync(actor, _filter, null, token);
            }
            if (!OnPage(token))
            {
                return;
            }
            if (page.Page is { HasMore: true } && string.IsNullOrWhiteSpace(page.Page.NextCursor))
            {
                ReadFailed(more, AppText.Get("web.admin.errors.requestPageIncomplete"));
                return;
            }
            var rows = page.Items.Where(row => AdminRequestsApi.ValidId(row.Id))
                .Select(row => new AdminRequestRow(row, _names.GetValueOrDefault(row.RequestedByUserId ?? ""), time));
            Rows = [.. Rows.Concat(rows).DistinctBy(row => row.Id, StringComparer.Ordinal)];
            _cursor = page.Page is { HasMore: true, NextCursor: { } next } && _cursors.Add(next) ? next : null;
            HasMore = _cursor is not null;
            _loaded = true;
        }
        catch (Exception ex) when (token.IsCancellationRequested || AdminFailures.IsExpected(ex))
        {
            if (!OnPage(token))
            {
                return;
            }
            if (Refused(ex) || ex is SiloApiException { Status: 404 })
            {
                Unavailable(Refused(ex) ? LibraryErrors.Denied : AppText.Get("web.admin.requests.page.unavailable.detail"));
            }
            else
            {
                ReadFailed(more, AdminFailures.Describe(ex, AppText.Get(more
                    ? "web.admin.requests.queue.moreFailed" : "web.admin.requests.queue.loadFailed.detail")));
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _checkingAccess = false;
                IsLoading = false;
            }
        }
    }

    private void ReadFailed(bool more, string message)
    {
        if (more)
        {
            NoticeIsError = true;
            Notice = message;
        }
        else
        {
            Error = message;
        }
    }

    private async Task ReadOptionsAsync(AdminActor actor, CancellationToken token, bool reuseNames)
    {
        var access = await requests.CapabilitiesAsync(actor, token);
        if (!OnPage(token))
        {
            return;
        }
        if (!access.Available || !access.Allowed || access.State != "available")
        {
            Unavailable(AppText.Get("web.admin.requests.page.unavailable.detail"));
            return;
        }

        // Counts and names can be unavailable independently of the queue. An older server may lack counts.
        RequestQueueCounts? counts = null;
        try
        {
            counts = await requests.CountsAsync(actor, token);
        }
        catch (Exception ex) when (AdminFailures.IsExpected(ex) && !Refused(ex) && !token.IsCancellationRequested)
        {
        }
        if (!OnPage(token))
        {
            return;
        }
        ShowCounts(counts);
        if (_initial)
        {
            _filter = new(counts is { NeedsApproval: 0 } ? AdminRequestView.InProgress : AdminRequestView.Pending);
            _initial = false;
        }

        if (reuseNames && _names.Count > 0)
        {
            // Decisions do not edit accounts. A manual refresh reloads their display names.
            return;
        }
        _names.Clear();
        try
        {
            var names = await users.ListAllAsync(actor, token);
            if (!OnPage(token))
            {
                return;
            }
            foreach (var user in names)
            {
                _names[user.Id] = user.Username;
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) && ex is not SiloApiException { Status: 401 } && !token.IsCancellationRequested)
        {
            // The account id still identifies a request on a server that restricts the user list.
        }
        if (OnPage(token))
        {
            IsAvailable = true;
            NotifyFilter();
        }
    }

    private static bool Refused(Exception error) => error is ProfileChangedException or SiloApiException { Status: 401 or 403 };

    private bool OnPage(CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return false;
        }
        if (Current)
        {
            return true;
        }
        Unavailable(LibraryErrors.Denied);
        return false;
    }
}
