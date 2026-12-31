using System.Globalization;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views.Admin;

/// <summary>The live tab reuses Activity. The other tabs share the toolbar of the web's AdminInsights.tsx.</summary>
public sealed partial class AdminInsightsView : UserControl
{
    private static readonly string[] Periods = ["day", "week", "month"];
    private static readonly string[] Ranges = ["7d", "30d", "90d", "1y", "all", "custom"];
    private static readonly string[] TitleSorts = ["plays", "watch_time", "viewers"];
    private static readonly string[] AccountSorts = ["watch_time", "plays", "direct_pct", "completion_pct", "last_seen"];
    private static readonly InsightDownloadsView[] DownloadViews =
        [InsightDownloadsView.All, InsightDownloadsView.Active, InsightDownloadsView.PlaybackSpeed];
    private readonly InsightReportsViewModel _model = App.Services.GetRequiredService<InsightReportsViewModel>();
    private readonly AdminActivityView _activity = new();
    private AdminProblemsView? _problems;
    private InsightTab _tab;
    private bool _active;
    private bool _changing;
    private bool _ascending;
    private int _sortIndex;
    private bool BusyReading => !Refresh.IsEnabled;
    public event EventHandler? DashboardRequested;
    public event EventHandler<string>? UserRequested;

    private void RequestUser(string id)
    {
        if (_active && !BusyReading)
        {
            _detail?.Hide();
            UserRequested?.Invoke(this, id);
        }
    }
    private string _range = "30d";
    private int _version;
    private int _dialogVersion;
    private int _visit;
    private int _search;
    private ContentDialog? _detail;

    public AdminInsightsView()
    {
        InitializeComponent();
        _activity.UseInsightsHeader();
        ActivityHost.Content = _activity;
        foreach (string range in Ranges)
        {
            var button = new Button
            {
                Content = AppText.Get($"web.admin.insights.range.{range}"),
                Tag = range,
                Style = (Style)Resources["SiloSettingsGhostButtonStyle"],
                Padding = new Thickness(10, 4, 10, 4),
                FontSize = 12,
                CornerRadius = new CornerRadius(8),
            };
            button.Click += OnPreset;
            Presets.Children.Add(button);
        }
        Period.ItemsSource = Periods.Select(period => AppText.Get($"web.admin.subtitleJobs.{period}")).ToArray();
        Period.SelectedIndex = 0;
        Period.SelectionChanged += OnPeriod;
        From.DateChanged += OnDates;
        To.DateChanged += OnDates;
        Libraries.SelectionChanged += OnFilter;
        Accounts.SelectionChanged += OnFilter;
        Zones.SelectionChanged += OnFilter;
        Search.TextChanged += OnSearch;
        DownloadsNote.Content = Banner(Text("downloads.playbackSpeedNote"));
    }

    public async Task ActivateAsync()
    {
        _active = true;
        int visit = ++_visit;
        _model.Activate();
        _changing = true;
        ActivityTab.IsChecked = true;
        _tab = InsightTab.Activity;
        SetDefaults();
        _changing = false;
        var options = ReadOptionsAsync(visit);
        var live = LoadAsync();
        await Task.WhenAll(options, live, ReadPinsAsync(visit));
    }

    private async Task ReadOptionsAsync(int visit)
    {
        await _model.OptionsAsync();
        if (_active && visit == _visit)
        {
            _changing = true;
            ProblemsTab.Visibility = Show(_model.HasProblems);
            DownloadsTab.Visibility = Show(_model.HasDownloads);
            Libraries.ItemsSource = new[] { AppText.Get("web.admin.insights.filter.allLibraries") }.Concat(_model.Libraries.Select(l => l.Name)).ToArray();
            Accounts.ItemsSource = new[] { AppText.Get("web.admin.insights.filter.allAccounts") }.Concat(_model.Users.Select(u => u.Username)).ToArray();
            Libraries.SelectedIndex = Accounts.SelectedIndex = 0;
            _changing = false;
        }
    }

