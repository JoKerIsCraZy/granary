using System.Globalization;
using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using static Granary.Core.ViewModels.Admin.DownloadStorageText;

namespace Granary.App.Views.Admin;

public sealed partial class AdminDownloadsView
{
    private static Brush Amber => Color(245, 158, 11);
    private static Brush Blue => Color(99, 116, 238);
    private static Brush Green => Color(20, 184, 155);

    private void DrawStorage()
    {
        if (ViewModel.Storage is not { } storage)
        {
            return;
        }
        var locations = storage.Locations;
        decimal untracked = locations.Sum(l => (decimal)l.UntrackedBytes);
        decimal files = locations.Sum(l => (decimal?)l.Usage?.Files ?? (decimal)l.InUseFiles + l.CachedFiles);
        var preparing = storage.PreparingJobs > 0 ? Action(Count("storage.stats.preparingNow", storage.PreparingJobs),
            () => OpenAsync(new("preparation")), style: "AdminGhostButtonStyle") : null;
        Summary.Children.Add(Tiles(_columns == 5 ? 5 : Math.Min(3, _columns),
            Stat(T("storage.stats.onDisk"), MeasuredTotal(locations) is decimal total ? Size(total) : "—",
                T("storage.stats.onDiskDetail", ("locations", Count("storage.stats.locationCount", locations.Count)),
                    ("files", T("storage.fileCount", ("count", files), ("count_text", NumberText.Grouped((double)files)))))),
            Stat(T("storage.stats.inUse"), Size(locations.Sum(l => (decimal)l.InUseBytes)), T("storage.stats.inUseDetail")),
            Stat(T("storage.stats.cached"), Size(locations.Sum(l => (decimal)l.CachedBytes)), Count("storage.stats.cachedDetail", storage.CacheHours)),
            Stat(T("storage.stats.untracked"), Size(untracked), T("storage.stats.untrackedDetail"), untracked > 0 ? Amber : null),
            Stat(T("storage.stats.freed"), Size(storage.FreedLast30DaysBytes), T("storage.stats.nothingPreparing"), link: preparing)));

        foreach (var warning in Warnings(storage))
        {
            var action = warning.Action switch
            {
                "devices" => Action(T("storage.warningAction.reviewDevices"), () => OpenAsync(new("devices", Stale: true))),
                "edit" => Action(T("storage.editLocation"), () => EditAsync(warning.Location!)),
                "untracked" => Action(T("storage.review"), () => ReviewAsync(warning.Location!), warning.Location?.Offline == false),
                _ => Action(T("storage.warningAction.viewFiles"), () => OpenAsync(new("files", Location: warning.Location?.Key))),
            };
            var tone = warning.Action == "edit" ? Amber : Blue;
            var detail = AdminIcon.Line(AdminIcons.StorageWarning(warning), Lines(warning.Title, warning.Body), 16, tone, 12);
            detail.IconTop = 2;
            var strip = _columns >= 3 ? Columns([("", 1), ("", -176)], [detail, action]) : Tiles(1, detail, action);
            var card = Card(strip, _columns >= 3 ? 0 : 12);
            card.BorderBrush = tone;
            Summary.Children.Add(card);
        }
        ContentRows.Children.Add(Tiles(_columns >= 4 ? 2 : 1, locations.Select(l => LocationCard(l, storage.DiskCeilingPercent)).ToArray()));
    }

