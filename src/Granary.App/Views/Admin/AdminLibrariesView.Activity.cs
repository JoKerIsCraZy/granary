using System.Globalization;
using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

public sealed partial class AdminLibrariesView
{
    private string? _activityFilter;
    private bool _allQueued;

    private static string ScanId(AdminScanRun scan) => scan.LibraryId.ToString(CultureInfo.InvariantCulture);

    private string LibraryName(string? id) => ViewModel.Libraries.FirstOrDefault(l => l.Id == id)?.Name
        ?? (id is null ? T("activeWork.metadata") : T("scanQueue.libraryFallback", ("id", id)));

    private void DrawActive()
    {
        var active = Strip(8);
        foreach (var group in ViewModel.Scans.GroupBy(ScanId).Take(3))
        {
            string id = group.Key;
            int running = group.Count(s => s.IsRunning);
            int waiting = group.Count() - running;
            active.Children.Add(Action(Join(LibraryName(id), running > 0 ? Count("scans.running", running) : null,
                waiting > 0 ? Count("scans.queued", waiting) : null), () => OpenTabAsync("activity", id), style: "AdminGhostButtonStyle"));
        }
        foreach (var job in ViewModel.Jobs.Where(AdminLibrariesViewModel.Running).Take(Math.Max(0, 3 - active.Children.Count)))
        {
            active.Children.Add(Action(Join(LibraryName(job.Owner), T(job.State == "running"
                ? "activity.refreshingMetadata" : "activeWork.refreshQueued")), () => OpenTabAsync("activity", job.Owner),
                style: "AdminGhostButtonStyle"));
        }
        var queue = AdminIcon.Put(Action("", () => OpenTabAsync("activity")), "ArrowRight", T("activity.viewQueue"), 12, 4, trailing: true);
        Rows.Children.Add(Card(Columns((1, active), (0, queue)), 12));
    }