    public void Deactivate()
    {
        _active = false;
        _visit++;
        _version++;
        _search++;
        _detail?.Hide();
        _pinButtons.Clear();
        PinFeedback.IsOpen = false;
        _activity.Deactivate();
        _problems?.ViewModel.Deactivate();
        _model.Deactivate();
        Cards.Children.Clear();
        Sections.Children.Clear();
        AccountsTable.Children.Clear();
        DownloadsTable.Children.Clear();
        _expandedUsers.Clear();
        _chartChoices.Clear();
        PeopleOptions.Children.Clear();
        TitleOptions.Children.Clear();
        DownloadsOptions.Children.Clear();
        HideJobs();
        JobsError.Visibility = ProblemsTab.Visibility = DownloadsTab.Visibility = Visibility.Collapsed;
        Libraries.ItemsSource = Accounts.ItemsSource = null;
        Search.Text = "";
    }

    public void Release()
    {
        _activity.Release();
        _problems?.Release();
        Bindings.StopTracking();
    }

    private void SetDefaults()
    {
        _range = "30d";
        From.Date = _model.Today.AddDays(-29);
        To.Date = _model.Today;
        Zones.ItemsSource = _model.Zone == "UTC" ? new[] { Text("filter.timezoneUtc") } :
            [AppText.Get("web.admin.insights.filter.timezoneBrowser", ("tz", _model.Zone)), Text("filter.timezoneUtc")];
        Zones.SelectedIndex = 0;
        if (Libraries.Items.Count > 0)
        {
            Libraries.SelectedIndex = 0;
        }
        if (Accounts.Items.Count > 0)
        {
            Accounts.SelectedIndex = 0;
        }
        SetSort();
    }

    private void SetSort()
    {
        _ascending = false;
        _sortIndex = 0;
        Search.Text = "";
        _expandedUsers.Clear();
        _chartChoices.Clear();
        SetOptions();
    }

    private void SetOptions()
    {
        TitleOptions.Children.Clear();
        PeopleOptions.Children.Clear();
        DownloadsOptions.Children.Clear();
        if (_tab == InsightTab.Titles)
        {
            AddPin(TitleOptions, "top-titles", AppText.Get("web.admin.dashboard.widgetCatalog.topTitles.title"));
            AddSort(TitleOptions, Text("titles.sortLabel"),
                [Text("titles.sort.plays"), Text("titles.sort.watchTime"), Text("titles.sort.viewers")]);
        }
        else if (_tab == InsightTab.People)
        {
            AddPin(PeopleOptions, "top-profiles", AppText.Get("web.admin.dashboard.widgetCatalog.topProfiles.title"));
        }
        else if (_tab == InsightTab.Downloads)
        {
            AddSort(DownloadsOptions, Text("downloads.view.label"),
                [Text("downloads.view.all"), Text("downloads.view.active"), Text("downloads.view.playbackSpeed")]);
        }
    }

    private void AddSort(Panel actions, string name, string[] labels)
    {
        var toggle = ChartToggle(labels, _sortIndex, async index =>
        {
            if (_active && index != _sortIndex)
            {
                _sortIndex = index;
                await LoadAsync();
            }
        });
        AutomationProperties.SetName(toggle, name);
        actions.Children.Add(toggle);
    }

