using System.ComponentModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Issues;
using Granary.Core.Auth;
using Granary.Core.Issues;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Issues;

/// <summary>A category of the report dialog, as one of the web's round chips; one is chosen at a time.</summary>
public sealed partial class ReportCategoryChoice(string value, string label) : ObservableObject
{
    public string Value { get; } = value;

    public string Label { get; } = label;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// "Report an issue" in a title page's More menu and the dialog it opens, as the web's (<c>ActionBar.tsx</c> and
/// <c>components/issues/ReportProblemDialog.tsx</c>): a category, the version for a movie or episode with several, an
/// optional note (required for Other), then one report sent to the server. Offered only while the server takes reports
/// from this profile (<see cref="IssueReporting"/>). Each opening reads that again, and the dialog cannot send until the
/// read is in, so what it says about the issue tracker matches where the report goes.
/// </summary>
public sealed partial class ReportProblemViewModel : ObservableObject
{
    private readonly IssueReporting _reporting;
    private readonly IssuesApi _api;
    private readonly ISessionManager _session;
    private readonly ILogger<ReportProblemViewModel> _logger;
    private ItemDetailViewModel? _page;
    private ReportProblemRequest? _request;
    // The server and profile the dialog was opened for: the report is theirs only.
    private (string? ServerId, string? ProfileId, Uri? Server) _openedFor;
    // Counts the openings: what an earlier one read is dropped.
    private int _opening;
    // One submission keeps its id across retries, so a retry after a lost answer finds the report the first try made. A
    // changed report starts a new submission (the web's fingerprint).
    private (string Id, IssueReportCreate Body)? _submission;

    public ReportProblemViewModel(IssueReporting reporting, IssuesApi api, ISessionManager session, ILogger<ReportProblemViewModel> logger)
    {
        _reporting = reporting;
        _api = api;
        _session = session;
        _logger = logger;
    }

    /// <summary>The More menu's entry: "Report an issue".</summary>
    public static string EntryLabel => AppText.Get("web.issues.actions.reportProblem");

    /// <summary>The page's More menu offers it: the page has a title reports cover, and the server takes reports from this profile.</summary>
    [ObservableProperty]
    public partial bool IsOffered { get; private set; }

    /// <summary>The read of the status the last attach started, for tests.</summary>
    internal Task Refreshing { get; private set; } = Task.CompletedTask;

    /// <summary>The fresh read of the status the last opening started, for tests.</summary>
    internal Task Opening { get; private set; } = Task.CompletedTask;

    public string Title => AppText.Get("web.issues.report.title");

    /// <summary>The title as the dialog names it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSubject))]
    public partial string Subject { get; private set; } = "";

    public bool HasSubject => Subject.Length > 0;

    /// <summary>Who sees the report: the admins, and the issue tracker they use when one is connected.</summary>
    [ObservableProperty]
    public partial string Intro { get; private set; } = "";

    public string CategoryHeading => AppText.Get("web.issues.report.categoryLabel");

    /// <summary>The server's categories in its order, each once.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ReportCategoryChoice> Categories { get; private set; } = [];

    /// <summary>The chosen category; null until one is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoteLabel), nameof(ShowsNoteHint))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string? Category { get; private set; }

    public string VersionLabel => AppText.Get("web.issues.report.versionLabel");

    /// <summary>All versions, then the title's files.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsVersions))]
    public partial IReadOnlyList<ReportVersionChoice> Versions { get; private set; } = [];

    /// <summary>A movie or episode with two or more files has the picker.</summary>
    public bool ShowsVersions => Versions.Count > 2;

    /// <summary>The chosen entry of <see cref="Versions"/>; 0 is all versions.</summary>
    [ObservableProperty]
    public partial int VersionIndex { get; set; }

    /// <summary>The note as typed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsNoteHint), nameof(NoteIsTooLong))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string Note { get; set; } = "";

    /// <summary>"Details (optional)", or "Details" where Other needs them.</summary>
    public string NoteLabel => Category == IssueCategories.Other
        ? AppText.Get("web.issues.report.noteLabelRequired")
        : AppText.Get("web.issues.report.noteLabel");

    public string NotePlaceholder => AppText.Get("web.issues.report.notePlaceholder");

    /// <summary>Other is chosen and the note is empty.</summary>
    public bool ShowsNoteHint => NeedsNote && !NoteIsTooLong;

    public string NoteHint => AppText.Get("web.issues.report.noteRequiredHint");

    public bool NoteIsTooLong => Note.Length > IssueReportCreate.DescriptionMax;

    public string NoteTooLongText => AppText.Get("web.issues.report.noteTooLong", ("max", IssueReportCreate.DescriptionMax));

