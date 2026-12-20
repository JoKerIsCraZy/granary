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
    private readonly InsightReportsViewModel _model = App.Services.GetRequiredService<InsightReportsViewModel>();
    private readonly AdminActivityView _activity = new();
    private AdminProblemsView? _problems;
    private InsightTab _tab;
    private bool _active;
    private bool _changing;
    private bool _ascending;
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
        Period.ItemsSource = Periods.Select(period => AppText.Get($"granary.admin.subtitleJobs.{period}")).ToArray();
        Period.SelectedIndex = 0;
        Period.SelectionChanged += OnPeriod;
        From.DateChanged += OnDates;
        To.DateChanged += OnDates;
        Libraries.SelectionChanged += OnFilter;
        Accounts.SelectionChanged += OnFilter;
        Zones.SelectionChanged += OnFilter;
        Sort.SelectionChanged += OnFilter;
        Search.TextChanged += OnSearch;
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
        await Task.WhenAll(options, live);
    }

    private async Task ReadOptionsAsync(int visit)
    {
        await _model.OptionsAsync();
        if (_active && visit == _visit)
        {
            _changing = true;
            ProblemsTab.Visibility = Show(_model.HasProblems);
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
        _activity.Deactivate();
        _problems?.ViewModel.Deactivate();
        _model.Deactivate();
        Cards.Children.Clear();
        Sections.Children.Clear();
        JobRows.Children.Clear();
        Jobs.IsExpanded = false;
        RecentJobs.Content = Jobs.Header = null;
        Jobs.Visibility = ProblemsTab.Visibility = Visibility.Collapsed;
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
        Zones.ItemsSource = _model.Zone == "UTC" ? new[] { "UTC" } :
            [AppText.Get("web.admin.insights.filter.timezoneBrowser", ("tz", _model.Zone)), "UTC"];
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
        Search.Text = "";
        Sort.ItemsSource = _tab switch
        {
            InsightTab.Titles => new[] { Text("titles.sort.plays"), Text("titles.sort.watchTime"), Text("titles.sort.viewers") },
            InsightTab.People => [Text("people.column.watchTime"), Text("people.column.plays"), Text("people.column.directRate"),
                Text("people.column.completionRate"), Text("people.column.lastSeen")],
            InsightTab.Devices => [Text("devices.matrix.minSessions"), Text("devices.matrix.allSamples")],
            _ => Array.Empty<string>(),
        };
        Sort.SelectedIndex = Sort.Items.Count > 0 ? 0 : -1;
        AutomationProperties.SetName(Sort, Text(_tab == InsightTab.Devices ? "devices.matrix.title" : "titles.sortLabel"));
    }

    private static Visibility Show(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;

    private static string Text(string key) => AppText.Get($"web.admin.insights.{key}");

    private InsightRequest Request()
    {
        string? library = Libraries.SelectedIndex > 0 ? _model.Libraries[Libraries.SelectedIndex - 1].Id : null;
        string? user = Accounts.SelectedIndex > 0 ? _model.Users[Accounts.SelectedIndex - 1].Id : null;
        static string? Date(DateTimeOffset? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var filters = new InsightFilters(_range, Zones.SelectedIndex == 1 ? "UTC" : _model.Zone, Date(From.Date), Date(To.Date), library, user);
        int index = Math.Max(0, Sort.SelectedIndex);
        string? sort = _tab switch
        {
            InsightTab.People => AccountSorts[index],
            InsightTab.Titles => TitleSorts[index],
            _ => null,
        };
        return new(_tab, filters, sort, Search.Text, _ascending, index == 0 ? 5 : 1);
    }

    private void UpdateHeader()
    {
        bool live = _tab == InsightTab.Activity;
        bool people = _tab == InsightTab.People;
        bool scoped = _tab is not (InsightTab.Ai or InsightTab.Bandwidth);
        Toolbar.Visibility = Show(!live);
        Live.Visibility = Show(live);
        ProblemsHost.Visibility = Show(_tab == InsightTab.Problems);
        Report.Visibility = Show(!live && _tab != InsightTab.Problems);
        Dates.Visibility = Show(_range == "custom");
        Libraries.Visibility = Zones.Visibility = Show(scoped);
        Accounts.Visibility = Show(scoped && !people);
        Options.Visibility = Show(people || _tab is InsightTab.Devices or InsightTab.Titles);
        Search.Visibility = Direction.Visibility = Show(people);
        Direction.Content = _ascending ? "↑" : "↓";
        AutomationProperties.SetName(Direction, Sort.SelectedItem?.ToString() + " " + Direction.Content);
        Reset.Visibility = Show(!live && (_range != "30d" || Libraries.SelectedIndex > 0 || Accounts.SelectedIndex > 0 ||
            Zones.SelectedIndex > 0 || _tab == InsightTab.Problems || Sort.SelectedIndex > 0 || Search.Text.Length > 0 || _ascending));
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
                MoreJobs.IsEnabled = false;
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
                    ProblemsHost.Content = _problems;
                }
                await _problems.ViewModel.LoadAsync(request.Filters, refresh, reset);
                return;
            }
            if (!more)
            {
                Cards.Children.Clear();
                Cards.Visibility = Visibility.Collapsed;
                Sections.Children.Clear();
            }
            More.Visibility = Visibility.Collapsed;
            await (more ? _model.MoreAsync() : _model.LoadAsync(request, refresh));
            if (version == _version)
            {
                Draw(Cards, Sections, _model.Report);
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
                Busy(false);
            }
        }
    }

    private async Task ShowJobsAsync(int version, bool more = false)
    {
        JobsError.Visibility = Visibility.Collapsed;
        var jobs = await _model.JobsAsync(more);
        if (version != _version)
        {
            return;
        }
        if (!more)
        {
            JobRows.Children.Clear();
            Jobs.Visibility = Show(jobs is not null);
        }
        else if (jobs is null)
        {
            // Keep the earlier pages and the same More button for a retry.
            JobsError.Visibility = Visibility.Visible;
            return;
        }
        if (jobs is not null)
        {
            Jobs.Header = jobs.Title;
            JobRows.Children.Add(Section(jobs with { Title = "" }));
            MoreJobs.Visibility = Show(_model.HasMoreJobs);
            MoreJobs.IsEnabled = _model.HasMoreJobs;
            if (!more && Jobs.IsExpanded)
            {
                await ShowRecentAsync();
            }
        }
    }

    private async void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (!_active || _changing || sender is not RadioButton { Tag: string name } tab ||
            !Enum.TryParse<InsightTab>(name, out var next) || next == _tab)
        {
            return;
        }
        _search++;
        _activity.Deactivate();
        _problems?.ViewModel.Deactivate();
        Cards.Children.Clear();
        Sections.Children.Clear();
        _tab = next;
        tab.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true });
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

    private async void OnDirection(object sender, RoutedEventArgs e)
    {
        _ascending = !_ascending;
        await LoadAsync();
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
        RecentJobs.Content = null;
        try
        {
            var recent = await _model.RecentAsync(Periods[period]);
            if (version == _version && period == Period.SelectedIndex)
            {
                RecentJobs.Content = recent is null ? Label(AppText.Get("granary.admin.subtitleJobs.historyError")) : Section(recent);
            }
        }
        catch (Exception)
        {
            if (version == _version)
            {
                RecentJobs.Content = Label(AppText.Get("granary.admin.subtitleJobs.historyError"));
            }
        }
    }

    private async void OnMoreJobs(object sender, RoutedEventArgs e)
    {
        if (!_active || _tab != InsightTab.Activity || !_model.HasMoreJobs || !MoreJobs.IsEnabled)
        {
            return;
        }
        int version = _version;
        MoreJobs.IsEnabled = false;
        try
        {
            await ShowJobsAsync(version, true);
        }
        catch (Exception)
        {
            if (version == _version)
            {
                JobsError.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            if (version == _version)
            {
                MoreJobs.IsEnabled = _model.HasMoreJobs;
            }
        }
    }

    private async void OnMore(object sender, RoutedEventArgs e) => await LoadAsync(more: true);

    private async void OnRefresh(object sender, RoutedEventArgs e) => await LoadAsync(refresh: true);
}
