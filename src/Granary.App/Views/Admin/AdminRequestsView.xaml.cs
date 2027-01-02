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
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Views.Admin;

/// <summary>One visit to the admin request queue. Details and a reason prompt belong to the row that opened them.</summary>
public sealed partial class AdminRequestsView : UserControl
{
    private bool _active;
    private bool _selecting;
    private ContentDialog? _dialog;

    public AdminRequestsView()
    {
        ViewModel = App.Services.GetRequiredService<AdminRequestsViewModel>();
        InitializeComponent();
        Media.SelectedIndex = 0;
        ViewModel.PropertyChanged += ModelChanged;
    }

    public AdminRequestsViewModel ViewModel { get; }

    public static string Count(int count) => AdminText.Count(count);

    /// <summary>A tab's count stands out while it asks for someone: requests that wait in the accent, failed ones in red.</summary>
    public static Brush CountFill(string tab, int count) =>
        CountTone(tab, count) is { } tone ? WebBadge.Fill(tone) : new SolidColorBrush(Color.FromArgb(0x1A, 0xE8, 0xE8, 0xEC));

    public static Brush CountText(string tab, int count) =>
        CountTone(tab, count) is { } tone ? WebBadge.Text(tone) : (Brush)Application.Current.Resources["SiloForegroundBrush"];

    private static BadgeTone? CountTone(string tab, int count) => (tab, count) switch
    {
        ("Pending", > 0) => BadgeTone.Primary,
        ("Failed", > 0) => BadgeTone.Destructive,
        _ => null,
    };

    /// <summary>"Needs approval 3" for a screen reader, which reads neither text of a tab that holds its label and its count.</summary>
    public static string TabName(string label, int count, bool hasCounts) =>
        hasCounts ? $"{AppText.Get(label)} {AdminText.Count(count)}" : AppText.Get(label);

    public static InfoBarSeverity Severity(bool failed) => failed ? InfoBarSeverity.Error : InfoBarSeverity.Success;

    /// <summary>The film in a poster's place while the title has none.</summary>
    public static Visibility Without(Uri? poster) => poster is null ? Visibility.Visible : Visibility.Collapsed;

    public static string ActionName(string action, string title) =>
        AppText.Get("web.admin.requests.action.ariaLabel", ("action", action), ("title", title));

    public async Task ActivateAsync()
    {
        _active = true;
        await ViewModel.ActivateAsync();
        if (_active)
        {
            SelectTab();
        }
    }

