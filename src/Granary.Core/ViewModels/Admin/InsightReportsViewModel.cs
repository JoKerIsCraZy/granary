using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Auth;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>The Insights page's report and filter choices. A new tab or scope supersedes all reads on the old tab.</summary>
public sealed partial class InsightReportsViewModel(ISessionManager session, InsightReportsApi api, AdminInsightsApi capabilities,
    AdminApi admin, AdminUsersApi users, TimeProvider time)
{
    private CancellationTokenSource? _page;
    private CancellationTokenSource? _read;
    private CancellationTokenSource? _dialog;
    private CancellationTokenSource? _jobsRead;
    private AdminActor? _actor;
    private InsightRequest? _request;
    private int _offset;
    private string? _downloadsCursor;
    private string? _historyCursor;
    private InsightHistoryFilter? _historyFilter;
    private string? _jobsCursor;
    private readonly Stack<string?> _previousJobs = new();
    private string? _currentJobs;
    private readonly HashSet<string> _cancellable = new(StringComparer.Ordinal);
    public bool HasPreviousJobs => _previousJobs.Count > 0;

    public DateTimeOffset Today => time.GetLocalNow();
    public string Zone => CalendarText.IanaZone(time.LocalTimeZone, time.GetUtcNow()) ?? "UTC";
    public bool HasProblems { get; private set; }

    /// <summary>The server records the files it sends outside a playback session: the Downloads tab shows.</summary>
    public bool HasDownloads { get; private set; }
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
        _layout = null;
        _dashboard.Clear();
        DashboardFailed = false;
        _savingLayout = false;
        _layoutRead++;
        Users = [];
        Libraries = [];
        HasProblems = HasDownloads = false;
    }

    public void ClearReport()
    {
        CloseDialog();
        CancelJobsRead();
        _read?.Cancel();
        _read?.Dispose();
        _read = null;
        _request = null;
        ResetJobs();
        Report = InsightReport.Empty;
        CanContinue = false;
        Error = "";
        _offset = 0;
        _downloadsCursor = null;
    }

    public async Task OptionsAsync()
    {
        if (!Active || _page is null || _actor is not { } actor)
        {
            return;
        }
        var token = _page.Token;
        await Task.WhenAll(ReadAsync(capabilities.CapabilitiesAsync(actor, token),
                c =>
                {
                    bool allowed = c.Available && c.Allowed != false;
                    HasProblems = allowed && c.Problems;
                    HasDownloads = allowed && c.Downloads;
                }),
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
        CloseDialog();
        _read?.Cancel();
        _read?.Dispose();
        _read = CancellationTokenSource.CreateLinkedTokenSource(_page.Token);
        var token = _read.Token;
        Error = "";
        try
        {
            var tab = request.Tab;
            // The server never caches the downloads, so their read has no refresh flag, and they belong to no library.
            bool sent = tab == InsightTab.Downloads;
            var query = request.Filters.Query(refresh && !sent, account: tab != InsightTab.People,
                utc: tab is InsightTab.Ai or InsightTab.Bandwidth, library: !sent);
            var zone = request.Filters.DisplayZone(time);
            InsightPeople? people = null;
            InsightDownloads? downloads = null;
            InsightReport next = tab switch
            {
                InsightTab.Playback => InsightPresentation.Playback(await api.PlaybackAsync(actor, query, token), zone, request.Filters),
                InsightTab.Titles => InsightPresentation.Titles(await api.TitlesAsync(actor,
                    query.Add("sort", request.Sort ?? "plays").Add("limit", 10), token), request.Sort),
                InsightTab.Library => InsightPresentation.Library(await api.LibraryAsync(actor, query, token), zone),
                InsightTab.People => InsightPresentation.People(people = await api.PeopleAsync(actor,
                    query.Add("sort", request.Sort ?? "watch_time").Add("dir", request.Ascending ? "asc" : "desc")
                        .Add("search", request.Search?.Trim()).Add("limit", 50).Add("offset", _offset), token), zone, request.Filters, time.GetUtcNow()),
                InsightTab.Devices => InsightPresentation.Devices(await api.DevicesAsync(actor, query.Add("min_sessions", request.MinimumSessions), token), zone, request.Filters),
                InsightTab.Bandwidth => InsightPresentation.Bandwidth(await api.BandwidthAsync(actor, query, token), zone),
                InsightTab.Downloads => InsightPresentation.Downloads(downloads = await api.DownloadsAsync(actor,
                    query.AddFlag("active", request.Downloads == InsightDownloadsView.Active)
                        .AddFlag("at_playback_speed", request.Downloads == InsightDownloadsView.PlaybackSpeed)
                        .Add("limit", 50).Add("cursor", _downloadsCursor), token), zone,
                    isFiltered: request.Downloads != InsightDownloadsView.All || request.Filters.UserId is not null),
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
            if (downloads is not null)
            {
                if (_downloadsCursor is not null)
                {
                    next = next with { Sections = [next.Sections[0] with { Rows = [.. Report.Sections[0].Rows, .. next.Sections[0].Rows] }] };
                }
                _downloadsCursor = Next(downloads.Page, _downloadsCursor);
                CanContinue = _downloadsCursor is not null;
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

    // A drill-down replaces the contents of the same dialog. Only its latest read may supply them.
    private CancellationToken StartDialog(CancellationToken parent)
    {
        CloseDialog();
        _dialog = CancellationTokenSource.CreateLinkedTokenSource(parent);
        return _dialog.Token;
    }

    public void CloseDialog()
    {
        _dialog?.Cancel();
        _dialog?.Dispose();
        _dialog = null;
        _historyCursor = null;
        _historyFilter = null;
    }

    public async Task<InsightReport> DetailAsync(InsightLink link)
    {
        if (_request is not { } request || _actor is not { } actor || _read is null || !Active)
        {
            return InsightReport.Empty;
        }
        var token = StartDialog(_read.Token);
        try
        {
            var filters = request.Filters with { UserId = link.UserId ?? request.Filters.UserId };
            var user = Users.FirstOrDefault(u => u.Id == link.UserId)?.Username;
            InsightReport result;
            if (link.TitleId is { Length: > 0 } id && id is not ("." or ".."))
            {
                var title = await api.TitleAsync(actor, filters.Query(false).Add("profile_id", link.ProfileId), id, token);
                string? person = link.UserId is null ? null : link.Person ?? user ?? link.UserId;
                result = InsightPresentation.Title(title, filters.DisplayZone(time, title.Tz), filters, link, person);
            }
            else if (link.UserId is { Length: > 0 } account && account is not ("." or ".."))
            {
                // All panels use the same actor, window and profile. An optional breakdown can fail independently.
                var playback = api.PlaybackAsync(actor, filters.Query(false).Add("profile_id", link.ProfileId), token);
                var titles = Optional(api.TitlesAsync(actor, filters.Query(false).Add("profile_id", link.ProfileId).Add("limit", 8), token));
                var devices = Optional(api.DevicesAsync(actor, filters.Query(false).Add("profile_id", link.ProfileId).Add("min_sessions", 1), token));
                var profiles = Optional(api.ProfilesAsync(actor, account, token));
                await Task.WhenAll(playback, titles, devices, profiles);
                var activity = await playback;
                result = InsightPresentation.Person(activity, await titles, await devices, filters, link,
                    filters.DisplayZone(time, activity.Tz), user, await profiles);
            }
            else
            {
                return InsightReport.Empty;
            }
            return !token.IsCancellationRequested && Active ? result : InsightReport.Empty;
        }
        catch (Exception ex)
        {
            return token.IsCancellationRequested || !Active ? InsightReport.Empty : new([], [],
                link.TitleId is not null && ex is SiloApiException { Status: 404 }
                    ? AppText.Get("web.admin.insights.titleDetail.notFound") : Failure(ex));
        }

        static async Task<T?> Optional<T>(Task<T> call) where T : class
        {
            try
            {
                return await call;
            }
            catch (Exception ex) when (LibraryErrors.IsExpected(ex) && ex is not SiloApiException { Status: 401 or 403 })
            {
                return null;
            }
        }
    }

    public async Task<InsightReport> HistoryAsync(bool more = false, InsightHistoryFilter? filter = null)
    {
        if (_actor is not { } actor || _page is null || !Active || (more && (_dialog is null || !HasMoreHistory)))
        {
            return InsightReport.Empty;
        }
        var token = more ? _dialog!.Token : StartDialog(_page.Token);
        if (!more)
        {
            _historyFilter = filter;
        }
        string? cursor = _historyCursor;
        try
        {
            var history = await api.HistoryAsync(actor, cursor, _historyFilter, token);
            if (!Active || token.IsCancellationRequested || cursor != _historyCursor)
            {
                return InsightReport.Empty;
            }
            var report = InsightPresentation.History(history, time.LocalTimeZone);
            _historyCursor = Next(history.Page, cursor);
            return report;
        }
        catch (Exception ex)
        {
            return token.IsCancellationRequested ? InsightReport.Empty : new([], [], Failure(ex));
        }
    }

    private void CancelJobsRead()
    {
        _jobsRead?.Cancel();
        _jobsRead?.Dispose();
        _jobsRead = null;
    }

    private void ResetJobs()
    {
        _currentJobs = _jobsCursor = null;
        _previousJobs.Clear();
        _cancellable.Clear();
    }

    public async Task<bool> CancelJobAsync(string id)
    {
        if (_actor is not { } actor || _page is null || !Active || !_cancellable.Remove(id))
        {
            return false;
        }
        var token = _page.Token;
        var read = _jobsRead;
        try
        {
            await api.CancelJobAsync(actor, id, token);
            return !token.IsCancellationRequested && Active;
        }
        catch (Exception ex) when (AdminFailures.IsExpected(ex) || token.IsCancellationRequested)
        {
            if (read == _jobsRead && !token.IsCancellationRequested && Active)
            {
                _cancellable.Add(id);
            }
            return false;
        }
    }

    public async Task<InsightSection?> JobsAsync(bool more = false, bool back = false)
    {
        if (_actor is not { } actor || _page is null || !Active || (more && (!HasMoreJobs || back)) || (back && !HasPreviousJobs))
        {
            return null;
        }
        CancelJobsRead();
        _jobsRead = CancellationTokenSource.CreateLinkedTokenSource(_page.Token);
        var token = _jobsRead.Token;
        if (!more && !back)
        {
            ResetJobs();
        }
        string? cursor = back ? _previousJobs.Peek() : _jobsCursor;
        try
        {
            var jobs = await api.JobsAsync(actor, cursor, token);
            if (token.IsCancellationRequested || !Active)
            {
                return null;
            }
            if (jobs is null)
            {
                ResetJobs();
                return null;
            }
            var section = InsightPresentation.Jobs(jobs, time.LocalTimeZone);
            if (back)
            {
                _previousJobs.Pop();
            }
            else if (more)
            {
                _previousJobs.Push(_currentJobs);
            }
            _currentJobs = cursor;
            _cancellable.Clear();
            _cancellable.UnionWith(section.Rows.Select(r => r.JobId).OfType<string>());
            _jobsCursor = Next(jobs.Page, cursor);
            return section;
        }
        catch (Exception) when (token.IsCancellationRequested || !Active)
        {
            // A superseded read is silent. An operational failure reaches the view's error message.
            return null;
        }
        catch (SiloApiException ex) when (ex.Status is 401 or 403)
        {
            ResetJobs();
            throw;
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
            return !token.IsCancellationRequested && Active ? InsightPresentation.Recent(recent, time.LocalTimeZone) : null;
        }
        catch (Exception ex) when (AdminFailures.IsExpected(ex) || token.IsCancellationRequested)
        {
            return null;
        }
    }

    private static string? Next(AdminPageInfo? page, string? previous) =>
        page is { HasMore: true, NextCursor: { Length: > 0 } next } && next != previous ? next : null;
}