    /// <summary>The fresh read of the status is on its way.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial bool IsReadingStatus { get; private set; }

    /// <summary>Why the fresh read failed; empty while it did not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusError))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string StatusError { get; private set; } = "";

    public bool HasStatusError => StatusError.Length > 0;

    public string TryAgainLabel => AppText.Get("common.tryAgain");

    /// <summary>The report is on its way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SendLabel), nameof(IsEditable))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial bool IsSending { get; private set; }

    /// <summary>The form takes changes: not while the report is on its way.</summary>
    public bool IsEditable => !IsSending;

    public string SendLabel => IsSending ? AppText.Get("web.issues.report.sending") : AppText.Get("web.issues.report.send");

    public string CancelLabel => AppText.Get("common.cancel");

    public string DoneLabel => AppText.Get("common.done");

    /// <summary>Why the last send failed; empty while it did not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; private set; } = "";

    public bool HasError => Error.Length > 0;

    /// <summary>The report went through: the dialog says so, with Done.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    public partial bool IsSent { get; private set; }

    /// <summary>The form shows, not the confirmation.</summary>
    public bool IsEditing => !IsSent;

    public string SentTitle => AppText.Get("web.issues.report.sent.title");

    public string SentText => AppText.Get("web.issues.report.sent.description");

    /// <summary>The dialog is to close: Cancel or Done, reporting turned off, or the profile it was for left.</summary>
    [ObservableProperty]
    public partial bool IsDone { get; private set; } = true;

    private bool NeedsNote => Category == IssueCategories.Other && Note.Trim().Length == 0;

    // A list that clears its selection while its items are replaced writes -1 back: that is all versions.
    partial void OnVersionIndexChanged(int value)
    {
        if (value < 0)
        {
            VersionIndex = 0;
        }
    }

    /// <summary>Follows <paramref name="page"/>: the entry shows once its title is read and the server takes reports.</summary>
    public void Attach(ItemDetailViewModel page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (ReferenceEquals(_page, page))
        {
            return;
        }
        Detach();
        _page = page;
        page.PropertyChanged += OnPageChanged;
        _reporting.Changed += OnReportingChanged;
        ShowOffered();
        Refreshing = RefreshAsync();
    }

    /// <summary>Lets go of the page; an open dialog closes.</summary>
    public void Detach()
    {
        if (_page is not { } page)
        {
            return;
        }
        _page = null;
        page.PropertyChanged -= OnPageChanged;
        _reporting.Changed -= OnReportingChanged;
        IsOffered = false;
        Finish();
    }

    /// <summary>Opens the dialog for the page with a new report: false when the page offers none.</summary>
    public bool Open()
    {
        if (!IsOffered || _page?.ReportRequest() is not { } request || _session.ActiveServer is not { } server)
        {
            return false;
        }
        int opening = ++_opening;
        _request = request;
        _openedFor = (server.Id, _session.ProfileId, server.BaseUri);
        _submission = null;
        Subject = request.Subject;
        Category = null;
        foreach (var choice in Categories)
        {
            choice.IsSelected = false;
        }
        Note = "";
        Error = "";
        IsSent = false;
        IsSending = false;
        Versions = [new ReportVersionChoice(null, AppText.Get("web.issues.version.all")), .. request.Versions];
        int picked = request.PickedFileId is { } fileId ? Versions.ToList().FindIndex(v => v.FileId == fileId) : -1;
        VersionIndex = ShowsVersions && picked > 0 ? picked : 0;
        Show(_reporting.Status);
        IsDone = false;
        Opening = ReadStatusAsync(opening);
        return true;
    }

    [RelayCommand]
    private void ChooseCategory(ReportCategoryChoice? choice)
    {
        if (choice is null || IsSending)
        {
            return;
        }
        foreach (var category in Categories)
        {
            category.IsSelected = ReferenceEquals(category, choice);
        }
        Category = choice.Value;
    }

    [RelayCommand]
    private Task RetryStatusAsync() => ReadStatusAsync(_opening);

    /// <summary>Cancel or Done: the dialog closes.</summary>
    [RelayCommand]
    private void Finish()
    {
        _opening++;
        IsDone = true;
    }

