using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Auth;

namespace Granary.Core.ViewModels.Admin;

/// <summary>One page visit with a captured administrator. A session change also closes any open detail or confirmation.</summary>
public abstract partial class AdminPageModel(ISessionManager session, IUiDispatcher ui) : ObservableObject
{
    private CancellationTokenSource? _visit;
    private AdminActor? _actor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ready))]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsError { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ready))]
    public partial bool Active { get; private set; }

    public bool Ready => Active && !Busy;
    public bool HasMessage => Message.Length > 0;
    public Uri? Server => Current ? _actor?.Server : null;

    private bool Current => _visit is not null && _actor is not null && session.State == SessionState.Ready
        && session.Account?.IsAdmin == true && AdminActors.Of(session) == _actor;

    protected bool Live(CancellationToken token) => !token.IsCancellationRequested && Current;

    public Task ActivateAsync()
    {
        Deactivate();
        _actor = AdminActors.Of(session);
        _visit = new CancellationTokenSource();
        session.Changed += OnSessionChanged;
        if (!Current)
        {
            Deny();
            return Task.CompletedTask;
        }
        Active = true;
        return RefreshAsync();
    }

    public void Deactivate()
    {
        session.Changed -= OnSessionChanged;
        var visit = _visit;
        _visit = null;
        _actor = null;
        visit?.Cancel();
        visit?.Dispose();
        Active = false;
        Busy = false;
        Clear();
        Notify("");
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        var visit = _visit;
        if (ui.HasThreadAccess)
        {
            Check();
        }
        else
        {
            ui.Post(Check);
        }
        void Check()
        {
            if (visit is not null && ReferenceEquals(visit, _visit) && !Current)
            {
                Deny();
            }
        }
    }

    private void Deny()
    {
        Deactivate();
        Notify(LibraryErrors.Denied, error: true);
    }

    protected void Notify(string text, bool error = false)
    {
        IsError = error;
        Message = text;
    }

    protected abstract void Clear();
    protected abstract Task ReadAsync(AdminActor actor, CancellationToken token);

    public Task RefreshAsync() => ExecuteAsync(ReadAsync);

    /// <summary>Ignore double clicks and late results. Access failures remove the entire view, including any stale list.</summary>
    protected async Task ExecuteAsync(Func<AdminActor, CancellationToken, Task> action, string? failure = null)
    {
        if (Busy || _visit is not { } visit)
        {
            return;
        }
        if (!Current || _actor is not { } actor)
        {
            Deny();
            return;
        }
        var token = visit.Token;
        Busy = true;
        Notify("");
        try
        {
            await action(actor, token);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException or IOException or UnauthorizedAccessException)
        {
            if (Live(token))
            {
                if (ex is ProfileChangedException or SiloApiException { Status: 401 or 403 })
                {
                    Deny();
                    return;
                }
                Notify(failure ?? LibraryErrors.Describe(ex), error: true);
            }
        }
        finally
        {
            if (ReferenceEquals(visit, _visit))
            {
                Busy = false;
                if (!Current)
                {
                    Deny();
                }
            }
        }
    }
}
