using System.ComponentModel;
using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

/// <summary>AdminLogs.tsx with a shared request and playback scope, live streams and independent cursor history.</summary>
public sealed partial class AdminLogsView : UserControl
{
    private static readonly string[] Levels = ["all", "debug", "info", "warn", "error"];

    // The web suggests the documented components while admitting any exact name the server emits.
    private static readonly string[] Components =
    [
        "access", "activitylog", "adminjob", "ai", "api", "app", "audiobooks",
        "auth", "autoscan", "catalog", "chapterthumbs", "diagnostics", "downloads", "ebooks",
        "ffmpeg", "historyimport", "jellycompat", "libraryingest", "manga", "metadata", "nodeconfig",
        "nodepool", "noderecipe", "nodesessions", "notifications", "opslog", "playback", "plugins",
        "policy", "proxy", "ratelimit", "recommendations", "requests", "scanner", "scanqueue",
        "sections", "settings", "taskmanager", "telemetry", "transcodenode", "watchlist", "watchsync",
        "webhook_sync", "webhooksync", "worker",
    ];

    private readonly DispatcherQueueTimer _delay;
    private bool _active;
    private bool _pending;
    private AdminSideSheet? _detail;

    public AdminLogsView() : this(null) { }

    internal AdminLogsView(string? playback)
    {
        ViewModel = App.Services.GetRequiredService<AdminLogsViewModel>();
        ViewModel.InitialPlayback = playback;
        InitializeComponent();
        _delay = DispatcherQueue.CreateTimer();
        _delay.Interval = TimeSpan.FromMilliseconds(300);
        _delay.IsRepeating = false;
        WeakTick.Subscribe(_delay, this, static view => view.ApplyFilters());
        LevelPicker.ItemsSource = Levels.Select(value => value == "all" ? AppText.Get("web.admin.logs.filters.allLevels")
            : AppText.Get($"web.admin.logs.level.{value}")).ToArray();
        LevelPicker.SelectedIndex = 0;
        PlaybackInput.Text = playback ?? "";
        ComponentInput.ItemsSource = Components;
        ShowFilters();
    }

    public AdminLogsViewModel ViewModel { get; }
    public string StreamHeading => AppText.Upper(AppText.Get("web.admin.logs.page.streamLabel"));

    public async Task ActivateAsync()
    {
        _active = true;
        ViewModel.PropertyChanged += OnChanged;
        await ViewModel.ActivateAsync();
        UpdateControls();
    }

    public void Deactivate()
    {
        _active = false;
        _delay.Stop();
        _detail?.Close();
        ViewModel.PropertyChanged -= OnChanged;
        ViewModel.Deactivate();
        Entries.Children.Clear();
        Bindings.StopTracking();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs args)
    {
        switch (args.PropertyName)
        {
            case nameof(ViewModel.Active) when !ViewModel.Active:
                _detail?.Close();
                _delay.Stop();
                break;
            case nameof(ViewModel.Ready):
                UpdateControls();
                if (ViewModel.Ready && _pending && !_delay.IsRunning)
                {
                    DispatcherQueue.TryEnqueue(ApplyFilters);
                }
                break;
            case nameof(ViewModel.Rows):
                ShowRows();
                break;
            case nameof(ViewModel.Summary):
                ShowSummary();
                break;
        }
    }

    private void UpdateControls() => Pager.IsEnabled = ViewModel.Ready && !_pending;

    private void OnInput(object sender, TextChangedEventArgs args) => QueueFilters();
    private void OnLevel(object sender, SelectionChangedEventArgs args) => QueueFilters(immediate: true);
    private void OnTab(object sender, RoutedEventArgs args) => QueueFilters(immediate: true);

