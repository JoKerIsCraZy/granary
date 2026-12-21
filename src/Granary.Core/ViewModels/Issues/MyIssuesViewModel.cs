using System.Text.Json;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Issues;
using Granary.Core.Auth;
using Granary.Core.Issues;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Issues;

/// <summary>The current profile's reports, as the web's pages/Issues.tsx and pages/IssueDetail.tsx.</summary>
public sealed partial class MyIssuesViewModel(ISessionManager session, IUiDispatcher dispatcher, INavigationService navigation,
    IConfirmation confirmation, IssueReporting reporting, IssueInboxApi api, ILogger<MyIssuesViewModel> logger)
    : IssueQueueViewModel(session, dispatcher, navigation, logger)
{
    private bool _comments;
    private bool _shared;

    public override bool IsAdminQueue => false;

    public override string Title => AppText.Get("web.issues.page.title");

    public override string Subtitle => AppText.Get("web.issues.page.subtitle");

    public override string EmptyText => Filter.Length == 0
        ? AppText.Get("web.issues.list.empty.title") + Environment.NewLine + AppText.Get("web.issues.list.empty.detail")
        : AppText.Get("web.issues.list.noMatches");

    public bool CanFix => HasDetail && !Thread.Receipt && Thread.Status == "open";

    public bool CanReopen => HasDetail && !Thread.Receipt && Thread.Status is "resolved" or "dismissed";

    public bool CanComment => HasDetail && !Thread.Receipt && _comments;

    public bool ShowsTrackerNotice => CanComment && _shared;

    public string CommentPlaceholder => ShowsTrackerNotice ? "" : AppText.Get("web.issues.detail.commentPlaceholder");

    private bool CanPost => CanComment && HasMessage && IsIdle;

    protected override void NotifyActions()
    {
        OnPropertyChanged(nameof(CanFix));
        OnPropertyChanged(nameof(CanReopen));
        OnPropertyChanged(nameof(CanComment));
        OnPropertyChanged(nameof(ShowsTrackerNotice));
        OnPropertyChanged(nameof(CommentPlaceholder));
        CommentCommand.NotifyCanExecuteChanged();
    }

    protected override void ClearDetail() => _shared = false;

    protected override void Unavailable()
    {
        reporting.InvalidateOffer();
        base.Unavailable();
    }

    protected override async Task<bool> AuthorizeAsync(CancellationToken token)
    {
        var status = await reporting.ReadAsync(token);
        Check(token);
        _comments = status.CommentsSupported;
        return status.CanReport;
    }

    protected override async Task ReadRowsAsync(string? cursor, CancellationToken token)
    {
        var page = await api.ListAsync(Owner, Filter, cursor, token);
        Check(token);
        ShowRows(page.Items.Select(IssueText.Row), page.Page);
    }

    protected override async Task ReadDetailAsync(string id, CancellationToken token) =>
        ShowReport(id, await api.ReadAsync(Owner, id, token), token);

    private void ShowReport(string id, ViewerIssue report, CancellationToken token)
    {
        Check(token);
        if (report.Id != id)
        {
            throw new JsonException();
        }
        // The individual report says whether comments are relayed. A new report's sharing policy may be different.
        _shared = report.CommentsSharedWithTracker;
        if (report.Receipt)
        {
            Message = "";
        }
        Thread = IssueText.Thread(report);
    }

    [RelayCommand(CanExecute = nameof(CanPost))]
    private Task CommentAsync() => CanPost ? WriteAsync(async token =>
    {
        string id = Thread.Id;
        await api.CommentAsync(Owner, id, Message.Trim(), ShowsTrackerNotice, token);
        Check(token);
        Message = "";
        await ReadDetailAsync(id, token);
    }) : Task.CompletedTask;

    [RelayCommand]
    private Task FixAsync() => CanFix ? ChangeAsync(reopen: false) : Task.CompletedTask;

    [RelayCommand]
    private Task ReopenAsync() => CanReopen ? ChangeAsync(reopen: true) : Task.CompletedTask;

    // Fixed for me can leave the issue open. Only the server knows whether it closed.
    private Task ChangeAsync(bool reopen) => WriteAsync(async token =>
    {
        string id = Thread.Id;
        try
        {
            var report = await api.ChangeAsync(Owner, id, reopen, token);
            ShowReport(id, report, token);
            Notice = AppText.Get(reopen ? "web.issues.detail.reopened" : "web.issues.detail.fixedThanks");
        }
        catch (SiloApiException ex) when (reopen && ex.Code != ProblemCodes.CapabilityDisabled
            && (ex.Status == 409 || (ex.Status == 429 && ex.RetryAfter is null)))
        {
            Check(token);
            Error = AppText.Get(ex.Status == 409 ? "web.issues.detail.reopenConflict" : "web.issues.report.error.quota");
        }
    });

    [RelayCommand]
    private Task WithdrawAsync() => WriteAsync(async token =>
    {
        if (await confirmation.AskAsync(AppText.Get("web.issues.detail.withdrawConfirm.title"),
            AppText.Get("web.issues.detail.withdrawConfirm.description"), AppText.Get("web.issues.detail.withdraw")))
        {
            Check(token);
            await api.WithdrawAsync(Owner, Thread.Id, token);
            await RemovedAsync(AppText.Get("web.issues.detail.withdrawn"), token);
        }
    });
}
