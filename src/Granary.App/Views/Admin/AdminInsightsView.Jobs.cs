using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views.Admin;

// SubtitleJobs.tsx. The queue pages independently of recent jobs and the selected history period.
public sealed partial class AdminInsightsView
{
    private int _recentRead;
    private int _queueRead;
    private bool _changingJobs;

    private async Task ShowJobsAsync(int version, bool more = false, bool back = false)
    {
        int read = ++_queueRead;
        JobsError.Visibility = Visibility.Collapsed;
        _changingJobs = true;
        PreviousJobs.IsEnabled = MoreJobs.IsEnabled = false;
        try
        {
            var jobs = await _model.JobsAsync(more, back);
            if (version != _version || read != _queueRead)
            {
                return;
            }
            if (jobs is null)
            {
                HideJobs();
                return;
            }
            Jobs.Visibility = Visibility.Visible;
            Jobs.Header = AdminIcon.Line("Captions", new TextBlock { Text = jobs.Title }, 16, Brush("Muted"), 10);
            AutomationProperties.SetName(Jobs, jobs.Title);
            JobRows.Children.Clear();
            JobRows.Children.Add(JobList(jobs, false));
            PreviousJobs.Visibility = Show(_model.HasPreviousJobs);
            MoreJobs.Visibility = Show(_model.HasMoreJobs);
            if (!more && !back && Jobs.IsExpanded)
            {
                await ShowRecentAsync();
            }
        }
        catch (Exception)
        {
            if (version == _version && read == _queueRead)
            {
                if (!more && !back || !_model.HasMoreJobs && !_model.HasPreviousJobs)
                {
                    HideJobs();
                }
                JobError("loadError");
            }
        }
        finally
        {
            if (read == _queueRead)
            {
                _changingJobs = false;
                PreviousJobs.IsEnabled = _model.HasPreviousJobs;
                MoreJobs.IsEnabled = _model.HasMoreJobs;
                JobRows.IsHitTestVisible = true;
            }
        }
    }

    private void HideJobs()
    {
        _recentRead++;
        JobRows.Children.Clear();
        Jobs.IsExpanded = false;
        RecentJobs.Content = Jobs.Header = null;
        Jobs.Visibility = Visibility.Collapsed;
    }

    private FrameworkElement JobList(InsightSection section, bool recent)
    {
        var list = new StackPanel { Spacing = 8 };
        if (section.Rows.Length == 0)
        {
            list.Children.Add(Label(section.Empty));
            return list;
        }
        if (recent)
        {
            list.Children.Add(Label(section.Title, 12, "SemiBold", "Foreground"));
            if (section.Hint is not null)
            {
                list.Children.Add(Label(section.Hint));
            }
        }
        foreach (var row in section.Rows)
        {
            var line = new Grid
            {
                ColumnSpacing = 12, Padding = new Thickness(0, 10, 0, 4),
                BorderBrush = Brush("Border"), BorderThickness = new Thickness(0, 1, 0, 0),
            };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var info = new StackPanel { Spacing = 4 };
            info.Children.Add(Label(row.Label, 14, "Medium", "Foreground"));
            info.Children.Add(Label(row.Detail));
            line.Children.Add(info);
            if (row.Amount is { } progress)
            {
                var stage = new Grid { ColumnSpacing = 8, MaxWidth = 512, HorizontalAlignment = HorizontalAlignment.Stretch };
                stage.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                stage.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                stage.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                stage.Children.Add(Label(row.Cells[0]));
                var bar = new ProgressBar { Value = 100 * progress, Maximum = 100, VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(bar, row.Label);
                Grid.SetColumn(bar, 1);
                stage.Children.Add(bar);
                var amount = Label(row.Cells[1]);
                Grid.SetColumn(amount, 2);
                stage.Children.Add(amount);
                info.Children.Add(stage);
            }
            else
            {
                var status = Badge(row.Cells[0]);
                Grid.SetColumn(status, 1);
                line.Children.Add(status);
            }
            if (row.JobId is { } id)
            {
                var stop = new Button
                {
                    Content = AppText.Get("common.cancel"), Tag = id, Style = (Style)Resources["SiloSettingsGhostButtonStyle"],
                };
                AutomationProperties.SetName(stop, AppText.Get("web.admin.subtitleJobs.cancel", ("title", row.Label)));
                stop.Click += OnCancelJob;
                Grid.SetColumn(stop, 1);
                line.Children.Add(stop);
            }
            list.Children.Add(line);
        }
        return list;
    }

    private void JobError(string key)
    {
        JobsError.Text = AppText.Get($"web.admin.subtitleJobs.{key}");
        JobsError.Visibility = Visibility.Visible;
    }

    private async void OnCancelJob(object sender, RoutedEventArgs e)
    {
        if (!_active || _tab != InsightTab.Activity || _changingJobs || sender is not Button { Tag: string id } stop)
        {
            return;
        }
        int version = _version;
        int read = _queueRead;
        _changingJobs = true;
        stop.IsEnabled = false;
        try
        {
            bool ok = await _model.CancelJobAsync(id);
            if (read == _queueRead && version == _version)
            {
                if (ok)
                {
                    await ShowJobsAsync(version);
                }
                else
                {
                    JobError("cancelError");
                }
            }
        }
        catch (Exception)
        {
            if (read == _queueRead && version == _version)
            {
                JobError("cancelError");
            }
        }
        finally
        {
            if (read == _queueRead)
            {
                _changingJobs = false;
                stop.IsEnabled = true;
            }
        }
    }

    private async void OnMoreJobs(object sender, RoutedEventArgs e)
    {
        if (_active && _tab == InsightTab.Activity && !_changingJobs)
        {
            await ShowJobsAsync(_version, ReferenceEquals(sender, MoreJobs), ReferenceEquals(sender, PreviousJobs));
        }
    }
}