    private static Visibility Show(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;

    private static string Text(string key) => AppText.Get($"web.admin.insights.{key}");

    private InsightRequest Request()
    {
        string? library = Libraries.SelectedIndex > 0 ? _model.Libraries[Libraries.SelectedIndex - 1].Id : null;
        string? user = Accounts.SelectedIndex > 0 ? _model.Users[Accounts.SelectedIndex - 1].Id : null;
        static string? Date(DateTimeOffset? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var filters = new InsightFilters(_range, Zones.SelectedIndex == 1 ? "UTC" : _model.Zone, Date(From.Date), Date(To.Date), library, user);
        int index = _sortIndex;
        string? sort = _tab switch
        {
            InsightTab.People => AccountSorts[index],
            InsightTab.Titles => TitleSorts[index],
            _ => null,
        };
        var downloads = _tab == InsightTab.Downloads ? DownloadViews[index] : InsightDownloadsView.All;
        return new(_tab, filters, sort, Search.Text, _ascending, index == 0 ? 5 : 1, downloads);
    }

    private void UpdateHeader()
    {
        bool live = _tab == InsightTab.Activity;
        bool people = _tab == InsightTab.People;
        bool downloads = _tab == InsightTab.Downloads;
        bool scoped = _tab is not (InsightTab.Ai or InsightTab.Bandwidth);
        Toolbar.Visibility = Show(!live);
        Live.Visibility = Show(live);
        ProblemsHost.Visibility = Show(_tab == InsightTab.Problems);
        Report.Visibility = Show(!live && _tab != InsightTab.Problems);
        Dates.Visibility = Show(_range == "custom");
        Libraries.Visibility = Show(scoped && !downloads);
        Zones.Visibility = Show(scoped);
        Accounts.Visibility = Show(scoped && !people);
        TitleOptions.Visibility = Show(_tab == InsightTab.Titles);
        PeoplePanel.Visibility = Show(people);
        DownloadsPanel.Visibility = Show(downloads);
        DownloadsNote.Visibility = Show(downloads && DownloadViews[_sortIndex] == InsightDownloadsView.PlaybackSpeed);
        Sections.Visibility = Show(!people && !downloads);
        Reset.Visibility = Show(!live && (_range != "30d" || Libraries.SelectedIndex > 0 || Accounts.SelectedIndex > 0 ||
            Zones.SelectedIndex > 0 || (_tab == InsightTab.Problems && _problems?.ViewModel.HasPreferences == true)));
        foreach (var button in Presets.Children.OfType<Button>())
        {
            bool selected = button.Tag as string == _range;
            button.Background = Brush(selected ? "SurfaceRaised" : "HitArea");
            button.Foreground = Brush(selected ? "Foreground" : "Muted");
            AutomationProperties.SetItemStatus(button, selected ? button.Content.ToString() : "");
        }
    }

    private void Busy(bool busy)
    {
        Refresh.IsEnabled = !busy;
        bool loading = busy && _tab is not (InsightTab.Activity or InsightTab.Problems);
        RefreshingReport.IsIndeterminate = loading;
        RefreshingReport.Visibility = Show(loading);
        RefreshGlyph.Visibility = Show(!busy);
        Refreshing.Visibility = Show(busy);
        Refreshing.IsActive = busy;
        RefreshText.Text = Text(busy ? "filter.refreshing" : "filter.refresh");
    }

    private async Task LoadAsync(bool refresh = false, bool reset = false, bool more = false)
    {
        int version = ++_version;
        Busy(true);
        Error.Visibility = Visibility.Collapsed;
        try
        {
            UpdateHeader();
            if (_tab == InsightTab.Activity)
            {
                _model.ClearReport();
                MoreJobs.IsEnabled = PreviousJobs.IsEnabled = JobRows.IsHitTestVisible = false;
                if (refresh && !_model.HasProblems)
                {
                    await ReadOptionsAsync(_visit);
                    if (version != _version)
                    {
                        return;
                    }
                }
                await Task.WhenAll(refresh ? _activity.ViewModel.RefreshCommand.ExecuteAsync(null) : _activity.ActivateAsync(), ShowJobsAsync(version));
                return;
            }
            var request = Request();
            if (_tab == InsightTab.Problems)
            {
                _model.ClearReport();
                if (_problems is null)
                {
                    _problems = new AdminProblemsView();
                    _problems.ViewModel.PropertyChanged += (_, change) =>
                    {
                        if (_active && _tab == InsightTab.Problems && change.PropertyName == nameof(AdminInsightsViewModel.HasPreferences))
                        {
                            UpdateHeader();
                        }
                    };
                    ProblemsHost.Content = _problems;
                }
                await _problems.ViewModel.LoadAsync(request.Filters, refresh, reset);
                return;
            }
            // Keep the last reading visible while a new sort or filter loads. Links using its old scope
            // are disabled until both the filter and the result belong to the same request.
            More.Visibility = Visibility.Collapsed;
            MoreDownloads.Content = AppText.Get(more ? "web.admin.downloads.controls.loadingMore" : "web.admin.downloads.controls.loadMore");
            await (more ? _model.MoreAsync() : _model.LoadAsync(request, refresh));
            if (version == _version)
            {
                Draw(Cards, Sections, _model.Report);
                if (_tab == InsightTab.People && _model.Report.Sections.Length == 0)
                {
                    AccountsTable.Children.Clear();
                }
                if (_tab == InsightTab.Downloads)
                {
                    ShowDownloads(_model.Report);
                    MoreDownloads.Visibility = Show(_model.CanContinue);
                }
                Error.Text = _model.Error;
                Error.Visibility = Show(Error.Text.Length > 0);
                More.Visibility = Show(_model.CanContinue);
            }
        }
        catch (Exception)
        {
            if (version == _version)
            {
                Error.Text = Text("loadError");
                Error.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            if (version == _version)
            {
                MoreDownloads.Content = AppText.Get("web.admin.downloads.controls.loadMore");
                Busy(false);
            }
        }
    }

    private async void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (!_active || _changing || sender is not RadioButton { Tag: string name } ||
            !Enum.TryParse<InsightTab>(name, out var next) || next == _tab)
        {
            return;
        }
        _search++;
        _activity.Deactivate();
        _problems?.ViewModel.Deactivate();
        Cards.Children.Clear();
        Sections.Children.Clear();
        AccountsTable.Children.Clear();
        DownloadsTable.Children.Clear();
        MoreDownloads.Visibility = Visibility.Collapsed;
        _tab = next;
        _changing = true;
        SetSort();
        _changing = false;
        await LoadAsync();
    }

    private async void OnFilter(object sender, SelectionChangedEventArgs e)
    {
        if (_active && !_changing)
        {
            await LoadAsync();
        }
    }

    private async void OnDates(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        if (!_active || _changing || _range != "custom" || From.Date is null || To.Date is null)
        {
            return;
        }
        _changing = true;
        if (From.Date > To.Date)
        {
            (sender == From ? To : From).Date = sender.Date;
        }
        _changing = false;
        await LoadAsync();
    }

    private async void OnSearch(object sender, TextChangedEventArgs e)
    {
        if (_changing || !_active || _tab != InsightTab.People)
        {
            return;
        }
        int search = ++_search;
        await Task.Delay(250);
        if (search == _search && _active && _tab == InsightTab.People)
        {
            await LoadAsync();
        }
    }

    private async void OnPreset(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string range } && _range != range)
        {
            _range = range;
            await LoadAsync();
        }
    }

