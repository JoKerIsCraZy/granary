using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Api.Issues;
using Granary.Core.Auth;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Issues;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Admin;

/// <summary>As the web's pages/admin-issues/IssueQueue.tsx and IssueSheet.tsx. Never reads the viewer's personal queue.</summary>
public sealed partial class AdminIssuesViewModel(ISessionManager session, IUiDispatcher dispatcher, INavigationService navigation,
    IConfirmation confirmation, AccountPermissions permissions, AdminIssuesApi api, ILogger<AdminIssuesViewModel> logger)
    : IssueQueueViewModel(session, dispatcher, navigation, logger)
{
    private static readonly string[] CategoryKeys = [IssueCategories.Video, IssueCategories.Audio, IssueCategories.Subtitles,
        IssueCategories.Metadata, IssueCategories.Version, IssueCategories.Other];
    private AdminIssueCounts? _counts;
    private string? _category;
    private string _search = "";
    private string? _trackerState;
    private string _version = "";

    private AdminActor Actor => new(Owner.Server, Owner.AccountId, Owner.ProfileId);

    public override bool IsAdminQueue => true;

    public override string Title => AppText.Get("web.admin.issues.page.title");

    public override string Subtitle => AppText.Get("web.admin.issues.page.subtitle");

    public override string EmptyText => _category is not null || _search.Length > 0
        ? AppText.Get("web.admin.issues.queue.noMatches") + Environment.NewLine + AppText.Get("web.admin.issues.queue.noMatchesDetail")
        : AppText.Get(Filter switch
        {
            "resolved" => "web.admin.issues.queue.empty.resolved",
            "dismissed" => "web.admin.issues.queue.empty.dismissed",
            _ => "web.admin.issues.queue.empty.open",
        });

    public IReadOnlyList<string> Categories { get; } =
        [AppText.Get("web.admin.issues.queue.allCategories"), .. CategoryKeys.Select(ReportProblemText.Category)];

    public int OpenCount => _counts?.Open ?? 0;

    public bool HasOpen => OpenCount > 0;

    public bool ReportingOff => _counts is { Enabled: false };

    public Uri? SettingsServer => IsAvailable && ReportingOff ? Owner.Server : null;

    public string OpenLabel => NumberText.Grouped(OpenCount);

    public string MenuName => AppText.Get("web.admin.shell.nav.page.issues.label")
        + (HasOpen ? AppText.Get("web.admin.issues.nav.openBadge", ("count", OpenCount), ("count_text", OpenLabel)) : "");

    /// <summary>The sidebar needs the badge and permission, not the reports themselves.</summary>
    public Task OpenMenuAsync() => StartAsync(null, menuOnly: true);

    public Task EnterQueueAsync()
    {
        MenuOnly = false;
        return IsAvailable ? RefreshCommand.ExecuteAsync(null) : OpenAsync();
    }

    public void LeaveQueue()
    {
        MenuOnly = true;
        ClearPage();
    }

    protected override void ClearPage()
    {
        _category = null;
        _search = "";
        if (!IsAvailable)
        {
            ShowCounts(null);
        }
        base.ClearPage();
    }

    protected override string FilterLabel(string status)
    {
        int count = status switch { "resolved" => _counts?.Resolved ?? 0, "dismissed" => _counts?.Dismissed ?? 0, _ => OpenCount };
        return $"{IssueText.Status(status)}  {NumberText.Grouped(count)}";
    }

    [ObservableProperty]
    public partial IReadOnlyList<AdminReportRow> Reports { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> Audiences { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReplyCommand))]
    public partial int AudienceIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTracker))]
    public partial IReadOnlyList<IssueFact> Tracker { get; private set; } = [];

    public bool HasTracker => Tracker.Count != 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTrackerLink))]
    public partial Uri? TrackerLink { get; private set; }

    [ObservableProperty]
    public partial string TrackerId { get; private set; } = "";

    public bool HasTrackerLink => TrackerLink is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFiles))]
    public partial IReadOnlyList<IssueFact> Files { get; private set; } = [];

    public bool HasFiles => Files.Count != 0;

    [ObservableProperty]
    public partial string FilesLabel { get; private set; } = "";

    public bool CanClose => HasDetail && Thread.Status == "open" && _version.Length > 0;

    public bool CanReopen => HasDetail && Thread.Status is "resolved" or "dismissed" && _version.Length > 0;

    public bool CanForward => CanClose && _trackerState is "failed" or "unsupported";

    private bool CanReply => IsIdle && HasDetail && HasMessage && Reports.Count > 0 && AudienceIndex >= 0 && AudienceIndex <= Reports.Count;

    protected override void NotifyActions()
    {
        OnPropertyChanged(nameof(CanClose));
        OnPropertyChanged(nameof(CanReopen));
        OnPropertyChanged(nameof(CanForward));
        ReplyCommand.NotifyCanExecuteChanged();
    }

    protected override void ClearDetail()
    {
        _version = "";
        _trackerState = null;
        Reports = [];
        Tracker = [];
        Files = [];
        FilesLabel = "";
        TrackerLink = null;
        TrackerId = "";
        Audiences = [];
        AudienceIndex = 0;
    }

    protected override async Task<bool> AuthorizeAsync(CancellationToken token)
    {
        if (!await permissions.IsActingAdminAsync(token))
        {
            throw new ProfileChangedException();
        }
        Check(token);
        await ReadCountsAsync(token);
        // As in the web's IssueQueue, enabled governs the viewer's reporting. Existing issues stay manageable.
        return true;
    }

    private async Task ReadCountsAsync(CancellationToken token)
    {
        var counts = await api.CountsAsync(Actor, token);
        Check(token);
        ShowCounts(counts);
    }

    private void ShowCounts(AdminIssueCounts? counts)
    {
        _counts = counts;
        OnPropertyChanged(nameof(OpenCount));
        OnPropertyChanged(nameof(HasOpen));
        OnPropertyChanged(nameof(OpenLabel));
        OnPropertyChanged(nameof(MenuName));
        OnPropertyChanged(nameof(ReportingOff));
        OnPropertyChanged(nameof(Filters));
    }

    /// <summary>Opening a row cancels the search delay. Keep its latest text for Back and for the list after deletion.</summary>
    public Task ShowFromQueueAsync(string id, string search)
    {
        ArgumentNullException.ThrowIfNull(search);
        if (!ValidId(id) || MenuOnly || !IsAvailable || HasDetail || search.Length > 200)
        {
            return Task.CompletedTask;
        }
        string query = search.Trim();
        if (query != _search)
        {
            _search = query;
            // These rows and their continuation belong to the previous query, even if opening the detail fails.
            ResetRows();
        }
        return ShowAsync(id);
    }

    public Task SearchAsync(string search, int categoryIndex) =>
        SearchAsync(search, categoryIndex > 0 && categoryIndex <= CategoryKeys.Length ? CategoryKeys[categoryIndex - 1] : null);

    internal Task SearchAsync(string search, string? category)
    {
        ArgumentNullException.ThrowIfNull(search);
        if (MenuOnly || !IsAvailable || HasDetail || search.Length > 200 || (category is not null && !CategoryKeys.Contains(category)))
        {
            return Task.CompletedTask;
        }
        _category = category;
        _search = search.Trim();
        return FilterAsync(Filter);
    }

    protected override async Task ReadRowsAsync(string? cursor, CancellationToken token)
    {
        var page = await api.ListAsync(Actor, Filter, _category, _search, cursor, token);
        Check(token);
        ShowRows(page.Items.Select(issue => AdminIssueText.Row(issue, Owner.Server)), page.Page);
    }

    protected override async Task ReadDetailAsync(string id, CancellationToken token)
    {
        var result = await api.ReadAsync(Actor, id, token);
        Check(token);
        var issue = result.Value;
        if (issue.Id != id || string.IsNullOrWhiteSpace(result.Version) || result.Version == "*")
        {
            throw new JsonException();
        }
        string? recipient = AudienceIndex > 0 && AudienceIndex <= Reports.Count ? Reports[AudienceIndex - 1].Id : null;
        _version = result.Version;
        _trackerState = issue.Tracker?.State;
        TrackerLink = _trackerState is not (null or "none") && issue.Tracker?.ExternalId is { Length: > 0 }
            && Uri.TryCreate(issue.Tracker.ExternalUrl, UriKind.Absolute, out var link)
            && link.Scheme is "http" or "https" && link.UserInfo.Length == 0 && link.Host.Length != 0 ? link : null;
        TrackerId = HasTrackerLink ? issue.Tracker?.ExternalId ?? "" : "";
        Tracker = AdminIssueText.Tracker(issue.Tracker, HasTrackerLink);
        Files = AdminIssueText.Files(issue);
        FilesLabel = AppText.Get(issue.FolderPaths.Count != 0 ? "web.admin.issues.sheet.foldersHeading" : "web.admin.issues.sheet.filesHeading",
            ("count", Files.Count));
        Reports = [.. issue.Reports.Where(report => ValidId(report.Id)).Select(AdminIssueText.Report)];
        Audiences = [AppText.Get("web.admin.issues.reply.everyone"),
            .. Reports.Select(r => AppText.Get("web.admin.issues.reply.onlyReporter", ("name", r.Name)))];
        AudienceIndex = recipient is null ? 0 : Reports.ToList().FindIndex(r => r.Id == recipient) + 1;
        if (recipient is not null && AudienceIndex == 0)
        {
            // A withdrawn report's private reply must never become a reply to everybody.
            Message = "";
        }
        Thread = AdminIssueText.Thread(issue, Reports);
    }

    public bool ChooseReporter(string reportId)
    {
        int index = Reports.ToList().FindIndex(r => r.Id == reportId);
        if (index < 0 || !IsIdle || !HasDetail)
        {
            return false;
        }
        AudienceIndex = index + 1;
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanReply))]
    private Task ReplyAsync() => CanReply ? WriteAsync(async token =>
    {
        string id = Thread.Id;
        string? recipient = AudienceIndex == 0 ? null : Reports[AudienceIndex - 1].Id;
        await api.ReplyAsync(Actor, id, Message.Trim(), recipient, token);
        Check(token);
        Message = "";
        await ReadDetailAsync(id, token);
    }) : Task.CompletedTask;

    public Task ChangeStatusAsync(string status, string? note)
    {
        bool allowed = status == "open" ? CanReopen : CanClose && status is "resolved" or "dismissed";
        if (!allowed || note is { Length: > IssueReportCreate.DescriptionMax })
        {
            return Task.CompletedTask;
        }
        string? message = status == "open" || string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        return GuardedAsync(async (id, version, token) =>
        {
            await api.ChangeAsync(Actor, id, version, status, message, token);
            Check(token);
            await ReadDetailAsync(id, token);
            await ReadCountsAsync(token);
        });
    }

    [RelayCommand]
    private Task ForwardAsync() => CanForward ? WriteAsync(async token =>
    {
        string id = Thread.Id;
        await api.ForwardAsync(Actor, id, token);
        Check(token);
        await ReadDetailAsync(id, token);
    }) : Task.CompletedTask;

    [RelayCommand]
    private Task DeleteAsync() => GuardedAsync(async (id, version, token) =>
    {
        if (await confirmation.AskAsync(AppText.Get("web.admin.issues.sheet.deleteConfirm.title"),
            AppText.Get("web.admin.issues.sheet.deleteConfirm.description"), AppText.Get("web.admin.issues.sheet.delete")))
        {
            Check(token);
            await api.DeleteAsync(Actor, id, version, token);
            await RemovedAsync(AppText.Get("web.admin.issues.toast.deleted"), token);
            await ReadCountsAsync(token);
        }
    });

    // A report added or withdrawn since opening also changes the ETag. Show the new issue and let the admin decide again.
    private Task GuardedAsync(Func<string, string, CancellationToken, Task> write) => WriteAsync(async token =>
    {
        string id = Thread.Id;
        try
        {
            await write(id, _version, token);
        }
        catch (SiloApiException ex) when (ex.Status == 412)
        {
            Check(token);
            ClearDetail();
            Message = "";
            Thread = IssueThread.Empty;
            await ReadDetailAsync(id, token);
            Error = AppText.Get("web.admin.issues.errors.reloadFirst");
        }
    });
}