    private void DrawActivity()
    {
        var ids = ViewModel.Scans.Select(ScanId).Concat(ViewModel.Jobs.Where(AdminLibrariesViewModel.Running)
            .Select(j => j.Owner).OfType<string>()).Distinct().ToArray();
        if (ids.Length > 1 || _activityFilter is not null)
        {
            var strip = Strip();
            void Filter(string? id, string label) => strip.Children.Add(Action(label, () =>
            {
                _activityFilter = id;
                Draw();
                return Task.CompletedTask;
            }, style: _activityFilter == id ? "AdminSmallPrimaryButtonStyle" : "AdminGhostButtonStyle"));
            Filter(null, T("activity.filterAll", ("count", ViewModel.ActiveCount)));
            foreach (var id in ids)
            {
                Filter(id, LibraryName(id));
            }
            Rows.Children.Add(strip);
        }

        bool VisibleId(string? id) => _activityFilter is null || _activityFilter == id;
        var scans = ViewModel.Scans.Where(s => VisibleId(ScanId(s))).ToArray();
        var jobs = ViewModel.Jobs.Where(j => VisibleId(j.Owner) && AdminLibrariesViewModel.Running(j)).ToArray();
        if (ViewModel.ScansComplete && scans.Length == 0 && jobs.Length == 0)
        {
            var muted = Paint("SiloMutedBrush");
            Rows.Children.Add(Card(Columns((0, IconBox("CheckCircle", muted, Color(35, 35, 40), 40, 20)),
                (1, Lines(T("activity.emptyTitle"), T("activity.emptyDescription")))), 26));
        }
        foreach (var group in scans.GroupBy(ScanId))
        {
            var library = ViewModel.Libraries.FirstOrDefault(row => row.Id == group.Key);
            var header = Columns((0, TypeBox(library)), (1, Lines(LibraryName(group.Key), Join(Count("scans.running",
                group.Count(s => s.IsRunning)), Count("scans.queued", group.Count(s => !s.IsRunning))))));
            var card = new StackPanel { Spacing = 12 };
            card.Children.Add(library is null ? header : Pair(header, Named(Action(T("list.stopAction"),
                () => ScanAsync(library, true), icon: "SquareFilled", iconSize: 10), T("activeWork.cancelScans"))));
            foreach (var scan in group.Where(s => s.IsRunning))
            {
                double? percent = AdminLibrariesViewModel.Percent(scan);
                string? number = percent.HasValue ? NumberText.Decimal(percent.Value, 0) + "%" : null;
                string? files = scan.Result is { TotalFiles: > 0 } r
                    ? AdminText.Count(r.FilesProcessed) + " / " + AdminText.Count(r.TotalFiles) : null;
                card.Children.Add(Lines(ScanPath(scan), Join(scan.Result?.Message, files, number)));
                card.Children.Add(Bar(percent, ScanPath(scan)));
            }
            var queued = group.Where(s => !s.IsRunning).ToArray();
            if (queued.Length > 0)
            {
                card.Children.Add(Label(T("scanQueue.title"), 12, true, true));
                foreach (var scan in queued.Take(_allQueued ? queued.Length : 3))
                {
                    card.Children.Add(Lines(ScanPath(scan), T("scanQueue.waiting")));
                }
                if (queued.Length > 3)
                {
                    card.Children.Add(AdminIcon.Put(Action("", () => { _allQueued = !_allQueued; Draw(); return Task.CompletedTask; },
                        style: "AdminGhostButtonStyle"), _allQueued ? "ChevronUp" : "ChevronDown",
                        _allQueued ? T("scanQueue.showLess") : Count("scanQueue.more", queued.Length - 3), 12, 4, trailing: true));
                }
            }
            Rows.Children.Add(Card(card));
        }
        if (jobs.Length > 0)
        {
            Rows.Children.Add(Label(T("activity.refreshSectionTitle"), 15, bold: true));
            foreach (var job in jobs)
            {
                Rows.Children.Add(Card(JobRow(job)));
            }
        }
        if (!ViewModel.JobsAvailable && ViewModel.Jobs.Count == 0)
        {
            return;
        }
        var history = new StackPanel();
        history.Children.Add(Line(Lines(AppText.Get("web.admin.common.jobHistory.title"),
            AppText.Get("web.admin.common.jobHistory.subtitle")), top: false));
        var finished = ViewModel.Jobs.Where(j => !AdminLibrariesViewModel.Running(j) && VisibleId(j.Owner)).ToArray();
        foreach (var job in finished)
        {
            history.Children.Add(Line(JobRow(job)));
        }
        if (finished.Length == 0)
        {
            history.Children.Add(Line(Label(AppText.Get("web.admin.common.jobHistory.empty"), muted: true)));
        }
        if (ViewModel.MoreJobs)
        {
            history.Children.Add(Line(Action(T("page.loadOlderRefreshJobs"), ViewModel.MoreJobsAsync)));
        }
        Rows.Children.Add(Card(history, 0));
    }

    private static string ScanPath(AdminScanRun scan) => string.IsNullOrWhiteSpace(scan.Path)
        ? AppText.Get("web.admin.common.scans.entireLibrary") : scan.Path;

    private FrameworkElement JobRow(LibraryJob job)
    {
        bool running = AdminLibrariesViewModel.Running(job);
        string state = job.State switch
        {
            "succeeded" or "completed" => AppText.Get("web.admin.common.taskStatus.completed"),
            "failed" => AppText.Get("web.admin.common.taskStatus.failed"),
            "queued" => AppText.Get("web.admin.common.taskStatus.queued"),
            "running" => AppText.Get("web.admin.common.taskStatus.running"),
            _ => job.State ?? "—",
        };
        var header = Lines(job.LibraryName ?? LibraryName(job.Owner), Join(state, Date(job.FinishedAt ?? job.StartedAt ?? job.CreatedAt),
            job.Failure?.Title, job.Failure?.Detail));
        if (job.Progress is { Total: > 0 } progress)
        {
            string count = AdminText.Count(progress.Current) + " / " + AdminText.Count(progress.Total);
            header.Children.Add(Label(count, 12, true));
            if (running)
            {
                header.Children.Add(Bar(progress.Current * 100d / progress.Total, count));
            }
        }
        if (!running && job.RefreshResult is { } result)
        {
            header.Children.Add(Label(Join(AppText.Get("web.admin.common.taskStatus.completed") + " " + AdminText.Count(result.Refreshed),
                AppText.Get("web.admin.common.taskStatus.failed") + " " + AdminText.Count(result.Failed)), 12, true));
        }
        return running && job.Cancelable ? Pair(header, Named(Action(T("list.stopAction"), () => ViewModel.CancelAsync(job)),
            T("activeWork.cancelRefresh"))) : header;
    }
}