    private async void OnReset(object sender, RoutedEventArgs e)
    {
        _changing = true;
        SetDefaults();
        _changing = false;
        await LoadAsync(reset: true);
    }

    private async void OnJobsExpanding(Expander sender, ExpanderExpandingEventArgs args) => await ShowRecentAsync(expanding: true);

    private async void OnPeriod(object sender, SelectionChangedEventArgs args) => await ShowRecentAsync();

    private async Task ShowRecentAsync(bool expanding = false)
    {
        if (!_active || (!expanding && !Jobs.IsExpanded) || _tab != InsightTab.Activity || Period.SelectedIndex < 0)
        {
            return;
        }
        int version = _version;
        int period = Period.SelectedIndex;
        int read = ++_recentRead;
        RecentJobs.Content = null;
        try
        {
            var recent = await _model.RecentAsync(Periods[period]);
            if (version == _version && read == _recentRead && period == Period.SelectedIndex)
            {
                RecentJobs.Content = recent is null ? Label(AppText.Get("web.admin.subtitleJobs.historyError")) : JobList(recent, true);
            }
        }
        catch (Exception)
        {
            if (version == _version && read == _recentRead)
            {
                RecentJobs.Content = Label(AppText.Get("web.admin.subtitleJobs.historyError"));
            }
        }
    }

    private async void OnMore(object sender, RoutedEventArgs e)
    {
        // Load more of the downloads stays while it loads, so the focus stays on it.
        if (!BusyReading)
        {
            await LoadAsync(more: true);
        }
    }

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        PinFeedback.IsOpen = false;
        await Task.WhenAll(LoadAsync(refresh: true), ReadPinsAsync(_visit));
    }
}