    private Border LocationCard(StorageLocation row, int ceiling)
    {
        var body = new StackPanel { Spacing = 10 };
        var disk = row.Usage;
        string state = row.Offline ? "offline" : row.Kind == "node" && !row.Enabled ? "disabled" : "online";
        var title = new WrapPanel();
        title.Children.Add(Label(row.Name, 16, bold: true));
        var status = Label("●  " + T("storage.status." + state), 12, true);
        if (state == "online")
        {
            status.Foreground = Green;
        }
        title.Children.Add(status);
        if (disk?.Ephemeral == true)
        {
            title.Children.Add(Label(T("storage.card.temporary"), 12));
        }
        body.Children.Add(title);
        var dir = Label(row.Dir ?? T("presentation.directoryDefault"), 12, true);
        dir.IsTextSelectionEnabled = true;
        body.Children.Add(dir);
        if (!string.IsNullOrEmpty(row.PendingDir))
        {
            Hint(T("storage.card.pendingDir", ("dir", row.PendingDir), ("name", row.Name)), true);
        }
        if (disk is not null)
        {
            Hint(disk.SharesScratch ? T("storage.card.sharesScratch") : string.IsNullOrEmpty(disk.FsType)
                ? T("storage.card.ownDisk") : T("storage.card.ownDiskWithType", ("fs_type", disk.FsType)));
        }
        var parts = Meter(row);
        if (disk is not null && parts.Count > 0 && Fill(row) is { } fill)
        {
            string measured = disk.MeasuredAt.HasValue ? T("storage.card.asOf", ("when", Date(disk.MeasuredAt))) : T("storage.card.asOfEarlier");
            Hint(Dot(T("storage.card.diskUsed", ("used", Size(disk.FsUsedBytes)), ("total", Size(disk.FsTotalBytes)),
                ("percent", Percent(fill))), measured), fill >= ceiling - 5);
            Brush[] colors = [Blue, Green, Amber, Color(108, 108, 120), Color(61, 61, 70)];
            var bar = new Grid { Height = 12, CornerRadius = new CornerRadius(6), Opacity = row.Offline || disk.Stale ? 0.5 : 1 };
            var legend = new List<FrameworkElement>();
            var labels = new List<string>();
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                string description = T("storage.meter.segment", ("label", part.Label), ("size", Size(part.Bytes)));
                labels.Add(description);
                var segment = new Border { Background = colors[i] };
                ToolTipService.SetToolTip(segment, description);
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part.Fraction, GridUnitType.Star) });
                Grid.SetColumn(segment, i);
                bar.Children.Add(segment);
                var marker = new Border { Background = colors[i], Width = 10, Height = 10, CornerRadius = new CornerRadius(3) };
                legend.Add(Columns([("", -10), ("", 1)], [marker, Label(description, 12, true)]));
            }
            AutomationProperties.SetName(bar, T("storage.meter.label", ("segments", string.Join(", ", labels))));
            var plot = new Grid();
            plot.Children.Add(bar);
            Mark(ceiling, Amber, T("storage.meter.ceiling", ("ceiling", ceiling)));
            if (disk.SharesScratch)
            {
                Mark(95, Paint("SiloDestructiveBrush"), T("storage.meter.scratch", ("percent", 95)));
            }
            body.Children.Add(plot);
            body.Children.Add(Tiles(_columns == 1 ? 1 : 2, legend.ToArray()));

            void Mark(int at, Brush brush, string hint)
            {
                if (at is <= 0 or > 100)
                {
                    return;
                }
                var position = new Grid();
                position.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(at, GridUnitType.Star) });
                position.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - at, GridUnitType.Star) });
                var tick = new Border { Width = 2, Height = 18, Background = brush, HorizontalAlignment = HorizontalAlignment.Right };
                ToolTipService.SetToolTip(tick, hint);
                position.Children.Add(tick);
                plot.Children.Add(position);
            }
        }
        else
        {
            Hint(T(row.Offline ? "storage.card.notMeasuredOffline" : "storage.card.waitingMeasurement"));
        }
        decimal stored = Prepared(row);
        Hint(row.BudgetBytes > 0 ? T("storage.card.preparedWithBudget", ("size", Size(stored)), ("budget", Size(row.BudgetBytes)))
            : T("storage.card.prepared", ("size", Size(stored))));
        if (row.BudgetBytes > 0)
        {
            body.Children.Add(new ProgressBar { Value = Math.Clamp((double)(100 * stored / row.BudgetBytes), 0, 100), Height = 5 });
        }
        if (row.UntrackedBytes > 0)
        {
            Hint(T("storage.card.recordsUntracked", ("indexed", Size(stored)), ("untracked", Size(row.UntrackedBytes))), true);
        }
        else if (disk is not null && Math.Abs(disk.Bytes - stored) > Math.Max(1e9m, stored * 0.02m))
        {
            Hint(T("storage.card.recordsDrift", ("bytes", Size(disk.Bytes)), ("indexed", Size(stored))), true);
        }
        else if (row.ReconciledAt.HasValue)
        {
            Hint(T("storage.card.recordsMatchMeasured", ("when", Date(row.ReconciledAt))));
        }
        if (row.StorageFull)
        {
            Hint(T(row.Kind == "server" ? "storage.card.fullServer" : "storage.card.fullNode"), true);
        }
        Hint(Dot(Count("storage.fileCount", disk?.Files ?? row.InUseFiles + row.CachedFiles),
            row.WaitingDownloads > 0 ? Count("storage.card.waiting", row.WaitingDownloads) : null,
            row.CleanupBacklog > 0 ? Count("storage.card.queued", row.CleanupBacklog) : null));
        var actions = new WrapPanel();
        actions.Children.Add(Action(T("storage.card.cleanUp"), () => ViewModel.CleanAsync(row, false), !row.Offline, icon: "RefreshCw"));
        if (row.UntrackedFiles > 0)
        {
            actions.Children.Add(Action(T("storage.review"), () => ReviewAsync(row), !row.Offline));
        }
        actions.Children.Add(Action(T("storage.card.browse"), () => OpenAsync(new("files", Location: row.Key)), style: "AdminGhostButtonStyle"));
        actions.Children.Add(Action(T("storage.editLocation"), () => EditAsync(row)));
        body.Children.Add(actions);
        return Card(body, 20);

        void Hint(string text, bool warning = false)
        {
            var hint = Label(text, 12, true);
            if (warning)
            {
                hint.Foreground = Amber;
            }
            body.Children.Add(hint);
        }
    }

    private async Task ReviewAsync(StorageLocation row)
    {
        var count = row.UntrackedFiles;
        var note = Label(T("storage.untracked.confirmDescription", ("count", count),
            ("count_text", AppText.Number(count)), ("size", Size(row.UntrackedBytes))));
        if (await ConfirmAsync(T("storage.untracked.confirmTitle", ("name", row.Name)), note, T("storage.untracked.confirm")))
        {
            await ViewModel.CleanAsync(row, true);
        }
    }

    private async Task EditAsync(StorageLocation row)
    {
        if (ViewModel.Storage is not { } storage)
        {
            return;
        }
        if (row.Kind == "server")
        {
            var info = new StackPanel { Spacing = 14 };
            info.Children.Add(Label(T("location.serverDescription")));
            info.Children.Add(Lines(T("location.directory"), row.Dir ?? T("presentation.directoryDefault")));
            info.Children.Add(Lines(T("location.defaultBudget"), storage.DefaultBudgetBytes > 0 ? Size(storage.DefaultBudgetBytes) : T("location.noBudget")));
            info.Children.Add(Lines(T("location.keepCached"), Count("location.keepCachedValue", storage.CacheHours)));
            info.Children.Add(Lines(T("location.diskCeiling"), T("location.percent", ("percent", storage.DiskCeilingPercent))));
            if (await ConfirmAsync(T("location.serverTitle"), info, T("location.openSettings")))
            {
                AdminWebLinks.Open(ViewModel.Server, AdminWebLinks.DownloadsSettings);
            }
            return;
        }

        await ViewModel.EditAsync(row);
        if (ViewModel.Editing is not { } node || node.Id != row.NodeId)
        {
            return;
        }
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Label(T("location.nodeDescription"), 13, true));
        var path = new TextBox
        {
            Header = T("location.directory"), PlaceholderText = T("location.dirPlaceholder"),
            Text = node.DownloadArtifactDirOverride ?? "", Style = (Style)Resources["AdminTextBoxStyle"],
        };
        panel.Children.Add(path);
        var server = storage.Locations.FirstOrDefault(l => l.Kind == "server" && l.DirSource == "setting");
        panel.Children.Add(Label(server?.Dir is { Length: > 0 } dir ? T("location.dirHelpCluster", ("dir", dir))
            : T("location.dirHelpDefault"), 12, true));
        var warning = Label("", 12);
        warning.Foreground = Amber;
        void Preview()
        {
            bool same = path.Text.Trim() == (node.DownloadArtifactDirOverride ?? "");
            warning.Text = same ? row.Usage?.SharesScratch == true ? T("location.sharesScratch") : ""
                : T(string.IsNullOrEmpty(row.Dir) ? "location.dirChangeNoDir" : "location.dirChangeWithDir",
                    ("cached", Size(row.CachedBytes)), ("dir", row.Dir), ("in_use", Size(row.InUseBytes)),
                    ("name", row.Name), ("stored", Size(row.Usage?.Bytes ?? Prepared(row))));
            warning.Visibility = Show(warning.Text.Length > 0);
        }
        Preview();
        path.TextChanged += (_, _) => Preview();
        panel.Children.Add(warning);
        long? budget = node.DownloadArtifactMaxBytesOverride;
        var mode = new ComboBox { Header = T("location.budget"), Style = (Style)Resources["AdminFullSelectStyle"] };
        mode.Items.Add(Dot(T("location.budgetDefault"), storage.DefaultBudgetBytes > 0 ? Size(storage.DefaultBudgetBytes) : T("location.noBudget")));
        mode.Items.Add(Dot(T("location.budgetNone"), T("location.budgetNoneHint")));
        mode.Items.Add(T("location.budgetCustom"));
        mode.SelectedIndex = budget switch { null => 0, 0 => 1, _ => 2 };
        panel.Children.Add(mode);
        string original = budget is > 0 ? (budget.Value / 1_000_000_000m).ToString(CultureInfo.CurrentCulture) : "";
        var gb = new TextBox { Header = T("location.budgetInput"), Style = (Style)Resources["AdminTextBoxStyle"],
            Text = original, Visibility = Show(mode.SelectedIndex == 2) };
        mode.SelectionChanged += (_, _) => gb.Visibility = Show(mode.SelectedIndex == 2);
        panel.Children.Add(gb);
        panel.Children.Add(Label(T("location.budgetHelp", ("size", Size(Prepared(row)))), 12, true));
        panel.Children.Add(Label(T("location.ceilingNote", ("percent", storage.DiskCeilingPercent)), 12, true));
        var error = Label("");
        error.Foreground = Paint("SiloDestructiveBrush");
        panel.Children.Add(error);

        bool Valid()
        {
            string dir = path.Text.Trim();
            if (dir.Length > 0 && !dir.StartsWith('/'))
            {
                error.Text = T("location.dirError");
                return false;
            }
            if (mode.SelectedIndex == 2)
            {
                if (original.Length > 0 && gb.Text == original)
                {
                    budget = node.DownloadArtifactMaxBytesOverride;
                }
                else if (double.TryParse(gb.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double number)
                    && TryBudget(number, out long bytes))
                {
                    budget = bytes;
                }
                else
                {
                    error.Text = T("location.gbError");
                    return false;
                }
            }
            else
            {
                budget = mode.SelectedIndex == 0 ? null : 0;
            }
            return true;
        }
        if (await ConfirmAsync(T("location.nodeTitle", ("name", row.Name)), panel, AppText.Get("common.save"), Valid))
        {
            await ViewModel.SaveNodeAsync(node, path.Text, budget);
        }
    }
}
