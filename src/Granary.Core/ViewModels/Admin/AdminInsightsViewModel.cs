using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Auth;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Admin;

/// <summary>Admin → Insights, the web's Problems tab. Each list continues independently within the original report.</summary>
public sealed partial class AdminInsightsViewModel(ISessionManager session, AdminInsightsApi api, TimeProvider time,
    ILogger<AdminInsightsViewModel> logger) : ObservableObject
{
    private static readonly string[] Windows = ["7d", "30d", "90d", "1y", "all"];
    private CancellationTokenSource? _run;
    private AdminActor? _actor;
    private string? _zone;
    private string? _problemsCursor;
    private string? _refusalsCursor;

    public IReadOnlyList<string> Ranges { get; } = [.. Windows.Select(range => AppText.Get($"web.admin.insights.range.{range}"))];

    public int RangeIndex { get; private set; } = 1;

    public ObservableCollection<AdminInsightRow> Problems { get; } = [];

    public ObservableCollection<AdminInsightRow> Refusals { get; } = [];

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
    public partial AdminStatTile Total { get; private set; } = new("", "", "");

    [ObservableProperty]
    public partial AdminStatTile Failed { get; private set; } = new("", "", "");

    [ObservableProperty]
    public partial AdminStatTile Buffering { get; private set; } = new("", "", "");

    [ObservableProperty]
    public partial AdminStatTile Refused { get; private set; } = new("", "", "");

    public bool HasMoreProblems => _problemsCursor is not null;

    public bool HasMoreRefusals => _refusalsCursor is not null;

    public bool IsEmpty => Problems.Count == 0 && Refusals.Count == 0;

    public bool ShowsProblems => Problems.Count > 0;

    public bool ShowsRefusals => Refusals.Count > 0;

    [ObservableProperty]
    public partial bool Truncated { get; private set; }

    public string TruncatedText => AppText.Get("web.admin.insights.problems.truncated.newest", ("amount", "other"), ("limit", AdminText.Count(100)));

    public Task ActivateAsync() => StartAsync(refresh: false);

    public void Deactivate()
    {
        _run?.Cancel();
        _run?.Dispose();
        _run = null;
        _actor = null;
        State = LibraryLoadState.Idle;
        IsLoading = false;
        ErrorText = "";
        Problems.Clear();
        Refusals.Clear();
        _problemsCursor = _refusalsCursor = null;
    }

    public Task ShowRangeAsync(int index)
    {
        if (index < 0 || index >= Windows.Length || RangeIndex == index)
        {
            return Task.CompletedTask;
        }
        RangeIndex = index;
        return StartAsync(refresh: false);
    }

    [RelayCommand]
    private Task RefreshAsync() => StartAsync(refresh: true);

    [RelayCommand]
    private Task MoreProblemsAsync() => !IsLoading && HasMoreProblems ? ReadAsync(ListPart.Problems) : Task.CompletedTask;

    [RelayCommand]
    private Task MoreRefusalsAsync() => !IsLoading && HasMoreRefusals ? ReadAsync(ListPart.Refusals) : Task.CompletedTask;

    private Task StartAsync(bool refresh)
    {
        Deactivate();
        _actor = AdminActors.Of(session);
        _zone = CalendarText.IanaZone(time.LocalTimeZone, time.GetUtcNow());
        _run = new CancellationTokenSource();
        State = LibraryLoadState.Loading;
        return ReadAsync(ListPart.Both, refresh);
    }

    private enum ListPart
    {
        Both,
        Problems,
        Refusals,
    }

    private async Task ReadAsync(ListPart part, bool refresh = false)
    {
        if (_run is null)
        {
            return;
        }
        var token = _run.Token;
        bool first = part == ListPart.Both;
        IsLoading = true;
        ErrorText = "";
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
            // Only a paged server supplies cursors. Older servers return up to 100 rows per list.
            bool paged = true;
            if (first)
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
                paged = capability.ProblemsPage;
            }
            var report = await api.ProblemsAsync(actor, Windows[RangeIndex], _zone, paged, refresh,
                part == ListPart.Problems ? _problemsCursor : null, part == ListPart.Refusals ? _refusalsCursor : null, token);
            if (!StillActive(actor, token))
            {
                return;
            }
            if (first)
            {
                ShowTotals(report.Totals);
                Truncated = !paged && (report.ProblemsTruncated || report.RefusalsTruncated);
            }
            if (part != ListPart.Refusals)
            {
                _problemsCursor = Next(paged, report.ProblemsPage, _problemsCursor);
                foreach (var problem in report.Problems)
                {
                    Problems.Add(AdminInsightRow.Of(problem, time.LocalTimeZone));
                }
                OnPropertyChanged(nameof(HasMoreProblems));
                OnPropertyChanged(nameof(ShowsProblems));
            }
            if (part != ListPart.Problems)
            {
                _refusalsCursor = Next(paged, report.RefusalsPage, _refusalsCursor);
                foreach (var refusal in report.Refusals)
                {
                    Refusals.Add(AdminInsightRow.Of(refusal, time.LocalTimeZone));
                }
                OnPropertyChanged(nameof(HasMoreRefusals));
                OnPropertyChanged(nameof(ShowsRefusals));
            }
            OnPropertyChanged(nameof(IsEmpty));
            State = LibraryLoadState.Ready;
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
            if (ex is SiloApiException { Status: 404 } && first)
            {
                State = LibraryLoadState.Unavailable;
                return;
            }
            if (!first && ex is SiloApiException { Code: ProblemCodes.InvalidCursor })
            {
                await StartAsync(refresh: false);
                return;
            }
            // No titles, names or query values in the log. A failed continuation leaves the loaded rows available.
            logger.LogWarning("The Insights report could not be read ({Failure})", ex.GetType().Name);
            ErrorText = AdminFailures.IsExpected(ex) ? AdminFailures.DescribeLoad(ex) : AppText.Get("web.admin.insights.loadError");
            if (first)
            {
                State = LibraryLoadState.Error;
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsLoading = false;
            }
        }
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
        ErrorText = LibraryErrors.Denied;
        State = LibraryLoadState.Error;
    }

    private static string? Next(bool paged, AdminPageInfo? page, string? previous)
    {
        if (!paged || page is not { HasMore: true })
        {
            return null;
        }
        return page.NextCursor is { Length: > 0 } next && next != previous
            ? next
            : throw new HttpRequestException(HttpRequestError.InvalidResponse, "The Insights list does not continue.");
    }

    private void ShowTotals(AdminProblemTotals? totals)
    {
        if (totals?.RefusedStarts is not { } refused)
        {
            throw new System.Text.Json.JsonException("Missing Insights totals.");
        }
        // The server counts faults among failed starts. Policy and unsupported starts are shown separately.
        Total = new(AppText.Get("web.admin.insights.problems.card.problems"), AdminText.Count(totals.Problems),
            AppText.Get("web.admin.insights.problems.card.inSessionsOnly", ("count", AdminText.Count(totals.FailedStarts + totals.HeavyBuffering))));
        Failed = new(AppText.Get("web.admin.insights.problems.card.failedStarts"), AdminText.Count(totals.FailedStarts + refused.Fault),
            AppText.Get("web.admin.insights.problems.card.refusedByServer", ("count", AdminText.Count(refused.Fault))));
        Buffering = new(AppText.Get("web.admin.insights.problems.kind.heavyBuffering"), AdminText.Count(totals.HeavyBuffering), "");
        Refused = new(AppText.Get("web.admin.insights.problems.refusedStarts"), AdminText.Count(refused.Fault + refused.Policy + refused.NotSupported),
            AppText.Get("web.admin.insights.problems.refusalRetention"));
    }
}
