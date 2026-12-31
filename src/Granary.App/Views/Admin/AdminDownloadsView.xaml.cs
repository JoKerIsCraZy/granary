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
using static Granary.Core.ViewModels.Admin.DownloadStorageText;

namespace Granary.App.Views.Admin;

/// <summary>The five server download tabs share a single vertical scroller with the surrounding admin area.</summary>
public sealed partial class AdminDownloadsView : UserControl
{
    private sealed record JobFocus(string Id, string Action);
    private readonly Dictionary<JobFocus, Control> _jobControls = [];
    private readonly ServerActivity _activity = App.Services.GetRequiredService<ServerActivity>();
    private readonly TimeProvider _time = App.Services.GetRequiredService<TimeProvider>();
    private readonly DispatcherQueueTimer _clock;
    private readonly DispatcherQueueTimer _delay;
    private AdminDownloadPreparationList? _seen;
    private DateTimeOffset _lastRead;
    private ContentDialog? _dialog;
    private TextBox? _search;
    private bool _active;
    private bool _building;
    private bool _pending;
    private string? _builtTab;
    private int _columns = 5;

    public AdminDownloadsView()
    {
        ViewModel = App.Services.GetRequiredService<AdminDownloadsViewModel>();
        InitializeComponent();
        _clock = DispatcherQueue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(2);
        WeakTick.Subscribe(_clock, this, static view => view.Tick());
        _delay = DispatcherQueue.CreateTimer();
        _delay.Interval = TimeSpan.FromMilliseconds(280);
        _delay.IsRepeating = false;
        WeakTick.Subscribe(_delay, this, static view => view.ApplySearch());
    }

    public AdminDownloadsViewModel ViewModel { get; }
    private DownloadQuery Query => ViewModel.Query;
    public InfoBarSeverity Severity(bool error) => error ? InfoBarSeverity.Error : InfoBarSeverity.Success;

    public async Task ActivateAsync()
    {
        _active = true;
        _seen = _activity.State.Preparations;
        _lastRead = _time.GetUtcNow();
        ViewModel.PropertyChanged += Changed;
        await ViewModel.ActivateAsync();
        if (_active && ViewModel.Active)
        {
            _clock.Start();
        }
    }

    public void Deactivate()
    {
        _active = false;
        Clear();
        ViewModel.PropertyChanged -= Changed;
        ViewModel.Deactivate();
        Bindings.StopTracking();
    }

