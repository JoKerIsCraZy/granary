using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Auth;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Admin;

/// <summary>Admin → Insights → Problems. The three tables page independently within the same report.</summary>
public sealed partial class AdminInsightsViewModel(ISessionManager session, AdminInsightsApi api, TimeProvider time,
    ILogger<AdminInsightsViewModel> logger) : ObservableObject
{
    private CancellationTokenSource? _run;
    private AdminActor? _actor;
    private InsightFilters? _filters;
    private TimeZoneInfo _reportZone = TimeZoneInfo.Utc;
    private ProblemOptions _options = new();
    private bool _paged;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReport), nameof(IsUnavailable))]
    public partial LibraryLoadState State { get; private set; }

    public bool HasReport => State == LibraryLoadState.Ready;

    public bool IsUnavailable => State == LibraryLoadState.Unavailable;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRead))]
    public partial bool IsLoading { get; private set; }

    public bool CanRead => !IsLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; private set; } = "";

    public bool HasError => ErrorText.Length > 0;

    [ObservableProperty]
    public partial IReadOnlyList<ProblemChip> Chips { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ProblemGroupRow> Groups { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<AdminInsightRow> Problems { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<AdminInsightRow> Refusals { get; private set; } = [];

    [ObservableProperty]
    public partial ProblemChart ProblemChart { get; private set; } = new();

    [ObservableProperty]
    public partial ProblemChart RefusalChart { get; private set; } = new();

    public bool IsEmpty => Problems.Count == 0 && Refusals.Count == 0;

    public bool HasGroups => Groups.Count > 0;

    public bool HasProblems => Problems.Count > 0;

    public bool HasRefusals => Refusals.Count > 0;

    public bool ShowRefusals => HasRefusals || RefusalChart.Available;

    public string ProblemEmptyText => ProblemsPage.Kind is not null ? AppText.Get("web.search.noMatches") : EmptyText;

    public Task LoadAsync(InsightFilters filters, bool refresh, bool reset)
    {
        Deactivate();
        _filters = filters;
        _actor = AdminActors.Of(session);
        _run = new CancellationTokenSource();
        _options = reset ? new ProblemOptions() : _options.First();
        State = LibraryLoadState.Loading;
        return ReadAsync(_options, initial: true, refresh);
    }

    public void Deactivate()
    {
        _run?.Cancel();
        _run?.Dispose();
        _run = null;
        _actor = null;
        _filters = null;
        State = LibraryLoadState.Idle;
        IsLoading = false;
        ErrorText = "";
        Groups = [];
        Problems = [];
        Refusals = [];
        Chips = [];
        Cards = [];
        ProblemChart = new();
        RefusalChart = new();
        _options = _options.First();
        CloseSession();
    }

    private async Task ReadAsync(ProblemOptions selected, bool initial = false, bool refresh = false)
    {
        if (_run is null || _filters is not { } filters)
        {
            return;
        }
        var token = _run.Token;
        IsLoading = true;
        ErrorText = "";
        CloseSession();
        try
        {
            if (_actor is not { } actor)
            {
                Denied();
                return;
            }
            if (!StillActive(actor, token))
            {
                return;
            }
            if (initial)
            {
                var capability = await api.CapabilitiesAsync(actor, token);
                if (!StillActive(actor, token))
                {
                    return;
                }
                if (!capability.Available || capability.Allowed == false || !capability.Problems)
                {
                    State = LibraryLoadState.Unavailable;
                    return;
                }
                _paged = capability.ProblemsPage;
                if (!_paged)
                {
                    selected = selected.With(new(ProblemList.Problems)).With(new(ProblemList.Refusals));
                }
            }

            // A retention sweep can remove an entire page. Retry once from the start, as for an expired cursor.
            while (true)
            {
                AdminProblemsReport report;
                try
                {
                    report = await api.ProblemsAsync(actor, Query(filters, selected, refresh), _paged, token);
                }
                catch (SiloApiException ex) when (ex.Code == ProblemCodes.InvalidCursor && selected.HasCursor)
                {
                    if (!StillActive(actor, token))
                    {
                        return;
                    }
                    selected = selected.First();
                    continue;
                }
                if (!StillActive(actor, token))
                {
                    return;
                }
                if ((selected.Groups.HasPrevious && report.Groups.Count == 0)
                    || (selected.Problems.HasPrevious && report.Problems.Count == 0)
                    || (selected.Refusals.HasPrevious && report.Refusals.Count == 0))
                {
                    selected = selected.First();
                    continue;
                }
                Show(report, selected, filters.DisplayZone(time, report.Tz));
                return;
            }
        }
        catch (Exception ex)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }
            if (ex is ProfileChangedException or SiloApiException { Status: 401 or 403 } || _actor != AdminActors.Of(session))
            {
                Denied();
                return;
            }
            if (ex is SiloApiException { Status: 404 } && initial)
            {
                State = LibraryLoadState.Unavailable;
                return;
            }
            // Keep the earlier page on a failed continuation. No titles, names or query values in the log.
            logger.LogWarning("The Insights report could not be read ({Failure})", ex.GetType().Name);
            ErrorText = AdminFailures.IsExpected(ex) ? AdminFailures.DescribeLoad(ex) : AppText.Get("web.admin.insights.loadError");
            if (initial)
            {
                State = LibraryLoadState.Error;
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                NotifyChoices();
                IsLoading = false;
            }
        }
    }

    private void Show(AdminProblemsReport report, ProblemOptions selected, TimeZoneInfo zone)
    {
        var options = selected with
        {
            Groups = selected.Groups.Show(_paged, report.GroupsPage, report.Groups.Count, report.GroupsBefore, report.GroupsTotal, report.GroupsTruncated),
            Problems = selected.Problems.Show(_paged, report.ProblemsPage, report.Problems.Count, report.ProblemsBefore, report.ProblemsTotal, report.ProblemsTruncated),
            Refusals = selected.Refusals.Show(_paged, report.RefusalsPage, report.Refusals.Count, report.RefusalsBefore, report.RefusalsTotal, report.RefusalsTruncated),
        };
        _reportZone = zone;
        ShowTotals(report, zone);
        _options = options;
        Chips = ActiveChips();
        Groups = [.. report.Groups.Select(GroupOf)];
        Problems = [.. report.Problems.Select(row => AdminInsightRow.Of(row, zone))];
        Refusals = [.. report.Refusals.Select(row => AdminInsightRow.Of(row, zone))];
        ProblemChart = ProblemChart.Of(report, ProblemList.Problems, options.Problems.Kind, zone);
        RefusalChart = HasRefusals || options.Refusals.Kind is not null || report.Totals?.RefusedStarts is { Fault: > 0 } or { Policy: > 0 } or { NotSupported: > 0 }
            ? ProblemChart.Of(report, ProblemList.Refusals, options.Refusals.Kind, zone) : new();
        OnPropertyChanged(nameof(HasGroups));
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(HasRefusals));
        OnPropertyChanged(nameof(ShowRefusals));
        OnPropertyChanged(nameof(ProblemEmptyText));
        State = LibraryLoadState.Ready;
    }

    private bool StillActive(AdminActor actor, CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return false;
        }
        if (session.State != SessionState.Ready || session.Account?.IsAdmin != true || AdminActors.Of(session) != actor)
        {
            Denied();
            return false;
        }
        return true;
    }

    private void Denied()
    {
        Deactivate();
        _options = new();
        ErrorText = LibraryErrors.Denied;
        State = LibraryLoadState.Error;
    }
}
