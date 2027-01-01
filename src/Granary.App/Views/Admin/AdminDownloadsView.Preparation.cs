using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using static Granary.Core.ViewModels.Admin.DownloadPreparationText;
using static Granary.Core.ViewModels.Admin.DownloadStorageText;

namespace Granary.App.Views.Admin;

public sealed partial class AdminDownloadsView
{
    private readonly Dictionary<string, (IconLine Line, TextBlock Label, ProgressBar Bar)> _bars = new(StringComparer.Ordinal);

    private void DrawPreparation()
    {
        if (!ViewModel.QueueKnown)
        {
            ContentRows.Children.Add(Card(AdminIcon.Empty("AlertTriangle", Label(T("preparation.unavailable"), muted: true))));
            return;
        }
        var list = ViewModel.Jobs;
        var counts = list.Counts;
        (string Key, int Count, Brush Brush)[] states =
        [
            ("running", counts.Running, Blue), ("queued", counts.Queued, Green), ("retrying", counts.Retrying, Amber),
            ("paused", counts.Paused, Color(147, 148, 158)), ("failed", counts.FailedRecent, Paint("SiloDestructiveBrush")),
        ];
        long total = states.Sum(s => (long)s.Count);
        if (total > 0)
        {
            var body = new StackPanel { Spacing = 10 };
            body.Children.Add(Label(T("preparation.stateHeading"), 12, true, true));
            var chart = new Grid { Height = 6, ColumnSpacing = 2, CornerRadius = new CornerRadius(3) };
            AutomationProperties.SetName(chart, T("preparation.stateBarLabel"));
            body.Children.Add(chart);
            var filters = new WrapPanel();
            foreach (var state in states)
            {
                if (state.Count > 0)
                {
                    var part = new Border { Background = state.Brush };
                    Grid.SetColumn(part, chart.ColumnDefinitions.Count);
                    chart.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(state.Count, GridUnitType.Star) });
                    chart.Children.Add(part);
                }
                string name = T("preparation.state." + state.Key) + "  " + AdminText.Count(state.Count);
                var chip = Action("● " + name, () => FilterAsync(Query with { Kind = Query.Kind == state.Key ? null : state.Key }),
                    style: Query.Kind == state.Key ? "AdminSmallOutlineButtonStyle" : "AdminGhostButtonStyle");
                chip.Foreground = state.Brush;
                filters.Children.Add(chip);
            }
            body.Children.Add(filters);
            var workers = list.Items.Where(j => j.Worker is not null).GroupBy(Worker).ToArray();
            if (workers.Length > 0 || Query.Location is not null)
            {
                var byWorker = new WrapPanel();
                byWorker.Children.Add(Label(T("preparation.byWorker"), 12, true, true));
                foreach (var worker in workers)
                {
                    byWorker.Children.Add(Action(worker.Key + "   " + AdminText.Count(worker.Count()),
                        () => FilterAsync(Query with { Location = Query.Location == worker.Key ? null : worker.Key }),
                        style: Query.Location == worker.Key ? "AdminSmallPrimaryButtonStyle" : "AdminSmallOutlineButtonStyle"));
                }
                body.Children.Add(byWorker);
            }
            Summary.Children.Add(Card(body));
        }
        if (Query.Location is not null || Query.Kind is not null || !string.IsNullOrEmpty(Query.Search))
        {
            Summary.Children.Add(Action(T("preparation.filter.clearAll"), () =>
            {
                _builtTab = null;
                return OpenAsync(new("preparation"));
            }, icon: "Close", iconSize: 12));
        }
        var jobs = ViewModel.VisibleJobs;
        if (total > list.Items.Count || jobs.Count != list.Items.Count)
        {
            Summary.Children.Add(Label(T(total > list.Items.Count ? "preparation.listingFirst" : "preparation.showing",
                ("total", total), ("total_text", AdminText.Count(total)), ("shown", AdminText.Count(jobs.Count))), 12, true));
        }
        if (jobs.Count == 0)
        {
            bool none = list.Items.Count == 0;
            ContentRows.Children.Add(Card(AdminIcon.Empty(none ? "HardDriveDownload" : "Filter",
                Label(T(none ? "preparation.empty" : "preparation.noMatches"), muted: true))));
            return;
        }
        string Head(string field) => T("preparation.column." + field);
        var table = Table(("", -26), (Head("title"), 1.6), (Head("output"), 1.15), (Head("worker"), 1),
            (Head("progress"), 1.6), (Head("requestedBy"), 1.1), ("", -125));
        foreach (var job in jobs)
        {
            string title = Title(job);
            string subtitle = job.SeasonNumber is int season && job.EpisodeNumber is int episode
                ? T("preparation.subtitle.episode", ("code", T("preparation.episodeCode",
                    ("episode", episode), ("season", season))), ("series", job.SeriesName ?? job.MediaTitle))
                : T("preparation.subtitle.movie");
            var progress = new StackPanel { Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            var label = Label("", 12);
            var bar = new ProgressBar { Height = 6, Minimum = 0, Maximum = 100 };
            AutomationProperties.SetName(bar, T("preparation.progress.label", ("title", title)));
            var state = AdminIcon.Line("", label, 12);
            state.IconTop = 2;
            progress.Children.Add(state);
            progress.Children.Add(bar);
            _bars[job.Id] = (state, label, bar);
            var actions = new WrapPanel { HorizontalSpacing = 2, VerticalSpacing = 2 };
            void Add(string text, string key, Func<Task> execute, string? hint = null, string? icon = null)
            {
                var action = Action(text, execute, style: "AdminGhostButtonStyle", icon: icon);
                AutomationProperties.SetName(action, T($"preparation.row.{key}Label", ("title", title)));
                if (hint is not null)
                {
                    ToolTipService.SetToolTip(action, T($"preparation.row.{hint}Title"));
                }
                Register(job.Id, key, action);
                actions.Children.Add(action);
            }
            Add(T("preparation.row.details"), "details", () => DetailsAsync(job));
            if (Can("pause", job))
            {
                Add("", "pause", () => ViewModel.ActionAsync("pause", [Current(job)]), job.IsRunning ? "pauseRunning" : "pauseWaiting", "PauseLine");
            }
            if (Can("resume", job))
            {
                Add("", "resume", () => ViewModel.ActionAsync("resume", [Current(job)]), "resume", "PlayLine");
            }
            bool failed = job.State == "failed";
            Add("", failed ? "remove" : "cancel", () => CancelAsync([Current(job)]), failed ? "remove" : "cancel", "Close");
            var first = job.Requesters.FirstOrDefault();
            string requester = first is null ? T("preparation.requesters.none") : Device(first);
            if (job.Requesters.Count > 1)
            {
                int extra = job.Requesters.Count - 1;
                requester = T("preparation.requesters.deviceMore", ("device", requester), ("count", extra), ("count_text", AppText.Number(extra)));
            }
            var select = Check(job.Id, T("preparation.row.select", ("title", title)), true);
            Register(job.Id, "select", select);
            Row(table, select, Lines(title, subtitle),
                Label(Output(job), 12), Label(Worker(job)), progress, Lines(requester, first?.Username), actions);
        }
        UpdateBars();
    }

    private void Register(string id, string action, Control control)
    {
        var key = new JobFocus(id, action);
        control.Tag = key;
        _jobControls[key] = control;
    }

    // The activity channel can replace a job's reading without replacing the row's controls.
    private AdminDownloadPreparation Current(AdminDownloadPreparation job) =>
        ViewModel.Resolve(job) ?? job;

    private void UpdateBars()
    {
        foreach (var job in ViewModel.Jobs.Items)
        {
            if (!_bars.TryGetValue(job.Id, out var controls))
            {
                continue;
            }
            controls.Line.Shape = AdminIcons.Preparation(job.State);
            controls.Line.IconBrush = Paint(job.State switch
            {
                "retrying" => "SiloWarningBrush", "failed" => "SiloDestructiveBrush", _ => "SiloMutedBrush",
            });
            double? percent = DownloadPreparationText.Percent(job);
            controls.Bar.Visibility = Show(job.IsRunning && percent.HasValue);
            controls.Bar.Value = percent ?? 0;
            string? speed = job.Progress is { Speed: > 0 } p ? NumberText.Decimal(p.Speed, 2, 0) + "×" : null;
            controls.Label.Text = job.State switch
            {
                "running" when percent.HasValue => Dot(T("preparation.progress.percent", ("percent", NumberText.Decimal(percent.Value, 1, 0))),
                    speed, Remaining(job)),
                "running" => T(job.ProgressUnavailable ? "preparation.progress.noReports" : "preparation.progress.waitingFirstReport"),
                "queued" when job.QueuePosition == 1 => T("preparation.progress.queuedNext"),
                "queued" when job.QueuePosition > 1 => T("preparation.progress.queuedPosition", ("position", job.QueuePosition)),
                "queued" => T("preparation.progress.queuedWaiting"),
                "paused" => T("preparation.progress.paused"),
                "retrying" => Dot(T("preparation.progress.waitingToRetry"), Date(job.NextRetryAt)),
                "failed" => Dot(T("preparation.progress.failed"), job.Error),
                _ => job.State,
            };
        }
    }

    private static string? Remaining(AdminDownloadPreparation job)
    {
        if (job.Progress is not { DurationSeconds: > 0, Speed: > 0 } p)
        {
            return null;
        }
        double seconds = (p.DurationSeconds - p.EncodedSeconds) / p.Speed;
        if (seconds is < 0 or > int.MaxValue)
        {
            return null;
        }
        if (seconds < 60)
        {
            return T("preparation.remaining.underOneMinute");
        }
        int minutes = (int)Math.Round(seconds / 60);
        if (minutes < 60)
        {
            return T("preparation.remaining.minutes", ("minutes", minutes));
        }
        int hours = minutes / 60;
        return minutes % 60 == 0 ? T("preparation.remaining.hours", ("hours", hours), ("hours_text", AppText.Number(hours)))
            : T("preparation.remaining.hoursMinutes", ("hours", hours), ("hours_text", AppText.Number(hours)), ("minutes", minutes % 60));
    }

    private static string Output(AdminDownloadPreparation job)
    {
        var output = job.Output;
        if (job.Format == "remux")
        {
            return T("preparation.output.remux", ("container", output?.Container?.ToUpperInvariant() ?? ""));
        }
        return Dot(output?.VideoCodec == "copy" ? T("preparation.output.videoCopied") : Dot(output?.Resolution, output?.VideoCodec?.ToUpperInvariant()),
            output?.BitrateKbps is > 0 ? T("preparation.bitrate", ("value", NumberText.Decimal(output.BitrateKbps.Value / 1000d, 1, 0))) : null,
            string.IsNullOrEmpty(output?.ToneMapMode) ? null : T("preparation.output.hdrToSdr"));
    }

    private static string Device(PreparationRequester row) => string.IsNullOrWhiteSpace(row.DeviceName)
        ? T(string.IsNullOrEmpty(row.DeviceId) ? "preparation.requester.webDownload" : "preparation.requester.unnamedDevice")
        : row.DeviceName;

    private void AddJobActions()
    {
        var rows = ViewModel.SelectedJobs;
        Tools.Children.Add(Label(Count("preparation.selection.count", rows.Count)));
        foreach (string kind in new[] { "pause", "resume", "cancel" })
        {
            int n = rows.Count(j => Can(kind, j));
            if (n == 0)
            {
                continue;
            }
            Tools.Children.Add(Action(Count($"preparation.selection.{kind}Count", n),
                () => kind == "cancel" ? CancelAsync(ViewModel.SelectedJobs) : ViewModel.ActionAsync(kind, ViewModel.SelectedJobs),
                style: kind == "cancel" ? "AdminDestructiveButtonStyle" : "AdminSmallOutlineButtonStyle",
                icon: kind switch { "pause" => "PauseLine", "resume" => "PlayLine", _ => "Close" }));
        }
        Tools.Children.Add(Action(T("preparation.selection.clear"), () => ChooseAsync(false), style: "AdminGhostButtonStyle"));
    }

    private async Task CancelAsync(IReadOnlyList<AdminDownloadPreparation> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }
        int waiting = rows.Sum(j => j.Requesters.Count(r => r.Status == "preparing"));
        bool failed = rows[0].State == "failed";
        string prompt = rows.Count > 1 ? Count("preparation.cancelPrompt.titleMany", rows.Count) :
            T(failed ? "preparation.cancelPrompt.removeFailedTitle" : "preparation.cancelPrompt.cancelOneTitle", ("name", Title(rows[0])));
        string confirm = rows.Count > 1 ? Count("preparation.cancelPrompt.confirmMany", rows.Count)
            : T(failed ? "preparation.cancelPrompt.removeConfirm" : "preparation.cancelPrompt.cancelOneConfirm");
        string message = Dot(rows.Any(j => j.IsRunning) ? T("preparation.cancelPrompt.encodingLost") : null,
            waiting > 0 ? Count("preparation.cancelPrompt.waitingFail", waiting) : T("preparation.cancelPrompt.noneWaiting", ("count", rows.Count)));
        if (await ConfirmAsync(prompt, Label(message), confirm))
        {
            await ViewModel.ActionAsync("cancel", rows);
        }
    }

    private async Task DetailsAsync(AdminDownloadPreparation row)
    {
        var job = Current(row);
        bool logs = !string.IsNullOrWhiteSpace(job.LogSessionId);
        if (logs)
        {
            await ViewModel.LogsAsync(job);
        }
        if (!ViewModel.Ready || ViewModel.Resolve(job) is not { } current || current.LogSessionId != job.LogSessionId)
        {
            return;
        }
        job = current;
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Lines(Title(job), Dot(T("preparation.details.job"), job.Id, Worker(job))));
        var source = job.Source;
        string tracks = string.Join(", ", (source?.AudioTracks ?? []).Where(r => r is not null).Select(r => Dot(r.Codec, r.Language)));
        panel.Children.Add(Lines(T("preparation.details.source"), Dot(source?.Resolution, source?.VideoCodec, source?.Container,
            tracks, source?.FileSize > 0 ? Size(source.FileSize) : null)));
        panel.Children.Add(Lines(T("preparation.details.output"), Dot(Output(job), job.Output?.AudioCodec, job.Output?.ToneMapMode)));
        panel.Children.Add(Lines(T("preparation.details.status"), Dot(_bars.GetValueOrDefault(job.Id).Label?.Text,
            job.StartedAt is { } stamp ? Date(stamp) : null, job.Error)));
        if (job.Progress is { } p)
        {
            panel.Children.Add(Lines(T("preparation.details.encoded"), T("preparation.details.encodedOf",
                ("duration", Clock(p.DurationSeconds)), ("encoded", Clock(p.EncodedSeconds)))));
        }
        panel.Children.Add(Label(T("preparation.details.requestedBy"), bold: true));
        if (job.Requesters.Count == 0)
        {
            panel.Children.Add(Label(T("preparation.details.noWaiting"), muted: true));
        }
        foreach (var request in job.Requesters)
        {
            panel.Children.Add(Label(Dot(request.Username ?? T("preparation.requester.userFallback", ("id", request.UserId)),
                request.ProfileName, Device(request), Status(request.Status))));
        }
        if (logs)
        {
            panel.Children.Add(AdminIcon.Line("Terminal", Label("FFmpeg", bold: true)));
            var terminal = Label(ViewModel.LogLines.Count == 0 ? T("preparation.ffmpeg.empty") : string.Join("\n", ViewModel.LogLines), 12);
            terminal.IsTextSelectionEnabled = true;
            terminal.FontFamily = new FontFamily("Consolas");
            panel.Children.Add(Card(terminal));
        }
        if (await ConfirmAsync(T(logs ? "preparation.details.headingWithFfmpeg" : "preparation.details.heading"),
            panel, logs ? T("preparation.details.viewLogs") : "") && logs && ViewModel.Server is { } server)
        {
            try
            {
                var link = new UriBuilder(server) { UserName = "", Password = "", Fragment = "" };
                link.Path = link.Path.TrimEnd('/') + "/admin/logs";
                link.Query = "playback_session_id=" + Uri.EscapeDataString(job.LogSessionId!) + "&component=ffmpeg";
                await Windows.System.Launcher.LaunchUriAsync(link.Uri);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Cannot open the log view: {ex.GetType().Name}");
            }
        }

        static string Clock(double seconds)
        {
            var span = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, int.MaxValue));
            return NumberText.Digits(FormattableString.Invariant($"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}"));
        }
    }
}
