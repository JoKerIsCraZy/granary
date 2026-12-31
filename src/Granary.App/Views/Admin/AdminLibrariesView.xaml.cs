using System.ComponentModel;
using Granary.Core.Realtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

/// <summary>The list, Scan Activity and Catalog Health in Silo's pages/AdminLibraries.tsx.</summary>
public sealed partial class AdminLibrariesView : UserControl
{
    private readonly ServerActivity _activity = App.Services.GetRequiredService<ServerActivity>();
    private readonly TimeProvider _time = App.Services.GetRequiredService<TimeProvider>();
    private readonly DispatcherQueueTimer _poll;
    private readonly DispatcherQueueTimer _delay;
    private IDisposable? _scanVisit;
    private IReadOnlyList<AdminScanRun>? _latest;
    private DateTimeOffset _retryDirectory;
    private DateTimeOffset _lastRead;
    private ContentDialog? _dialog;
    private bool _active;
    private bool _drawing;
    private bool _pollingJobs;
    private readonly Dictionary<(string Id, string Action), Control> _actions = [];
    private bool _wide;
    private string _tab = "libraries";

    public AdminLibrariesView()
    {
        ViewModel = App.Services.GetRequiredService<AdminLibrariesViewModel>();
        InitializeComponent();
        _poll = DispatcherQueue.CreateTimer();
        _poll.Interval = TimeSpan.FromSeconds(2);
        WeakTick.Subscribe(_poll, this, static view => view.RefreshActivity());
        _delay = DispatcherQueue.CreateTimer();
        _delay.IsRepeating = false;
        _delay.Interval = TimeSpan.FromMilliseconds(300);
        WeakTick.Subscribe(_delay, this, static view => view.SearchHealth());
    }

    public AdminLibrariesViewModel ViewModel { get; }
    public InfoBarSeverity Severity(bool error, string message) => error ? InfoBarSeverity.Error
        : message == AdminLibrariesViewModel.SavedWarning ? InfoBarSeverity.Warning : InfoBarSeverity.Success;

    public async Task ActivateAsync()
    {
        _active = true;
        _lastRead = _time.GetUtcNow();
        ViewModel.PropertyChanged += Changed;
        await ViewModel.ActivateAsync();
        if (!_active || !ViewModel.Active)
        {
            return;
        }
        _scanVisit ??= App.Services.GetRequiredService<RealtimeEvents>().FollowLibraryScans();
        ReadScans();
        Draw();
        _poll.Start();
    }

    public void Deactivate()
    {
        _active = false;
        Stop();
        ViewModel.PropertyChanged -= Changed;
        ViewModel.Deactivate();
        Bindings.StopTracking();
    }

