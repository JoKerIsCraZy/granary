using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Auth;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>The Insights page's report and filter choices. A new tab or scope supersedes all reads on the old tab.</summary>
public sealed class InsightReportsViewModel(ISessionManager session, InsightReportsApi api, AdminInsightsApi capabilities,
    AdminApi admin, AdminUsersApi users, TimeProvider time)
{
    private CancellationTokenSource? _page;
    private CancellationTokenSource? _read;
    private AdminActor? _actor;
    private InsightRequest? _request;
    private int _offset;
    private string? _historyCursor;
    private string? _jobsCursor;

    public DateTimeOffset Today => time.GetLocalNow();
    public string Zone => CalendarText.IanaZone(time.LocalTimeZone, time.GetUtcNow()) ?? "UTC";
    public bool HasProblems { get; private set; }
    public IReadOnlyList<AdminLibrary> Libraries { get; private set; } = [];
    public IReadOnlyList<AdminUser> Users { get; private set; } = [];
    public InsightReport Report { get; private set; } = InsightReport.Empty;
    public bool CanContinue { get; private set; }
    public bool HasMoreHistory => _historyCursor is not null;
    public bool HasMoreJobs => _jobsCursor is not null;
    public string Error { get; private set; } = "";

    private bool Active => _actor is not null && _actor == AdminActors.Of(session) &&
        session.State == SessionState.Ready && session.Account?.IsAdmin == true;

    public void Activate()
    {
        Deactivate();
        _actor = AdminActors.Of(session);
        _page = new CancellationTokenSource();
    }

    public void Deactivate()
    {
        ClearReport();
        _page?.Cancel();
        _page?.Dispose();
        _page = null;
        _actor = null;
        _historyCursor = null;
        Users = [];
        Libraries = [];
        HasProblems = false;
    }

    public void ClearReport()
    {
        _read?.Cancel();
        _read?.Dispose();
        _read = null;
        _request = null;
        _jobsCursor = null;
        Report = InsightReport.Empty;
        CanContinue = false;
        Error = "";
        _offset = 0;
    }

    public async Task OptionsAsync()
    {
        if (!Active || _page is null || _actor is not { } actor)
        {
            return;
        }
        var token = _page.Token;
        await Task.WhenAll(ReadAsync(capabilities.CapabilitiesAsync(actor, token),
                c => HasProblems = c.Available && c.Allowed != false && c.Problems),
            ReadAsync(admin.ListLibrariesAsync(actor, token), list => Libraries = list.Items),
            ReadAsync(users.ListAllAsync(actor, token), list => Users = list));

        // Servers introduce the reports and their filters independently. One missing endpoint must not hide the others.
        async Task ReadAsync<T>(Task<T> read, Action<T> show)
        {
            try
            {
                T result = await read;
                if (!token.IsCancellationRequested && Active)
                {
                    show(result);
                }
            }
            catch (Exception ex) when (AdminFailures.IsExpected(ex) || token.IsCancellationRequested)
            {
                // Keep the unfiltered option.
            }
        }
    }

    public Task LoadAsync(InsightRequest request, bool refresh = false)
    {
        ClearReport();
        _request = request;
        return ReadReportAsync(request, refresh);
    }

    public Task MoreAsync() => CanContinue && _request is { } request ? ReadReportAsync(request, false) : Task.CompletedTask;

    private async Task ReadReportAsync(InsightRequest request, bool refresh)
    {
        if (!Active || _actor is not { } actor || _page is null)
        {
            Denied();
            return;
        }
        _read?.Cancel();
        _read?.Dispose();
        _read = CancellationTokenSource.CreateLinkedTokenSource(_page.Token);
        var token = _read.Token;
        Error = "";
        try
        {
            var tab = request.Tab;
            var query = request.Filters.Query(refresh, account: tab != InsightTab.People, utc: tab is InsightTab.Ai or InsightTab.Bandwidth);
            var zone = request.Filters.Zone == "UTC" ? TimeZoneInfo.Utc : time.LocalTimeZone;
            InsightPeople? people = null;
            InsightReport next = tab switch
            {
                InsightTab.Playback => InsightPresentation.Playback(await api.PlaybackAsync(actor, query, token), zone),
                InsightTab.Titles => InsightPresentation.Titles(await api.TitlesAsync(actor,
                    query.Add("sort", request.Sort ?? "plays").Add("limit", 10), token), request.Sort),
                InsightTab.Library => InsightPresentation.Library(await api.LibraryAsync(actor, query, token), zone),
                InsightTab.People => InsightPresentation.People(people = await api.PeopleAsync(actor,
                    query.Add("sort", request.Sort ?? "watch_time").Add("dir", request.Ascending ? "asc" : "desc")
                        .Add("search", request.Search?.Trim()).Add("limit", 50).Add("offset", _offset), token), zone),
                InsightTab.Devices => InsightPresentation.Devices(await api.DevicesAsync(actor, query.Add("min_sessions", request.MinimumSessions), token), zone),
                InsightTab.Bandwidth => InsightPresentation.Bandwidth(await api.BandwidthAsync(actor, query, token), zone),
                InsightTab.Ai => InsightPresentation.Ai(await api.AiAsync(actor, query, token)),
                _ => InsightReport.Empty,
            };
            if (token.IsCancellationRequested)
            {
                return;
            }
            if (!Active)
            {
                Denied();
                return;
            }
            if (people is not null)
            {
                int count = people.Accounts?.Length ?? 0;
                if (_offset > 0)
                {
                    var rows = Report.Sections[0].Rows.Concat(next.Sections[0].Rows).DistinctBy(row => row.Link?.UserId);
                    next = next with { Sections = [next.Sections[0] with { Rows = [.. rows] }] };
                }
                _offset += count;
                CanContinue = count > 0 && _offset < people.TotalAccounts;
            }
            Report = next;
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                if (!Active || ex is ProfileChangedException or SiloApiException { Status: 401 or 403 })
                {
                    Denied();
                }
                else
                {
                    Error = Failure(ex);
                }
            }
        }
    }

    private void Denied()
    {
        Deactivate();
        Error = LibraryErrors.Denied;
    }

    private static string Failure(Exception ex) => ex is SiloApiException { Status: 404 }
        ? AppText.Get("web.admin.dashboard.widgets.statTile.unavailable")
        : AdminFailures.Describe(ex, AppText.Get("web.admin.insights.loadError"));

    public async Task<InsightReport> DetailAsync(InsightLink link)
    {
        if (_request is not { } request || _actor is not { } actor || _read is null || !Active)
        {
            return InsightReport.Empty;
        }
        var token = _read.Token;
        try
        {
            var filters = request.Filters with { UserId = link.UserId ?? request.Filters.UserId };
            var zone = filters.Zone == "UTC" ? TimeZoneInfo.Utc : time.LocalTimeZone;
            InsightReport result;
            if (link.TitleId is { Length: > 0 } id)
            {
                var title = await api.TitleAsync(actor, filters.Query(false).Add("profile_id", link.ProfileId), id, token);
                result = InsightPresentation.Title(title, zone);
            }
            else if (link.UserId is not null)
            {
                var activity = await api.PlaybackAsync(actor, filters.Query(false).Add("profile_id", link.ProfileId), token);
                var titles = await api.TitlesAsync(actor, filters.Query(false).Add("profile_id", link.ProfileId).Add("limit", 5), token);
                var plays = InsightPresentation.Playback(activity, zone);
                var lists = InsightPresentation.Titles(titles, "plays");
                result = new(plays.Cards, [plays.Sections[0], .. lists.Sections.Take(2).Select(section => section with
                {
                    Rows = [.. section.Rows.Select(row => row with { Link = link with { TitleId = row.Link?.TitleId } })],
                })]);
            }
            else
            {
                return InsightReport.Empty;
            }
            return !token.IsCancellationRequested && Active ? result : InsightReport.Empty;
        }
        catch (Exception ex)
        {
            return token.IsCancellationRequested ? InsightReport.Empty : new([], [], Failure(ex));
        }
    }

    public async Task<InsightReport> HistoryAsync(bool more = false)
    {
        if (_actor is not { } actor || _page is null || !Active)
        {
            return InsightReport.Empty;
        }
        var token = _page.Token;
        try
        {
            var history = await api.HistoryAsync(actor, more ? _historyCursor : null, token);
            if (!Active || token.IsCancellationRequested)
            {
                return InsightReport.Empty;
            }
            _historyCursor = Next(history.Page, more ? _historyCursor : null);
            return InsightPresentation.History(history, time.LocalTimeZone);
        }
        catch (Exception ex)
        {
            return token.IsCancellationRequested ? InsightReport.Empty : new([], [], Failure(ex));
        }
    }

    public async Task<InsightSection?> JobsAsync(bool more = false)
    {
        if (_actor is not { } actor || _page is null || !Active)
        {
            return null;
        }
        var token = _page.Token;
        try
        {
            var jobs = await api.JobsAsync(actor, more ? _jobsCursor : null, token);
            if (jobs is null || token.IsCancellationRequested || !Active)
            {
                return null;
            }
            _jobsCursor = Next(jobs.Page, more ? _jobsCursor : null);
            return InsightPresentation.Jobs(jobs);
        }
        catch (Exception ex) when (AdminFailures.IsExpected(ex) || token.IsCancellationRequested)
        {
            return null;
        }
    }

    public async Task<InsightSection?> RecentAsync(string period)
    {
        if (_actor is not { } actor || _page is null || !Active)
        {
            return null;
        }
        var token = _page.Token;
        try
        {
            var recent = await api.RecentAsync(actor, period, token);
            return !token.IsCancellationRequested && Active ? InsightPresentation.Recent(recent) : null;
        }
        catch (Exception ex) when (AdminFailures.IsExpected(ex) || token.IsCancellationRequested)
        {
            return null;
        }
    }

    private static string? Next(AdminPageInfo? page, string? previous) =>
        page is { HasMore: true, NextCursor: { Length: > 0 } next } && next != previous ? next : null;
}
