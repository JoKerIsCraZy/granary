using Granary.Core.Api.Admin;
using Granary.Core.Realtime;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

/// <summary>The native cards and sortable table of LiveActivityTab.tsx share the existing session actions.</summary>
public sealed partial class AdminActivityView
{
    private ServerActivity? _events;
    private IReadOnlyList<AdminPlaybackSession>? _lastSessions;
    private AdminSessionRow? _selected;
    private bool? _cards;
    private bool _listening;
    private int _consoleRead;

    internal void UseInsightsHeader()
    {
        ViewModel.UseInsights();
        _events = App.Services.GetRequiredService<ServerActivity>();
        _cards = AdminActivityViewModel.ReadLayout();
        FullStreams.ItemsSource = null;
        ActivityHeader.Visibility = ActivityFilters.Visibility = IpLookupCard.Visibility = FullStreams.Visibility = Visibility.Collapsed;
        InsightsToolbar.Visibility = Visibility.Visible;
        LiveSort.Visibility = Visibility.Collapsed;
    }

    private void StartLive()
    {
        if (_events is null || _listening)
        {
            return;
        }
        _listening = true;
        _events.Changed += OnServerActivity;
        // The initial GET owns the first snapshot. Ignore unrelated task and scan changes that retain this list.
        var state = _events.State;
        _lastSessions = state.Sessions;
        ShowConnection(state);
        UpdateLayoutChoice();
    }

    private void StopLive()
    {
        if (_events is null || !_listening)
        {
            return;
        }
        _listening = false;
        _events.Changed -= OnServerActivity;
        _lastSessions = null;
        HideDetails();
    }

    private void OnServerActivity(object? sender, EventArgs e) => DispatcherQueue.TryEnqueue(() =>
    {
        if (!_listening || _events is null)
        {
            return;
        }
        var state = _events.State;
        ShowConnection(state);
        if (!ReferenceEquals(state.Sessions, _lastSessions))
        {
            _lastSessions = state.Sessions;
            if (state.Sessions is { } sessions && state.Channels.Contains(EventsChannels.Sessions))
            {
                ViewModel.ShowLive(sessions);
            }
        }
    });

    private void ShowConnection(ServerActivityState state)
    {
        bool supported = state.Channels.Contains(EventsChannels.Sessions);
        bool connected = supported && state.Connection == EventsConnection.Live;
        LiveStatus.Text = !supported ? AutoRefreshEvery : AppText.Get(state.Connection switch
        {
            EventsConnection.Live => "web.admin.activity.realtime.live",
            EventsConnection.Connecting => "web.admin.activity.realtime.connecting",
            _ => "web.admin.activity.realtime.disconnected",
        });
        LiveDot.Fill = (Brush)Application.Current.Resources[connected ? "SiloSuccessBrush" : "SiloMutedBrush"];
    }

    private void OnLayout(object sender, RoutedEventArgs e)
    {
        _cards = ReferenceEquals(sender, CardsToggle);
        AdminActivityViewModel.SaveLayout(_cards.Value);
        UpdateLayoutChoice();
    }

    private void UpdateLayoutChoice()
    {
        if (_selected is { } selected && !ViewModel.Streams.Contains(selected))
        {
            HideDetails();
        }
        if (ViewModel.State is LibraryLoadState.Ready or LibraryLoadState.Empty)
        {
            _cards ??= ViewModel.PreferCards;
        }
        bool cards = _cards is true;
        bool shown = ViewModel.Streams.Count != 0 && ViewModel.HasStreams;
        CardsToggle.IsChecked = cards;
        TableToggle.IsChecked = _cards is false;
        LiveCards.Visibility = LiveSort.Visibility = cards && shown ? Visibility.Visible : Visibility.Collapsed;
        LiveTable.Visibility = !cards && shown ? Visibility.Visible : Visibility.Collapsed;
        LiveCards.ItemsSource = cards ? ViewModel.Streams : null;
        LiveRows.ItemsSource = cards ? null : ViewModel.Streams;
        foreach (var header in LiveSort.Children.Concat(TableSort.Children).OfType<Button>())
        {
            if (header.Tag is string name && Enum.TryParse<ActivitySort>(name, out var sort))
            {
                string key = sort switch
                {
                    ActivitySort.Media => "web.admin.activity.column.stream",
                    ActivitySort.Username => "web.admin.activity.column.user",
                    ActivitySort.Method => "web.admin.activity.column.playback",
                    ActivitySort.Bitrate => "web.admin.activity.column.bitrate",
                    ActivitySort.Node => "web.admin.activity.column.route",
                    _ => "web.admin.activity.column.time",
                };
                header.Content = AppText.Get(key) + (ViewModel.Order != sort ? "" : ViewModel.Descending ? " ↓" : " ↑");
            }
        }
    }

    private void OnSort(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name } && Enum.TryParse<ActivitySort>(name, out var sort))
        {
            ViewModel.Sort(sort);
        }
    }

    private void OnOpenLookup(object sender, RoutedEventArgs e)
    {
        ViewModel.IsIpLookupOpen = true;
        IpLookupCard.StartBringIntoView();
    }

    private void OnLiveDetails(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } row || !ViewModel.Streams.Contains(row))
        {
            return;
        }
        bool close = _selected == row;
        HideDetails();
        if (close)
        {
            return;
        }
        _selected = row;
        row.IsExpanded = true;
        FullStreams.ItemsSource = new[] { row };
        LiveDetail.Visibility = FullStreams.Visibility = Visibility.Visible;
        LiveDetail.StartBringIntoView();
    }

    private void OnCloseLiveDetail(object sender, RoutedEventArgs e) => HideDetails();

    private void HideDetails()
    {
        _consoleRead++;
        _selected = null;
        ConsolePanel.Visibility = LiveDetail.Visibility = FullStreams.Visibility = Visibility.Collapsed;
        FullStreams.ItemsSource = null;
        FfmpegLines.Text = "";
    }

    private async void OnViewLogs(object sender, RoutedEventArgs e)
    {
        if (_selected is not { } row)
        {
            return;
        }
        int read = ++_consoleRead;
        FfmpegLines.Text = AppText.Get("web.admin.activity.panel.loadingFfmpeg");
        ConsolePanel.Visibility = Visibility.Visible;
        await Guard(async () =>
        {
            var lines = await ViewModel.ConsoleAsync(row);
            if (read == _consoleRead && _selected == row && _listening)
            {
                FfmpegLines.Text = lines switch
                {
                    null => LibraryErrors.Unreachable,
                    { Length: 0 } => AppText.Get("web.admin.activity.panel.noFfmpegRows"),
                    _ => string.Join(Environment.NewLine, lines),
                };
            }
        }, "The stream console could not be read");
    }
}