    private void Stop()
    {
        _poll.Stop();
        _delay.Stop();
        _dialog?.Hide();
        _scanVisit?.Dispose();
        _scanVisit = null;
        _latest = null;
        _healthFilters.Clear();
        _retryDirectory = default;
        ScanAll.IsEnabled = false;
        _drag = null;
        _paths.Clear();
        _actions.Clear();
        _healthSearch = null;
        _searchPending = false;
        _activityFilter = null;
        _healthArea = null;
        HealthControls.Children.Clear();
        Rows.Children.Clear();
        LibrariesTab.Content = T("tabs.libraries");
        ActivityTab.Content = T("tabs.activity");
        HealthTab.Content = T("tabs.health");
    }

    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ViewModel.Active) && !ViewModel.Active)
        {
            Stop();
        }
        if (args.PropertyName == nameof(ViewModel.Ready))
        {
            ScanAll.IsEnabled = ViewModel.Ready && ViewModel.ScansComplete;
            foreach (var filter in _healthFilters)
            {
                filter.IsEnabled = ViewModel.Ready;
            }
        }
        if (args.PropertyName == nameof(ViewModel.Ready) && ViewModel.Ready && _dialog is null && !_pollingJobs)
        {
            Draw();
            if (_searchPending && !_delay.IsRunning)
            {
                DispatcherQueue.TryEnqueue(SearchHealth);
            }
        }
    }

    private async void RefreshActivity()
    {
        if (!_active || !ViewModel.Ready || _drag is not null)
        {
            return;
        }
        var now = _time.GetUtcNow();
        if (_dialog is not null)
        {
            if (_translationChanged is not null && ViewModel.Translations.Count > 0)
            {
                await ViewModel.PollTranslationsAsync();
                _translationChanged?.Invoke();
            }
            return;
        }
        if (ReadScans())
        {
            if (_tab != "health")
            {
                Draw();
            }
            else
            {
                UpdateTabs();
            }
        }
        if (_tab == "health")
        {
            return;
        }
        if (ViewModel.DirectoryStale && now >= _retryDirectory)
        {
            _retryDirectory = now.AddSeconds(30);
            _lastRead = now;
            await ViewModel.RefreshAsync();
            if (!ViewModel.DirectoryStale)
            {
                _retryDirectory = default;
            }
        }
        else if (now - _lastRead >= TimeSpan.FromSeconds(ViewModel.Jobs.Any(AdminLibrariesViewModel.Running) ? 5 : 60))
        {
            _lastRead = now;
            var previous = ViewModel.Jobs;
            bool more = ViewModel.MoreJobs;
            _pollingJobs = true;
            try
            {
                await ViewModel.PollJobsAsync();
            }
            finally
            {
                _pollingJobs = false;
            }
            if (more != ViewModel.MoreJobs || !previous.SequenceEqual(ViewModel.Jobs))
            {
                Draw();
            }
        }
    }

    private void OnWidth(object sender, SizeChangedEventArgs args)
    {
        bool wide = args.NewSize.Width >= 960;
        Grid.SetColumn(MainActions, wide ? 1 : 0);
        Grid.SetRow(MainActions, wide ? 0 : 1);
        Grid.SetColumnSpan(Heading, wide ? 1 : 2);
        Grid.SetColumnSpan(MainActions, wide ? 1 : 2);
        if (_wide == wide)
        {
            return;
        }
        _wide = wide;
        Draw();
    }

    private void UpdateTabs()
    {
        ScanAll.IsEnabled = ViewModel.Ready && ViewModel.ScansComplete;
        long active = ViewModel.ActiveCount;
        long health = (ViewModel.Unmatched ?? 0) + (ViewModel.MatcherCount ?? 0);
        LibrariesTab.Content = TabLabel("libraries", AdminText.Count(ViewModel.Libraries.Count));
        ActivityTab.Content = TabLabel("activity", active > 0 ? "● " + T("tabs.activeCount", ("count", active)) : null);
        HealthTab.Content = TabLabel("health", health > 0 ? AdminText.Count(health) : null);
        foreach (var tab in Tabs.Children.OfType<RadioButton>())
        {
            tab.IsChecked = tab.Tag as string == _tab;
        }

        static StackPanel TabLabel(string tab, string? count)
        {
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            head.Children.Add(Label(T("tabs." + tab), 13, bold: true));
            if (count is not null)
            {
                head.Children.Add(Badge(count, tab == "health" ? Amber : tab == "activity" ? Green : null));
            }
            return head;
        }
    }

    private async void OnTab(object sender, RoutedEventArgs args)
    {
        if (sender is RadioButton { Tag: string tab } && ViewModel.Ready)
        {
            await OpenTabAsync(tab);
        }
        else
        {
            UpdateTabs();
        }
    }

    private async Task OpenTabAsync(string tab, string? libraryId = null)
    {
        _delay.Stop();
        _searchPending = false;
        _healthFilters.Clear();
        _activityFilter = libraryId;
        _tab = tab;
        _healthArea = null;
        HealthControls.Children.Clear();
        _healthSearch = null;
        if (tab == "health")
        {
            await ViewModel.OpenHealthAsync();
        }
        else if (ViewModel.DirectoryStale)
        {
            _lastRead = _time.GetUtcNow();
            await ViewModel.RefreshAsync();
        }
        else
        {
            Draw();
        }
    }

    private async void OnRefresh(object sender, RoutedEventArgs args)
    {
        if (!ViewModel.Ready)
        {
            return;
        }
        var query = PendingQuery();
        _delay.Stop();
        _searchPending = false;
        _healthArea = null;
        await ViewModel.RefreshAsync();
        if (_tab == "health" && ViewModel.Ready && !ViewModel.IsError)
        {
            await ViewModel.OpenHealthAsync(query);
        }
    }

    private bool ReadScans()
    {
        var state = _activity.State;
        var scans = state.Connection == EventsConnection.Live ? state.Scans : null;
        bool complete = scans is not null && !state.ScansMayBeMore;
        if (ReferenceEquals(_latest, scans) && ViewModel.ScansComplete == complete)
        {
            return false;
        }
        _latest = scans;
        ViewModel.ApplyScans(scans, state.ScansMayBeMore);
        return true;
    }

    private Task ScanAsync(ManagedLibrary row, bool cancel)
    {
        if (ReadScans())
        {
            Draw();
        }
        return ViewModel.ScanAsync(row, cancel);
    }

    private async void OnScanAll(object sender, RoutedEventArgs args)
    {
        if (ReadScans())
        {
            Draw();
        }
        await ViewModel.ScanAllAsync();
    }

    private async void OnCreate(object sender, RoutedEventArgs args) => await EditAsync(null, "general");

    private Button Remember(Button control, ManagedLibrary library, string command)
    {
        _actions[(library.Id, command)] = control;
        return control;
    }

    private void Draw()
    {
        if (!_active || !ViewModel.Ready || _drawing || _dialog is not null)
        {
            return;
        }
        _drawing = true;
        try
        {
            var focused = XamlRoot is { } root ? Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as Control : null;
            var key = _actions.FirstOrDefault(pair => ReferenceEquals(pair.Value, focused)).Key;
            var focusState = focused?.FocusState ?? FocusState.Unfocused;
            _actions.Clear();
            Rows.Children.Clear();
            UpdateTabs();
            HealthControls.Visibility = Visible(_tab == "health");
            if (_tab != "health" && !ViewModel.ScansComplete)
            {
                Rows.Children.Add(Card(Label(AppText.Get("granary.serverActivity.scansMayBeRunning"), muted: true)));
            }
            switch (_tab)
            {
                case "libraries": DrawLibraries(); break;
                case "activity": DrawActivity(); break;
                case "health": DrawHealth(); break;
            }
            if (key.Id is not null && focusState != FocusState.Unfocused && _actions.TryGetValue(key, out var target))
            {
                if (!target.IsEnabled)
                {
                    target = _actions[(key.Id, "edit")];
                }
                if (!target.Focus(focusState))
                {
                    var fallback = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot);
                    target.Loaded += Restore;
                    void Restore(object sender, RoutedEventArgs args)
                    {
                        target.Loaded -= Restore;
                        if (_active && _dialog is null && target.XamlRoot is { } current &&
                            ReferenceEquals(Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(current), fallback))
                        {
                            target.Focus(focusState);
                        }
                    }
                }
            }
        }
        finally
        {
            _drawing = false;
        }
    }

    private static string T(string suffix, params (string Name, object? Value)[] values) =>
        AppText.Get($"web.admin.libraries.{suffix}", values);

    private static string Editor(string suffix, params (string Name, object? Value)[] values) =>
        AppText.Get($"web.admin.common.libraryEditor.{suffix}", values);

    private static string Count(string suffix, long n) => T(suffix, ("count", n), ("count_text", AdminText.Count(n)));
    private static string Date(DateTimeOffset? stamp) => stamp is { } date ? DateText.DateTime(date.LocalDateTime, seconds: false) : "—";
    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    private static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
}
