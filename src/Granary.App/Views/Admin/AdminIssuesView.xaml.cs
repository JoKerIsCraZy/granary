using System.ComponentModel;
using Granary.App.Controls;
using Granary.Core.Api.Issues;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace Granary.App.Views.Admin;

/// <summary>The acting administrator's queue. The page drops this view and all report text on leaving the tab.</summary>
public sealed partial class AdminIssuesView : UserControl
{
    private readonly IssueQueuePanel _queue;
    private ContentDialog? _statusDialog;

    public AdminIssuesView(AdminIssuesViewModel viewModel, Action scrollToTop)
    {
        ViewModel = viewModel;
        InitializeComponent();
        _queue = new IssueQueuePanel(ViewModel, scrollToTop, (DataTemplate)Resources["AdminIssueTemplate"]);
        QueueHost.Content = _queue;
        ViewModel.PropertyChanged += OnPageChanged;

        foreach (var run in AppText.Runs("web.admin.issues.queue.disabled"))
        {
            if (run.Tags.Contains("link"))
            {
                var link = new Hyperlink();
                link.Inlines.Add(new Run { Text = run.Text });
                link.Click += (_, _) => OpenSettings();
                PadControls.PressesWith(link, OpenSettings);
                ReportingOff.Inlines.Add(link);
            }
            else
            {
                ReportingOff.Inlines.Add(new Run { Text = run.Text });
            }
        }
    }

    public AdminIssuesViewModel ViewModel { get; }

    public void Release()
    {
        ViewModel.LeaveQueue();
        ViewModel.PropertyChanged -= OnPageChanged;
        _queue.Release();
        Bindings.StopTracking();
    }

    private void OpenSettings() => AdminWebLinks.Open(ViewModel.SettingsServer, "admin/settings/issues");

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.HasDetail) && !ViewModel.HasDetail)
        {
            _statusDialog?.Hide();
        }
    }

    private void OnReplyClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string reportId } && ViewModel.ChooseReporter(reportId))
        {
            ReplyText.Focus(FocusState.Programmatic);
            ReplyText.StartBringIntoView();
        }
    }

    private async void OnStatusClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string status } || !ViewModel.IsIdle || _statusDialog is not null)
        {
            return;
        }
        try
        {
            if (status == "open")
            {
                await ViewModel.ChangeStatusAsync(status, null);
                return;
            }

            // As the web's StatusNoteDialog, act on the issue as it was when the administrator opened the prompt.
            var thread = ViewModel.Thread;
            bool resolve = status == "resolved";
            var note = new TextBox
            {
                Header = AppText.Get("web.admin.issues.statusDialog.noteLabel"),
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 100,
                MaxHeight = 210,
            };
            var warning = new TextBlock
            {
                Text = ViewModel.TooLongText,
                TextWrapping = TextWrapping.Wrap,
                Style = (Style)Resources["AdminErrorTextStyle"],
                Visibility = Visibility.Collapsed,
            };
            var dialog = _statusDialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = AppText.Get(resolve ? "web.admin.issues.statusDialog.resolveTitle" : "web.admin.issues.statusDialog.dismissTitle"),
                PrimaryButtonText = AppText.Get(resolve ? "web.admin.issues.sheet.resolve" : "web.admin.issues.sheet.dismiss"),
                CloseButtonText = AppText.Get("common.cancel"),
                DefaultButton = ContentDialogButton.Close,
                Content = new StackPanel
                {
                    Spacing = 12,
                    Children =
                    {
                        new TextBlock { Text = AppText.Get("web.admin.issues.statusDialog.description"), TextWrapping = TextWrapping.Wrap },
                        note,
                        warning,
                    },
                },
            };
            AdminDialogs.Dress(dialog, AdminDialogs.Default);
            note.TextChanged += (_, _) =>
            {
                bool tooLong = note.Text.Length > IssueReportCreate.DescriptionMax;
                warning.Visibility = tooLong ? Visibility.Visible : Visibility.Collapsed;
                dialog.IsPrimaryButtonEnabled = !tooLong;
            };
            if (await dialog.ShowLocalizedAsync() == ContentDialogResult.Primary && ReferenceEquals(thread, ViewModel.Thread))
            {
                await ViewModel.ChangeStatusAsync(status, note.Text);
            }
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogger<AdminIssuesView>>().LogError("The issue status could not be changed: {Failure}", ex.GetType().Name);
        }
        finally
        {
            _statusDialog = null;
        }
    }
}
