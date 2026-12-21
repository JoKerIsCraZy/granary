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
/// "Report an issue" on a title page or in the player, as the web's <c>components/issues/ReportProblemDialog.tsx</c>:
/// a category, the version playing or one picked on the page, an optional note (required for Other), then one report
/// sent to the server. Offered only while the server takes reports from this profile (<see cref="IssueReporting"/>).
/// Each opening reads that again, and the dialog cannot send until the
/// read is in, so what it says about the issue tracker matches where the report goes.
/// </summary>
public sealed partial class ReportProblemViewModel : ObservableObject
{
    private readonly IssueReporting _reporting;
    private readonly IssuesApi _api;
    private readonly ISessionManager _session;
    private readonly ILogger<ReportProblemViewModel> _logger;
    private ItemDetailViewModel? _page;
    private PlayerViewModel? _player;
    private ReportProblemRequest? _request;
    private IssueReporter? _openedFor;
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

    /// <summary>The title's More menu and the player's settings both offer "Report an issue".</summary>
    public static string EntryLabel => AppText.Get("web.issues.actions.reportProblem");

    /// <summary>The page or player has a title reports cover, and the server takes reports from this viewer.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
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

    /// <summary>What goes with the report, followed by who sees it once this opening's status is in.</summary>
    public string Included => AppText.Get(_request?.Playback is null ? "web.issues.report.titleIncluded" : "web.issues.report.playbackIncluded");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Disclosure))]
    public partial string Intro { get; private set; } = "";

    public string Disclosure => Intro.Length == 0 ? Included : $"{Included} {Intro}";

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
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial bool IsSent { get; private set; }

    /// <summary>The form shows, not the confirmation.</summary>
    public bool IsEditing => !IsSent;

    public string SentTitle => AppText.Get("web.issues.report.sent.title");

    public string SentText => AppText.Get("web.issues.report.sent.description");

    /// <summary>The dialog is to close: Cancel or Done, reporting turned off, or the profile it was for left.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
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

    /// <summary>Follows each title the player starts. A direct source or download never needs the capability.</summary>
    public void Attach(PlayerViewModel player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (ReferenceEquals(_player, player))
        {
            return;
        }
        Detach();
        _player = player;
        player.PropertyChanged += OnPlayerChanged;
        _reporting.Changed += OnReportingChanged;
        FollowStream();
    }

    /// <summary>Lets go of the page or player. An open dialog closes.</summary>
    public void Detach()
    {
        if (_page is { } page)
        {
            page.PropertyChanged -= OnPageChanged;
            _page = null;
        }
        if (_player is { } player)
        {
            player.PropertyChanged -= OnPlayerChanged;
            _player = null;
        }
        _reporting.Changed -= OnReportingChanged;
        IsOffered = false;
        Finish();
    }

    /// <summary>Opens the dialog with a new report for the title on the page or in the player.</summary>
    public bool Open()
    {
        if (!IsDone || !IsOffered || IssueReporter.Of(_session) is not { } viewer || _reporting.Status?.CanReport != true
            || (_player is not null && _player.ReportSource?.Viewer != viewer)
            || (_page?.ReportRequest() ?? _player?.ReportRequest()) is not { } request)
        {
            return false;
        }
        int opening = ++_opening;
        _request = request;
        _openedFor = viewer;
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
        Intro = "";
        ShowCategories(_reporting.Status);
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
        _request = null;
        _submission = null;
        _openedFor = null;
        IsDone = true;
    }

    private bool CanSend() => !IsDone && !IsSent && IsOffered && Category is not null && !NeedsNote && !NoteIsTooLong
        && !IsSending && !IsReadingStatus && !HasStatusError;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        if (!CanSend() || _request is not { } request || Category is not { } category)
        {
            return;
        }
        if (_openedFor is not { } viewer || viewer != IssueReporter.Of(_session))
        {
            IsOffered = false;
            Finish();
            return;
        }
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
            await _api.CreateAsync(viewer, body with { SubmissionId = submission.Id });
            if (opening == _opening)
            {
                IsSent = true;
            }
        }
        catch (ProfileChangedException)
        {
            // The credentials changed as the write went out. The handler refused to send it.
            if (opening == _opening)
            {
                IsOffered = false;
                Finish();
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogWarning("An issue report was not taken: {Error}", ex is SiloApiException api ? $"{api.Status} {api.Code}" : ex.GetType().Name);
            if (ex is SiloApiException { Code: ProblemCodes.CapabilityDisabled })
            {
                _reporting.TurnedOff(viewer);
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
    // the player always names the version it was showing when the viewer chose to report.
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
            MediaFileId = request.Playback?.FileId ?? fileId,
            PositionMs = request.Playback?.PositionMs,
            PlaybackSessionId = request.Playback?.SessionId,
            ClientObservations = request.Playback?.Observations,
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
            if (!status.CanReport || _openedFor != IssueReporter.Of(_session))
            {
                IsOffered = false;
                Finish();
                return;
            }
            ShowCategories(status);
            Intro = AppText.Get(status.SharedWithTracker ? "web.issues.report.descriptionTracker" : "web.issues.report.description");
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

    // A chosen category stays chosen while the server still offers it.
    private void ShowCategories(IssueFeatureStatus? status)
    {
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

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.ReportSource))
        {
            FollowStream();
        }
        else if ((e.PropertyName is nameof(PlayerViewModel.Phase) or nameof(PlayerViewModel.HasLeft))
            && _player is not { IsPlaying: true, HasLeft: false })
        {
            // The viewer left or a new title is starting. An open draft was for the title before.
            IsOffered = false;
            Finish();
        }
    }

    private void FollowStream()
    {
        ShowOffered();
        if (CanReportStream)
        {
            Refreshing = RefreshAsync();
        }
    }

    private bool CanReportStream => _player?.ReportSource is { } source && source.Viewer == IssueReporter.Of(_session);

    private void OnReportingChanged(object? sender, EventArgs e) => ShowOffered();

    private void ShowOffered() => IsOffered = _reporting.Status?.CanReport == true && (_page?.ReportRequest() is not null || CanReportStream);
}
