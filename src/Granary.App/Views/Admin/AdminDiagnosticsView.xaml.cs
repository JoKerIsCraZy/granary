using System.ComponentModel;
using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using Windows.System;

namespace Granary.App.Views.Admin;

/// <summary>Client Diagnostics. The filter dates and times are local. Only Apply changes the server query.</summary>
public sealed partial class AdminDiagnosticsView : UserControl
{
    private bool _updating;
    private bool _active;
    private Popup? _sheet;
    private ContentDialog? _confirm;

    public AdminDiagnosticsView()
    {
        ViewModel = App.Services.GetRequiredService<AdminDiagnosticsViewModel>();
        InitializeComponent();
        FromTime.Header = AppText.Get("web.admin.diagnostics.filters.from");
        ToTime.Header = AppText.Get("web.admin.diagnostics.filters.to");
        Uploads.Header = AppText.Get("web.admin.diagnostics.page.clientUploads");
        PlatformPicker.ItemsSource = DiagnosticRow.Platforms.Select(DiagnosticRow.PlatformName).ToArray();
        TypePicker.ItemsSource = DiagnosticRow.Types.Select(type => DiagnosticRow.TypeName(type, filter: true)).ToArray();
        From.DateChanged += OnDate;
        To.DateChanged += OnDate;
        ClearInputs();
    }

    public AdminDiagnosticsViewModel ViewModel { get; }
    public event EventHandler<string>? SessionRequested;

    public async Task ActivateAsync()
    {
        _active = true;
        ViewModel.PropertyChanged += OnChanged;
        await RunAsync(ViewModel.ActivateAsync);
    }

    public void Deactivate()
    {
        _active = false;
        ViewModel.PropertyChanged -= OnChanged;
        HideDetail();
        ViewModel.Deactivate();
        Bindings.StopTracking();
    }

    public static string Upper(string key) => AppText.Upper(AppText.Get(key));
    public static InfoBarSeverity Severity(bool error) => error ? InfoBarSeverity.Error : InfoBarSeverity.Success;

    public static Visibility ShowBusy(bool busy) => busy ? Visibility.Visible : Visibility.Collapsed;

    public static Brush StateFill(DiagnosticReport report) => WebBadge.Fill(Tone(report));
    public static Brush StateBorder(DiagnosticReport report) => WebBadge.Border(Tone(report));
    public static Brush StateText(DiagnosticReport report) => WebBadge.Text(Tone(report));

