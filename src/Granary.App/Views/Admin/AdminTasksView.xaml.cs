using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

/// <summary>Admin → Scheduled Tasks. Refresh in place while visible, without recreating the schedule editor.</summary>
public sealed partial class AdminTasksView : UserControl
{
    private readonly DispatcherQueueTimer _clock;
    private bool _active;

    public AdminTasksView()
    {
        ViewModel = App.Services.GetRequiredService<AdminTasksViewModel>();
        InitializeComponent();
        _clock = DispatcherQueue.CreateTimer();
        _clock.IsRepeating = false;
        WeakTick.Subscribe(_clock, this, static view => view.Tick());
    }

    public AdminTasksViewModel ViewModel { get; }
    public string ScanNote => AdminText.LinkAsText("web.admin.tasks.detail.scanLibrariesNote");

    public Task ActivateAsync()
    {
        _active = true;
        return ApplyAsync(ViewModel.ActivateAsync);
    }

    public void Deactivate()
    {
        _active = false;
        _clock.Stop();
        ViewModel.Deactivate();
        Bindings.StopTracking();
        TriggerRows.Children.Clear();
    }

    private async Task ApplyAsync(Func<Task> operation)
    {
        if (!_active || ViewModel.Busy)
        {
            return;
        }
        _clock.Stop();
        try
        {
            await operation();
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogger<AdminTasksView>>().LogError("Scheduled task action failed: {Failure}", ex.GetType().Name);
        }
        finally
        {
            if (_active)
            {
                _clock.Interval = TimeSpan.FromSeconds(ViewModel.Running ? 3 : 30);
                _clock.Start();
            }
        }
    }

    private async void Tick() => await ApplyAsync(() => ViewModel.RefreshAsync(automatic: true));

    private async void OnRefresh(object sender, RoutedEventArgs e) => await ApplyAsync(() => ViewModel.RefreshAsync());

    private async void OnOlder(object sender, RoutedEventArgs e) => await ApplyAsync(ViewModel.OlderAsync);

    private async void OnBack(object sender, RoutedEventArgs e) => await ApplyAsync(ViewModel.BackAsync);

    private async void OnDetail(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AdminTaskRow row })
        {
            await ApplyAsync(() => ViewModel.ShowAsync(row));
            if (_active && ViewModel.IsDetail)
            {
                BringIntoView();
            }
        }
    }

    private async void OnRun(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AdminTaskRow row })
        {
            await ApplyAsync(() => ViewModel.ChangeRunAsync(row));
        }
    }

    private void BringIntoView() => StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0 });

    public static Visibility Scan(AdminTaskRow? row) => row?.Key == "scan_libraries" ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility Empty(int count) => count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public static InfoBarSeverity Severity(bool error) => error ? InfoBarSeverity.Error : InfoBarSeverity.Success;
    public static Brush Bar(string state) => (Brush)Application.Current.Resources[state == "cancelling" ? "SiloWarningBrush" : "SiloPrimaryBrush"];
    public static Brush BadgeFill(bool failed, bool cancelled) => WebBadge.Fill(Tone(failed, cancelled));
    public static Brush BadgeBorder(bool failed, bool cancelled) => WebBadge.Border(Tone(failed, cancelled));
    public static Brush BadgeText(bool failed, bool cancelled) => WebBadge.Text(Tone(failed, cancelled));

    private static BadgeTone Tone(bool failed, bool cancelled) =>
        failed ? BadgeTone.Destructive : cancelled ? BadgeTone.Outline : BadgeTone.Secondary;
}
