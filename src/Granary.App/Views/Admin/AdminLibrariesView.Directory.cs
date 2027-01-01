using Windows.ApplicationModel.DataTransfer;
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
    private ManagedLibrary? _drag;
    private readonly HashSet<string> _paths = new(StringComparer.Ordinal);

    private void DrawLibraries()
    {
        if (ViewModel.Libraries.Count == 0)
        {
            if (ViewModel.DirectoryLoaded && !ViewModel.IsError)
            {
                Rows.Children.Add(Card(Label(T("list.empty"), muted: true)));
            }
            return;
        }
        if (ViewModel.ActiveCount > 0)
        {
            DrawActive();
        }
        var table = new StackPanel { Spacing = _wide ? 0 : 12 };
        if (_wide)
        {
            TextBlock HeadingFor(string column) => Label(T($"column.{column}"), 12, true, true);
            var actions = HeadingFor("actions");
            actions.HorizontalAlignment = HorizontalAlignment.Right;
            table.Children.Add(Line(LibraryColumns(HeadingFor("library"), HeadingFor("status"),
                HeadingFor("lastScanned"), actions), top: false));
        }
        for (int i = 0; i < ViewModel.Libraries.Count; i++)
        {
            var library = ViewModel.Libraries[i];
            var row = LibraryRow(library, i);
            table.Children.Add(_wide ? Line(row) : Card(row));
        }
        Rows.Children.Add(_wide ? Card(table, 0) : table);
    }

    private static Grid LibraryColumns(FrameworkElement title, FrameworkElement status, FrameworkElement date, FrameworkElement actions)
        => Columns((1.5, title), (1, status), (-128, date), (-214, actions));

    private FrameworkElement LibraryRow(ManagedLibrary row, int index)
    {
        var grip = Named(Action("", () => Task.CompletedTask, style: "AdminGhostButtonStyle", icon: "GripVertical", iconSize: 16), T("list.dragToReorder"));
        Remember(grip, row, "move");
        grip.CanDrag = true;
        grip.Padding = new Thickness(3, 6, 3, 6);
        grip.DragStarting += (_, args) =>
        {
            if (!ViewModel.Ready || _dialog is not null)
            {
                args.Cancel = true;
                return;
            }
            _drag = row;
            args.Data.RequestedOperation = DataPackageOperation.Move;
            args.Data.SetData("Granary.LibraryOrder", index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        };
        grip.DropCompleted += (_, _) => _drag = null;
        var icon = AdminIcon.Draw(AdminIcons.LibraryType(row.Type), 16, Paint("SiloMutedBrush"));
        var type = Named(Card(icon, 7), LibraryDraft.TypeLabel(row.Type));
        type.VerticalAlignment = VerticalAlignment.Center;
        type.CornerRadius = new CornerRadius(8);
        var path = row.Paths.Length == 1 ? row.Paths[0] : T("list.folderCount", ("count", row.Paths.Length));
        var editPaths = Action(path, () => EditAsync(row, "folders"), style: "AdminGhostButtonStyle");
        editPaths.Padding = new Thickness(0);
        editPaths.MinHeight = 0;
        editPaths.Content = Label(path, 11, true);
        Remember(editPaths, row, "folders");
        editPaths.HorizontalContentAlignment = HorizontalAlignment.Left;
        var name = Lines(row.Name);
        name.Children.Add(editPaths);
        var heading = Columns((0, grip), (0, type), (1, name));
        var scans = ViewModel.ScansFor(row.Id).ToArray();
        var job = ViewModel.ActiveJob(row.Id);
        var status = Status(row, scans, job);
        var date = Label(row.LastScannedAt.HasValue ? Date(row.LastScannedAt) : T("list.neverScanned"), 12, true);
        var controls = Strip();
        var scan = Named(Action(T(scans.Length == 0 ? "list.scanAction" : "list.stopAction"),
            () => ScanAsync(row, scans.Length != 0), icon: scans.Length == 0 ? "RefreshCw" : "SquareFilled",
            iconSize: scans.Length == 0 ? 12 : 10), T(scans.Length == 0 ? "list.scanLibrary" : "list.stopScans"));
        scan.IsEnabled = scans.Length != 0 || ViewModel.ScansComplete;
        if (scans.Length != 0)
        {
            scan.Foreground = Color(255, 99, 99);
        }
        controls.Children.Add(Remember(scan, row, "scan"));
        var edit = Named(Action(T("list.editAction"), () => EditAsync(row, "general")), T("list.edit", ("name", row.Name)));
        controls.Children.Add(Remember(edit, row, "edit"));
        controls.Children.Add(Remember(MoreMenu(row, job, index), row, "menu"));
        var body = new StackPanel { Spacing = 9 };
        if (_wide)
        {
            controls.HorizontalAlignment = HorizontalAlignment.Right;
            controls.VerticalAlignment = VerticalAlignment.Center;
            body.Children.Add(LibraryColumns(heading, status, date, controls));
        }
        else
        {
            body.Children.Add(heading);
            body.Children.Add(status);
            body.Children.Add(Pair(Label(T("column.lastScanned"), 12, true), date));
            body.Children.Add(controls);
        }
        if (scans.FirstOrDefault(s => s.IsRunning) is { } current)
        {
            body.Children.Add(Bar(AdminLibrariesViewModel.Percent(current), row.Name));
        }
        if (_paths.Contains(row.Id))
        {
            foreach (var folder in row.Paths)
            {
                body.Children.Add(PathLabel(folder));
            }
        }
        AddWarning(body, row);
        body.AllowDrop = true;
        body.DragOver += (_, args) =>
        {
            if (_drag is null || !args.DataView.Contains("Granary.LibraryOrder"))
            {
                return;
            }
            args.AcceptedOperation = DataPackageOperation.Move;
            args.Handled = true;
        };
        body.Drop += async (_, args) =>
        {
            if (_drag is not { } source || !args.DataView.Contains("Granary.LibraryOrder"))
            {
                return;
            }
            args.Handled = true;
            _drag = null;
            await ViewModel.MoveAsync(source, index);
        };
        return body;
    }

    private static TextBlock PathLabel(string path)
    {
        var label = Label(path, 12, true);
        label.FlowDirection = FlowDirection.LeftToRight;
        label.IsTextSelectionEnabled = true;
        label.FontFamily = new FontFamily("Consolas");
        return label;
    }

    private FrameworkElement Status(ManagedLibrary row, AdminScanRun[] scans, LibraryJob? job)
    {
        var badges = Strip();
        badges.VerticalAlignment = VerticalAlignment.Center;
        if (!row.Enabled)
        {
            badges.Children.Add(Badge(T("list.disabled"), Amber));
        }
        int running = scans.Count(s => s.IsRunning);
        if (scans.Length > 0)
        {
            string text = Join(running > 0 ? Count("scans.running", running) : null,
                running < scans.Length ? Count("scans.queued", scans.Length - running) : null);
            badges.Children.Add(Named(Action(text, () => OpenTabAsync("activity", row.Id), style: "AdminGhostButtonStyle"),
                T("list.viewScansFor", ("name", row.Name))));
        }
        if (job is not null)
        {
            badges.Children.Add(Badge(T(job.State == "running" ? "activity.refreshingMetadata" : "activeWork.refreshQueued"), Blue, "DatabaseBackup"));
        }
        string? warning = row.ScanWarningCode switch
        {
            "empty_root" => "emptyRootGuarded", "dead_root" => "rootUnreachable", "partial_walk" => "partialScan", _ => null,
        };
        if (warning is not null)
        {
            badges.Children.Add(Badge(T($"list.{warning}"), Amber));
        }
        if (ViewModel.Monitor(row.Id) is { State: "error" or "limit_reached" or "root_unavailable" or "unsupported_filesystem" } monitor)
        {
            var attention = Badge(Editor("monitoringBadge.label", ("state", MonitorState(monitor.State))), Amber, "AlertTriangle");
            ToolTipService.SetToolTip(attention, monitor.Detail ?? MonitorState(monitor.State));
            badges.Children.Add(attention);
        }
        if (ViewModel.Previews(row.Id) is { } p && row.TrickplayEnabled)
        {
            decimal total = (decimal)p.Ready + p.Pending + p.Running + p.Unusable + p.AwaitingSidecar;
            if (total > 0)
            {
                var ready = Badge(AppText.Get("web.admin.common.trickplay.badge.percent", "percent",
                    AdminText.Count((long)Math.Clamp(100m * p.Ready / total, 0, 100))), p.Ready == total ? Green : Blue);
                ToolTipService.SetToolTip(ready, Join(Breakdown("ready", p.Ready), Breakdown("running", p.Running),
                    Breakdown("waiting", p.Pending), Breakdown("failed", p.Unusable), Breakdown("awaitingSidecar", p.AwaitingSidecar)));
                badges.Children.Add(ready);
            }
        }
        if (badges.Children.Count == 0)
        {
            badges.Children.Add(Label("●  " + T("list.idle"), 12, true));
        }
        return badges;

        static string? Breakdown(string name, long n) => n > 0 ? AppText.Get($"web.admin.common.trickplay.badge.{name}Count",
            ("count", n), ("count_text", AdminText.Count(n))) : null;
    }

    private static string MonitorState(string state) => Editor($"monitoringState.{state switch
    {
        "server_disabled" => "serverDisabled", "library_disabled" => "libraryDisabled", "monitoring_off" => "monitoringOff",
        "not_reporting" => "notReporting", "monitoring" or "starting" => state, "unsupported_platform" => "unsupportedPlatform",
        "unsupported_filesystem" => "unsupportedFilesystem", "root_unavailable" => "rootUnavailable",
        "limit_reached" => "limitReached", _ => "error",
    }}");

    private Button MoreMenu(ManagedLibrary row, LibraryJob? job, int index)
    {
        var button = Named(Action("", () => Task.CompletedTask, style: "AdminGhostButtonStyle", icon: "More", iconSize: 16), T("list.moreActions", ("name", row.Name)));
        var menu = new MenuFlyout();
        var destructive = Paint("SiloDestructiveBrush");
        void Add(string text, string? icon, Func<Task> run, bool enabled = true, Brush? brush = null)
        {
            var item = new MenuFlyoutItem
            {
                Text = text, IsEnabled = enabled, Icon = icon is null ? null : AdminIcon.Draw(icon, 16, brush),
            };
            item.Click += async (_, _) =>
            {
                if (_active && ViewModel.Ready && _dialog is null)
                {
                    await run();
                }
            };
            menu.Items.Add(item);
        }
        if (row.Paths.Length > 1)
        {
            Add(T(_paths.Contains(row.Id) ? "list.hidePaths" : "list.showPaths"), null, () =>
            {
                if (!_paths.Remove(row.Id))
                {
                    _paths.Add(row.Id);
                }
                Draw();
                return Task.CompletedTask;
            });
        }
        if (job is null)
        {
            Add(T("list.rescanMetadata"), "DatabaseBackup", () => RefreshDialogAsync(row));
        }
        else
        {
            Add(T("list.stopRefresh"), "SquareFilled", () => ViewModel.CancelAsync(job), job.Cancelable, job.Cancelable ? destructive : null);
        }
        var (mount, mountBrush) = MountIcon(row);
        Add(T("list.verifyMounts"), mount, () => ViewModel.CheckMountAsync(row), brush: mountBrush);
        if (row.CanClean)
        {
            Add(T("warning.confirmCleanup"), "Trash", () => CleanupAsync(row), brush: destructive);
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(T("list.moveUp"), "ArrowUp", () => ViewModel.MoveAsync(row, index - 1), index > 0);
        Add(T("list.moveDown"), "ArrowDown", () => ViewModel.MoveAsync(row, index + 1), index + 1 < ViewModel.Libraries.Count);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(T("list.delete", ("name", row.Name)), "Trash", () => DeleteAsync(row), brush: destructive);
        button.Flyout = menu;
        return button;
    }

    // The button that checks a library's folders keeps the last answer in its icon, as the web's MountCheckButtonIcon.
    private (string Shape, Brush? Brush) MountIcon(ManagedLibrary row)
    {
        bool? healthy = ViewModel.Mount is { } check && check.LibraryId == row.Id ? check.Healthy : null;
        return (AdminIcons.MountCheck(healthy), healthy is null ? null : healthy.Value ? Green : Paint("SiloDestructiveBrush"));
    }

    private void AddWarning(StackPanel body, ManagedLibrary row)
    {
        if (!string.IsNullOrEmpty(row.ScanWarningCode))
        {
            var text = row.ScanWarningCode switch
            {
                "dead_root" => T("warning.deadRoot"), "empty_root" => T("warning.emptyRoot"), _ => row.ScanWarningMessage,
            };
            string hint = T(row.ScanWarningCode switch
            {
                "dead_root" => "warning.deadRootHint", "empty_root" => "warning.emptyRootHint", _ => "warning.partialScanHint",
            });
            var header = Label(text ?? hint, 12, bold: true);
            header.Foreground = Amber;
            var buttons = Strip();
            var (mount, mountBrush) = MountIcon(row);
            var verify = Action(T("warning.checkMount"), () => ViewModel.CheckMountAsync(row), icon: mount);
            ((IconLine)verify.Content).IconBrush = mountBrush;
            buttons.Children.Add(verify);
            if (row.CanClean)
            {
                buttons.Children.Add(Action(T("warning.confirmCleanup"), () => CleanupAsync(row), icon: "Trash"));
            }
            body.Children.Add(Card(Stack(header, Label(Join(hint, row.ScanWarningAt is { } date
                ? T("list.warningAt", ("time", Date(date))) : null), 12, true), buttons), 12));
        }
        if (ViewModel.Mount is not { } check || check.LibraryId != row.Id)
        {
            return;
        }
        body.Children.Add(Badge(check.Summary ?? check.Status ?? "—", check.Healthy ? Green : Amber));
        foreach (var root in check.Roots)
        {
            body.Children.Add(PathLabel(Join(root.Path, root.ErrorMessage, root.ErrorCode, root.SuspectEmpty ? T("list.emptyRootGuarded") : null)));
        }
    }

    private async Task RefreshDialogAsync(ManagedLibrary row)
    {
        var options = Stack(Label(Editor("refresh.description", ("name", row.Name)), muted: true));
        string? selected = null;
        foreach (var (key, mode, icon) in new[] { ("missing", "quick", "RefreshCw"), ("all", "full", "DatabaseBackup") })
        {
            var option = Action(Editor($"refresh.{key}Title"), () =>
            {
                selected = mode;
                _dialog?.Hide();
                return Task.CompletedTask;
            });
            var line = AdminIcon.Line(icon, Lines(Editor($"refresh.{key}Title"), Editor($"refresh.{key}Description")), 20,
                Paint("SiloMutedBrush"), 12);
            line.IconTop = 2;
            option.Content = line;
            AutomationProperties.SetName(option, Editor($"refresh.{key}Title"));
            option.HorizontalAlignment = HorizontalAlignment.Stretch;
            option.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            option.Height = double.NaN;
            option.Padding = new Thickness(16);
            options.Children.Add(option);
        }
        await DialogAsync(Editor("refresh.title"), options);
        if (selected is not null && _active)
        {
            await ViewModel.RefreshMetadataAsync(row, selected);
        }
    }

    private async Task DeleteAsync(ManagedLibrary row)
    {
        var name = Field(T("column.name"), placeholder: row.Name);
        if (await DialogAsync(T("deleteDialog.title"), Stack(Label(T("deleteDialog.description", ("name", row.Name))), name),
            T("deleteDialog.confirm"), destructive: true, valid: () => name.Text == row.Name, validationField: name))
        {
            await ViewModel.DeleteAsync(row);
        }
    }

    private async Task CleanupAsync(ManagedLibrary row)
    {
        if (await DialogAsync(T("emptyRootDialog.title"), Label(T("emptyRootDialog.description", ("name", row.Name))),
            T("emptyRootDialog.confirm"), destructive: true))
        {
            await ViewModel.ConfirmCleanupAsync(row);
        }
    }
}