    private static BadgeTone Tone(DiagnosticReport report) => report.State switch
    {
        "ready" => BadgeTone.Good,
        "failed" => BadgeTone.Bad,
        _ => BadgeTone.Waiting,
    };

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.Active) && !ViewModel.Active)
        {
            HideDetail();
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (!_active || ViewModel.Busy)
        {
            return;
        }
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogger<AdminDiagnosticsView>>()
                .LogError("Diagnostics action failed: {Failure}", ex.GetType().Name);
        }
        finally
        {
            _updating = true;
            Uploads.IsOn = ViewModel.UploadsEnabled;
            _updating = false;
        }
    }

    private async void OnUploads(object sender, RoutedEventArgs e)
    {
        if (!_updating && _active)
        {
            bool next = Uploads.IsOn;
            if (ViewModel.Busy)
            {
                _updating = true;
                Uploads.IsOn = ViewModel.UploadsEnabled;
                _updating = false;
                return;
            }
            await RunAsync(() => ViewModel.SetUploadsAsync(next));
        }
    }

    private void ClearInputs()
    {
        UserBox.Text = IdBox.Text = "";
        PlatformPicker.SelectedIndex = TypePicker.SelectedIndex = 0;
        From.Date = To.Date = null;
        FromTime.Time = TimeSpan.Zero;
        ToTime.Time = new TimeSpan(23, 59, 0);
    }

    private void OnDate(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        Times.Visibility = From.Date is null && To.Date is null ? Visibility.Collapsed : Visibility.Visible;
        FromTime.Visibility = From.Date is null ? Visibility.Collapsed : Visibility.Visible;
        ToTime.Visibility = To.Date is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static DateTimeOffset? Instant(CalendarDatePicker date, TimePicker time) =>
        date.Date is { } day ? new DateTimeOffset(DateTime.SpecifyKind(day.Date + time.Time, DateTimeKind.Local)) : null;

    private Task FilterAsync() => RunAsync(() => ViewModel.ApplyAsync(new(UserBox.Text,
        DiagnosticRow.Platforms[Math.Max(0, PlatformPicker.SelectedIndex)], DiagnosticRow.Types[Math.Max(0, TypePicker.SelectedIndex)],
        Instant(From, FromTime), Instant(To, ToTime), IdBox.Text)));

    private async void OnApply(object sender, RoutedEventArgs e) => await FilterAsync();

    private async void OnFilterKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await FilterAsync();
        }
    }

    private async void OnClear(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Ready)
        {
            ClearInputs();
            await FilterAsync();
        }
    }

    private async void OnPrevious(object sender, RoutedEventArgs e) => await RunAsync(ViewModel.PreviousAsync);
    private async void OnNext(object sender, RoutedEventArgs e) => await RunAsync(ViewModel.NextAsync);
    private async void OnRefresh(object sender, RoutedEventArgs e) => await RunAsync(ViewModel.RefreshAsync);

    private async void OnOpen(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DiagnosticRow item } opener && ViewModel.Ready && _sheet is null)
        {
            await RunAsync(async () =>
            {
                await ViewModel.OpenAsync(item);
                if (_active && ViewModel.Selected is { } row && XamlRoot is not null)
                {
                    ShowDetail(row, opener);
                }
            });
        }
    }

    private void HideDetail()
    {
        _confirm?.Hide();
        if (_sheet is { } sheet)
        {
            sheet.IsOpen = false;
        }
    }

    private async Task DeleteAsync(DiagnosticRow row)
    {
        if (_confirm is not null || !_active || !ReferenceEquals(ViewModel.Selected, row))
        {
            return;
        }
        // The confirmation is a separate modal surface. Keep the exact report that opened it.
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = AppText.Get("web.admin.diagnostics.delete.title"),
            Content = new TextBlock { Text = AppText.Get("web.admin.diagnostics.delete.description", "id", row.ShortId), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = AppText.Get("web.admin.diagnostics.delete.confirm"),
            CloseButtonText = AppText.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
            PrimaryButtonStyle = (Style)Resources["AdminDestructiveButtonStyle"],
        };
        _confirm = dialog;
        try
        {
            if (await dialog.ShowLocalizedAsync() == ContentDialogResult.Primary && _active && ReferenceEquals(ViewModel.Selected, row))
            {
                await ViewModel.DeleteAsync(row);
                if (ViewModel.Selected is null)
                {
                    HideDetail();
                }
            }
        }
        finally
        {
            _confirm = null;
        }
    }

    private async Task DownloadAsync(DiagnosticRow row)
    {
        if (!row.Ready || !ReferenceEquals(ViewModel.Selected, row))
        {
            return;
        }
        string tag = new(row.ShortId.Where(char.IsAsciiLetterOrDigit).Take(48).ToArray());
        var picker = new FileSavePicker(XamlRoot.ContentIslandEnvironment.AppWindowId)
        {
            SuggestedStartLocation = PickerLocationId.Downloads,
            SuggestedFileName = $"silo-diagnostics-{tag}.tar.gz",
        };
        picker.FileTypeChoices.Add("Gzip", [".gz"]);
        var file = await picker.PickSaveFileAsync();
        if (file is not null && _active && ReferenceEquals(ViewModel.Selected, row))
        {
            await ViewModel.SaveBundleAsync(row, file.Path);
        }
    }
}