    public void Deactivate()
    {
        _active = false;
        _dialog?.Hide();
        ViewModel.PropertyChanged -= ModelChanged;
        ViewModel.Deactivate();
        Bindings.StopTracking();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AdminRequestsViewModel.View))
        {
            SelectTab();
        }
        if (e.PropertyName == nameof(AdminRequestsViewModel.IsAvailable) && !ViewModel.IsAvailable)
        {
            _dialog?.Hide();
        }
    }

    private void SelectTab()
    {
        _selecting = true;
        RadioButton selected = ViewModel.View switch
        {
            AdminRequestView.InProgress => InProgressTab,
            AdminRequestView.Failed => FailedTab,
            AdminRequestView.Done => DoneTab,
            _ => PendingTab,
        };
        selected.IsChecked = true;
        _selecting = false;
    }

    private void OnSettings(object sender, RoutedEventArgs e) => AdminWebLinks.Open(ViewModel.Server, AdminWebLinks.RequestsSettings);

    private async void OnTab(object sender, RoutedEventArgs e)
    {
        if (!_selecting && sender is RadioButton { Tag: string key } && Enum.TryParse<AdminRequestView>(key, out var view))
        {
            await RunAsync(() => ViewModel.SelectAsync(view));
        }
    }

    private async void OnRefresh(object sender, RoutedEventArgs e) => await RunAsync(ViewModel.RefreshAsync);
    private async void OnMore(object sender, RoutedEventArgs e) => await RunAsync(ViewModel.MoreAsync);

    private Task FilterAsync(string? user, bool debounce = false) => RunAsync(() => ViewModel.FilterAsync(Search.Text,
        Media.SelectedIndex switch { 1 => "movie", 2 => "series", _ => null }, user, debounce));

    private async void OnSearch(object sender, TextChangedEventArgs e) => await FilterAsync(ViewModel.UserId, debounce: true);
    private async void OnMedia(object sender, SelectionChangedEventArgs e) => await FilterAsync(ViewModel.UserId);
    private async void OnClearUser(object sender, RoutedEventArgs e) => await FilterAsync(null);

    private async void OnUser(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AdminRequestRow { UserId: { } id } })
        {
            await FilterAsync(id);
        }
    }

    private async void OnApprove(object sender, RoutedEventArgs e) => await DecideAsync(sender, AdminRequestAction.Approve);
    private async void OnRetry(object sender, RoutedEventArgs e) => await DecideAsync(sender, AdminRequestAction.Retry);
    private async void OnDecline(object sender, RoutedEventArgs e) => await DecideAsync(sender, AdminRequestAction.Decline);
    private async void OnCancel(object sender, RoutedEventArgs e) => await DecideAsync(sender, AdminRequestAction.Cancel);

    private Task DecideAsync(object sender, AdminRequestAction action) => RunAsync(async () =>
    {
        if (sender is not FrameworkElement { Tag: AdminRequestRow row } || !ViewModel.CanAct || !ViewModel.Rows.Contains(row))
        {
            return;
        }
        string? reason = null;
        if (action is AdminRequestAction.Decline or AdminRequestAction.Cancel)
        {
            string key = action == AdminRequestAction.Decline ? "decline" : row.CanRetry ? "close" : "cancel";
            var input = new TextBox
            {
                Header = AppText.Get("web.admin.requests.reason.label"),
                PlaceholderText = AppText.Get("web.admin.requests.reason.placeholder"),
                AcceptsReturn = true, MinHeight = 86, MaxHeight = 210, TextWrapping = TextWrapping.Wrap,
            };
            var content = new StackPanel { Spacing = 16 };
            content.Children.Add(Line(AppText.Get($"web.admin.requests.reasonDialog.{key}.description", ("title", row.Title))));
            content.Children.Add(input);
            var prompt = Dialog(AppText.Get($"web.admin.requests.reasonDialog.{key}.title"), content, 512);
            prompt.PrimaryButtonText = AppText.Get($"web.admin.requests.reasonDialog.{key}.confirm");
            prompt.CloseButtonText = AppText.Get("web.admin.requests.reason.keep");
            if (await ShowDialogAsync(prompt) != ContentDialogResult.Primary || !_active)
            {
                return;
            }
            reason = input.Text;
        }
        await ViewModel.ApplyAsync(row, action, reason);
    });

    private async void OnDetails(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AdminRequestRow row })
        {
            await RunAsync(() => ShowDetailsAsync(row));
        }
    }

    private async Task ShowDetailsAsync(AdminRequestRow row)
    {
        if (!ViewModel.CanAct || !ViewModel.Rows.Contains(row))
        {
            return;
        }
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(Line(row.Subtitle));
        body.Children.Add(Line(row.State + " · " + row.Requester + "  " + row.When));
        if (row.HasProgress)
        {
            body.Children.Add(Line(row.Progress));
        }
        if (row.HasNote)
        {
            body.Children.Add(Line(row.Note));
        }
        body.Children.Add(HeadingText(AppText.Get("web.admin.requests.detail.section.servers")));
        if (row.Targets.Length == 0)
        {
            body.Children.Add(Line(row.Servers));
        }
        foreach (var target in row.Targets)
        {
            body.Children.Add(Line(target.Name + " · " + target.State));
            body.Children.Add(Line(AppText.Get("web.admin.requests.detail.column.route") + "  " + target.Route +
                "    " + AppText.Get("web.admin.requests.detail.column.quality") + "  " + target.Quality));
        }
        body.Children.Add(HeadingText(AppText.Get("web.admin.requests.detail.section.history")));
        var timeline = new StackPanel { Spacing = 10 };
        AutomationProperties.SetName(timeline, AppText.Get("web.admin.requests.history.label"));
        timeline.Children.Add(Line(AppText.Get("web.admin.requests.history.loading")));
        body.Children.Add(timeline);
        var dialog = Dialog(row.Title, body, 650);
        var shown = ShowDialogAsync(dialog);
        await Task.WhenAll(shown, FillHistoryAsync(dialog, timeline, row));
    }

    private async Task FillHistoryAsync(ContentDialog dialog, StackPanel timeline, AdminRequestRow row)
    {
        var history = await ViewModel.EventsAsync(row);
        if (!_active || !ReferenceEquals(_dialog, dialog))
        {
            return;
        }
        timeline.Children.Clear();
        if (history is null || history.Count == 0)
        {
            timeline.Children.Add(Line(AppText.Get(history is null ? "web.admin.requests.history.loadFailed" : "web.admin.requests.history.empty")));
            return;
        }
        foreach (var entry in history)
        {
            timeline.Children.Add(Line(entry.Title + " · " + entry.When));
            if (!string.IsNullOrWhiteSpace(entry.Message))
            {
                timeline.Children.Add(Line(entry.Message));
            }
        }
    }

    private static TextBlock Line(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, FontSize = 13 };

    private static TextBlock HeadingText(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        Margin = new Thickness(0, 8, 0, 0),
    };

    private ContentDialog Dialog(string title, FrameworkElement content, double width)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = title,
            Content = new ScrollViewer { Content = content, MaxHeight = Math.Max(150, XamlRoot.Size.Height - 240) },
            CloseButtonText = AppText.Get("web.admin.requests.detail.close"), DefaultButton = ContentDialogButton.Close,
        };
        AdminDialogs.Dress(dialog, width);
        return dialog;
    }

    private async Task<ContentDialogResult> ShowDialogAsync(ContentDialog dialog)
    {
        _dialog = dialog;
        try
        {
            return await dialog.ShowLocalizedAsync();
        }
        finally
        {
            _dialog = null;
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (!_active || _dialog is not null)
        {
            return;
        }
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogger<AdminRequestsView>>().LogError(
                "The request queue could not be updated ({Failure})", ex.GetType().Name);
        }
    }
}