    private void Clear()
    {
        _delay.Stop();
        _clock.Stop();
        _dialog?.Hide();
        _seen = null;
        SetCount(0);
        _search = null;
        _pending = false;
        _builtTab = null;
        _bars.Clear();
        _jobControls.Clear();
        Summary.Children.Clear();
        Filters.Children.Clear();
        Tools.Children.Clear();
        ContentRows.Children.Clear();
        LoadMore.Visibility = Visibility.Collapsed;
    }

    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ViewModel.Active) && !ViewModel.Active)
        {
            Clear();
        }
        if (args.PropertyName == nameof(ViewModel.Ready) && ViewModel.Ready)
        {
            Draw();
            if (_pending && !_delay.IsRunning)
            {
                DispatcherQueue.TryEnqueue(ApplySearch);
            }
        }
    }

    private async void Tick()
    {
        if (!_active || !ViewModel.Ready || _dialog is not null)
        {
            return;
        }
        var current = _activity.State.Preparations;
        bool changed = !ReferenceEquals(_seen, current);
        var now = _time.GetUtcNow();
        if (changed)
        {
            var previous = _seen;
            _seen = current;
            if (current is not null && ViewModel.ApplyProgress(current))
            {
                UpdateBars();
            }
            changed = current is not null && (previous is null || previous.Counts != current.Counts ||
                !previous.Items.Select(j => (j.Id, j.State)).SequenceEqual(current.Items.Select(j => (j.Id, j.State))));
        }
        if (Query.Tab == "preparation" && (changed || now - _lastRead >= ServerActivity.PreparationsRefresh))
        {
            _lastRead = now;
            await ViewModel.RefreshQueueAsync();
        }
        else if (current is not null && changed)
        {
            SetCount(current.Counts.Active);
        }
    }

    private void SetCount(int count)
    {
        var tab = (RadioButton)Tabs.Children[1];
        tab.Content = T("tabs.preparation") + (count > 0 ? "   " + AdminText.Count(count) : "");
    }

    private void OnWidth(object sender, SizeChangedEventArgs args)
    {
        int columns = args.NewSize.Width switch { >= 1040 => 5, >= 820 => 4, >= 580 => 3, >= 365 => 2, _ => 1 };
        if (_columns == columns)
        {
            return;
        }
        _columns = columns;
        if (_active && ViewModel.Ready)
        {
            Draw();
        }
    }

    private async void OnTab(object sender, RoutedEventArgs args)
    {
        if (sender is RadioButton { Tag: string tab } && tab != Query.Tab)
        {
            if (ViewModel.Ready)
            {
                await OpenAsync(new(tab));
            }
            else
            {
                SelectTab();
            }
        }
    }

    private void SelectTab()
    {
        foreach (var tab in Tabs.Children.OfType<RadioButton>())
        {
            tab.IsChecked = tab.Tag as string == Query.Tab;
        }
        SetCount(ViewModel.Jobs.Counts.Active);
    }

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.Ready)
        {
            return;
        }
        _delay.Stop();
        _pending = false;
        _builtTab = null;
        await ViewModel.RefreshSearchAsync(_search?.Text);
    }

    private async void OnMore(object sender, RoutedEventArgs args) => await ViewModel.MoreAsync();

    private Task OpenAsync(DownloadQuery next)
    {
        _delay.Stop();
        _pending = false;
        if (next.Tab != Query.Tab)
        {
            _builtTab = null;
        }
        return ViewModel.OpenAsync(next);
    }

    private async void ApplySearch()
    {
        if (!_pending || !ViewModel.Ready || _search is null)
        {
            return;
        }
        _pending = false;
        await ViewModel.OpenAsync(Query with { Search = _search.Text.Trim() });
    }

    private void Draw()
    {
        if (!_active || !ViewModel.Ready || _building)
        {
            return;
        }
        _building = true;
        try
        {
            var focused = XamlRoot is { } root ? Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as Control : null;
            var key = focused?.Tag as JobFocus;
            var focusState = focused?.FocusState ?? FocusState.Unfocused;
            _jobControls.Clear();
            SelectTab();
            _bars.Clear();
            Summary.Children.Clear();
            ContentRows.Children.Clear();
            if (_builtTab != Query.Tab)
            {
                _builtTab = Query.Tab;
                Filters.Children.Clear();
                _search = null;
                BuildFilters();
            }
            switch (Query.Tab)
            {
                case "storage": DrawStorage(); break;
                case "preparation": DrawPreparation(); break;
                case "files": DrawFiles(); break;
                case "devices": DrawDevices(); break;
                case "history": DrawHistory(); break;
            }
            DrawTools();
            Summary.Visibility = Show(Summary.Children.Count > 0);
            Filters.Visibility = Show(Filters.Children.Count > 0);
            LoadMore.Visibility = Show(ViewModel.HasMore);
            if (key is not null && focusState != FocusState.Unfocused)
            {
                var target = _jobControls.GetValueOrDefault(key) ?? _jobControls.GetValueOrDefault(new(key.Id, "select"));
                if (target is not null && !target.Focus(focusState))
                {
                    // A templated checkbox can receive focus only once it has entered the visual tree.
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
            _building = false;
        }
    }

    private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    private static string T(string key, params (string Name, object? Value)[] values) => AppText.Get($"web.admin.downloads.{key}", values);
    private static string Date(DateTimeOffset? value) => value.HasValue ? DateText.DateTime(value.Value.LocalDateTime, seconds: false) : "—";
    private static string Dot(params string?[] items) => string.Join(" · ", items.Where(s => !string.IsNullOrWhiteSpace(s)));
}