    private bool CanSend() => Category is not null && !NeedsNote && !NoteIsTooLong && !IsSending && !IsReadingStatus && !HasStatusError;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        if (!CanSend() || _request is not { } request || Category is not { } category)
        {
            return;
        }
        if (!StillTheirs())
        {
            Finish();
            return;
        }
        var (serverId, profileId, server) = _openedFor;
        var body = Body(request, category);
        if (_submission is not { } submission || submission.Body != body)
        {
            submission = (Guid.NewGuid().ToString(), body);
            _submission = submission;
        }
        int opening = _opening;
        IsSending = true;
        Error = "";
        try
        {
            await _api.CreateAsync(server!, profileId!, body with { SubmissionId = submission.Id });
            if (opening == _opening)
            {
                IsSent = true;
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogWarning("An issue report was not taken: {Error}", ex is SiloApiException api ? $"{api.Status} {api.Code}" : ex.GetType().Name);
            if (ex is SiloApiException { Code: ProblemCodes.CapabilityDisabled })
            {
                _reporting.TurnedOff(serverId, profileId);
            }
            if (opening == _opening)
            {
                Error = Refusal(ex);
            }
        }
        finally
        {
            IsSending = false;
        }
    }

    // The body without its submission id, which only a changed report renews. A note of spaces and all versions are left out;
    // a version only where the picker shows.
    private IssueReportCreate Body(ReportProblemRequest request, string category)
    {
        string note = Note.Trim();
        string? fileId = ShowsVersions && VersionIndex > 0 && VersionIndex < Versions.Count ? Versions[VersionIndex].FileId : null;
        return new IssueReportCreate
        {
            SubmissionId = "",
            Target = new IssueTargetRef(request.Kind, request.ContentId),
            Category = category,
            Description = note.Length > 0 ? note : null,
            MediaFileId = fileId,
        };
    }

    /// <summary>
    /// What the dialog says to a refused report, as the web's <c>issueCreateRefusal</c>: a title the viewer can no longer
    /// open, reporting turned off, and the two 429s. One with <c>Retry-After</c> clears with time (the daily limit, or
    /// throttling); one without is the open-report limit, which clears as issues are resolved.
    /// </summary>
    private static string Refusal(Exception ex) => ex switch
    {
        SiloApiException { Status: 404 } => AppText.Get("web.issues.report.error.unavailable"),
        SiloApiException { Code: ProblemCodes.CapabilityDisabled } => AppText.Get("web.issues.report.error.disabled"),
        SiloApiException { Status: 429, RetryAfter: not null } => AppText.Get("web.issues.report.error.later"),
        SiloApiException { Status: 429 } => AppText.Get("web.issues.report.error.quota"),
        SiloApiException { Status: not (401 or 403) } or JsonException => AppText.Get("web.issues.report.error.generic"),
        _ => LibraryErrors.Describe(ex),
    };

    // Reads the status again for the opening: Send waits for it, a failure shows with Try again, and reporting found off
    // closes the dialog and takes the entry away.
    private async Task ReadStatusAsync(int opening)
    {
        IsReadingStatus = true;
        StatusError = "";
        try
        {
            var status = await _reporting.ReadAsync();
            if (opening != _opening)
            {
                return;
            }
            Show(status);
            if (!status.CanReport)
            {
                Finish();
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogInformation("The issue reporting status could not be read again: {Error}", ex.GetType().Name);
            if (opening == _opening)
            {
                StatusError = LibraryErrors.Describe(ex);
            }
        }
        finally
        {
            if (opening == _opening)
            {
                IsReadingStatus = false;
            }
        }
    }

    // The intro and the categories of a status; a chosen category stays chosen while the server still offers it.
    private void Show(IssueFeatureStatus? status)
    {
        Intro = AppText.Get(status?.SharedWithTracker == true ? "web.issues.report.descriptionTracker" : "web.issues.report.description");
        var values = (status?.Categories ?? []).Select(IssueCategories.KnownOrOther).Distinct().ToList();
        if (Categories.Select(c => c.Value).SequenceEqual(values))
        {
            return;
        }
        Categories = [.. values.Select(v => new ReportCategoryChoice(v, ReportProblemText.Category(v)) { IsSelected = v == Category })];
        if (Category is not null && !values.Contains(Category))
        {
            Category = null;
        }
    }

    private bool StillTheirs() => _session.State == SessionState.Ready
        && _session.ActiveServer?.Id == _openedFor.ServerId && _session.ProfileId == _openedFor.ProfileId;

    private async Task RefreshAsync()
    {
        try
        {
            await _reporting.GetAsync();
        }
        catch (OperationCanceledException)
        {
            // Nobody waits for it: a cancelled read leaves the entry away.
        }
        ShowOffered();
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ItemDetailViewModel.State))
        {
            ShowOffered();
        }
    }

    private void OnReportingChanged(object? sender, EventArgs e) => ShowOffered();

    private void ShowOffered() => IsOffered = _page?.ReportRequest() is not null && _reporting.Status?.CanReport == true;
}