    private void OnComponent(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            sender.ItemsSource = Components.Where(c => c.Contains(sender.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        QueueFilters();
    }

    private void OnEncoder(object sender, RoutedEventArgs args)
    {
        ComponentInput.Text = ComponentInput.Text == "ffmpeg" ? "" : "ffmpeg";
        AppTab.IsChecked = true;
        QueueFilters(immediate: true);
    }

    private void ShowFilters()
    {
        bool audit = AuditTab.IsChecked == true;
        AppFilters.Visibility = audit ? Visibility.Collapsed : Visibility.Visible;
        AuditFilters.Visibility = audit ? Visibility.Visible : Visibility.Collapsed;
        bool ffmpeg = ComponentInput.Text == "ffmpeg";
        FilterEncoder.Content = AppText.Get(ffmpeg ? "web.admin.logs.ffmpeg.showingOnly" : "web.admin.logs.ffmpeg.filter");
        OpenEncoder.Content = AppText.Get(ffmpeg ? "web.admin.logs.ffmpeg.showingOnly" : "web.admin.logs.ffmpeg.open");
        foreach (Button button in new[] { FilterEncoder, OpenEncoder })
        {
            button.BorderBrush = ColorFor(ffmpeg ? "SiloPrimaryBrush" : "SiloBorderBrush");
            button.Foreground = ColorFor(ffmpeg ? "SiloPrimaryBrush" : "SiloMutedBrush");
        }
        string playback = PlaybackInput.Text.Trim();
        PlaybackBadge.Visibility = playback.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        PlaybackLabel.Text = AppText.Get("web.admin.logs.filters.playbackSessionChip", "id", LogRow.Short(playback));
    }

    private void QueueFilters(bool immediate = false)
    {
        if (!_active || !ViewModel.Active)
        {
            return;
        }
        _pending = true;
        _delay.Stop();
        ShowFilters();
        UpdateControls();
        if (immediate)
        {
            ApplyFilters();
        }
        else
        {
            _delay.Start();
        }
    }

    // A slow handshake must not consume a later edit. After it settles we read the current controls, once.
    private async void ApplyFilters()
    {
        if (!_active || !_pending || !ViewModel.Ready)
        {
            return;
        }
        _pending = false;
        static string? Read(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        await ViewModel.SetAsync(new LogFilter(AuditTab.IsChecked == true, Read(PlaybackInput.Text), Read(RequestInput.Text),
            LevelPicker.SelectedIndex > 0 ? Levels[LevelPicker.SelectedIndex] : null, Read(ComponentInput.Text), Read(MessageInput.Text),
            Read(ActionInput.Text), Read(ActorInput.Text), Read(TargetTypeInput.Text), Read(TargetIdInput.Text),
            Read(MethodInput.Text), Read(ClientInput.Text)));
        UpdateControls();
    }

    private async void OnBrowse(object sender, RoutedEventArgs args) => await ViewModel.BrowseAsync();
    private async void OnReconnect(object sender, RoutedEventArgs args) => await ViewModel.ReconnectAsync();
    private async void OnOlder(object sender, RoutedEventArgs args) => await ViewModel.OlderAsync();
    private async void OnNewer(object sender, RoutedEventArgs args) => await ViewModel.NewerAsync();
    private async void OnRetry(object sender, RoutedEventArgs args) => await ViewModel.RetryAsync();

    private static Brush ColorFor(string key) => (Brush)Application.Current.Resources[key];

    private void ShowSummary()
    {
        SummaryMetrics.Children.Clear();
        if (ViewModel.Summary is not { } summary)
        {
            SummaryCard.Visibility = Visibility.Collapsed;
            return;
        }
        SummaryCard.Visibility = Visibility.Visible;
        Metric("playbackSession", LogRow.Short(summary.Session));
        Metric("applicationLogs", summary.Application);
        Metric("ffmpegLogs", summary.Ffmpeg);
        Metric("auditLogs", summary.Audit);
        Metric("firstSeen", summary.First);
        Metric("nodesSeen", summary.Nodes);
        if (summary.Last != "-")
        {
            Metric("lastSeen", summary.Last);
        }

        void Metric(string name, string value)
        {
            var metric = new StackPanel { Spacing = 4, MaxWidth = 210 };
            metric.Children.Add(new TextBlock
            {
                Text = AppText.Get($"web.admin.logs.summary.{name}"),
                Style = (Style)Resources["AdminColumnHeadingStyle"],
            });
            metric.Children.Add(new TextBlock { Text = value, FontSize = 13, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
            SummaryMetrics.Children.Add(metric);
        }
    }
}
