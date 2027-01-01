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
    private void DrawTools()
    {
        Tools.Children.Clear();
        int n = ViewModel.Chosen.Count;
        if (Query.Tab == "files" && ViewModel.Files.Any(f => f.Deletable))
        {
            bool all = n == ViewModel.Files.Count(f => f.Deletable);
            Tools.Children.Add(Action(T(all ? "preparedFiles.clear" : "preparedFiles.selectAll"), () => ChooseAsync(!all)));
            if (n > 0)
            {
                var files = ViewModel.SelectedFiles;
                int inUse = files.Count(f => f.State == "in_use");
                Tools.Children.Add(Label(Dot(Count("preparedFiles.selectedCount", n), Size(files.Sum(f => (decimal)f.Bytes)),
                    inUse > 0 ? Count("preparedFiles.selectedInUse", inUse) : null)));
                Tools.Children.Add(Action(T("preparedFiles.delete"), () => DeleteAsync(files), style: "AdminDestructiveButtonStyle",
                    icon: "Trash"));
                if (!all)
                {
                    Tools.Children.Add(Action(T("preparedFiles.clear"), () => ChooseAsync(false), style: "AdminGhostButtonStyle"));
                }
            }
        }
        else if (Query.Tab == "preparation" && ViewModel.VisibleJobs.Count > 0)
        {
            bool all = n == ViewModel.VisibleJobs.Count;
            Tools.Children.Add(Action(T(all ? "preparation.table.clearSelection" : "preparation.table.selectAll"), () => ChooseAsync(!all)));
            if (n > 0)
            {
                AddJobActions();
            }
        }
        else if (Query.Tab == "devices" && ViewModel.Expanded is { } device && n > 0)
        {
            var entries = ViewModel.SelectedEntries;
            Tools.Children.Add(Label(Dot(device.DeviceName, Count("deviceCopies.selected", n))));
            Tools.Children.Add(Action(Count("deviceCopies.revokeSelected", n), () => RevokeAsync(device, entries),
                style: "AdminDestructiveButtonStyle"));
            Tools.Children.Add(Action(T("preparedFiles.clear"), () => ChooseAsync(false)));
        }
        Tools.Visibility = Show(Tools.Children.Count > 0);
    }

    private Task ChooseAsync(bool all)
    {
        ViewModel.SelectAll(all);
        Draw();
        return Task.CompletedTask;
    }

    private static string FileTitle(PreparedFile file) => string.IsNullOrWhiteSpace(file.Title)
        ? T("presentation.file.unknownTitle") : file.Title;

    private string? Expires(DateTimeOffset? stamp)
    {
        if (stamp is null)
        {
            return null;
        }
        var delay = stamp.Value - _time.GetUtcNow();
        static long Round(double n) => (long)Math.Round(n, MidpointRounding.AwayFromZero);
        string value = delay.TotalMinutes <= 1 ? T("presentation.expires.now")
            : delay.TotalHours < 1 ? Count("presentation.expires.minutes", Round(delay.TotalMinutes))
            : delay.TotalHours < 48 ? Count("presentation.expires.hours", Round(delay.TotalHours))
            : Count("presentation.expires.days", Round(delay.TotalDays));
        return T("preparedFiles.expires", ("when", value));
    }

    private void DrawFiles()
    {
        if (ViewModel.Files.Count == 0)
        {
            ContentRows.Children.Add(Card(Label(T("preparedFiles.empty"), muted: true)));
            return;
        }
        string Head(string field) => T("preparedFiles.column." + field);
        var table = Table(("", -28), (Head("title"), 1.55), (Head("preparedAs"), 1.2), (Head("location"), 1),
            (Head("onDisk"), 0.8), (Head("state"), 1.1), (Head("usedBy"), 1.35), (Head("lastUsed"), 1));
        foreach (var file in ViewModel.Files)
        {
            string title = FileTitle(file);
            string? sub = file.SeasonNumber is int season && file.EpisodeNumber is int episode
                ? string.IsNullOrWhiteSpace(file.EpisodeTitle)
                    ? T("presentation.file.episode", ("season", season), ("episode", episode))
                    : T("presentation.file.episodeWithTitle", ("season", season), ("episode", episode), ("title", file.EpisodeTitle))
                : file.Year is int year ? AppText.Number(year) : null;
            string quality = Dot(file.Resolution, file.VideoCodec?.ToUpperInvariant());
            bool remux = file.Format == "remux";
            string? bitrate = file.BitrateKbps is > 0 ? T("presentation.recipe.bitrate",
                ("mbps", NumberText.Decimal(file.BitrateKbps.Value / 1000d, 1, 0))) : null;
            var recipe = Lines(remux ? T("presentation.recipe.remux") : quality.Length > 0 ? quality : T("presentation.recipe.transcode"),
                remux ? T("presentation.recipe.originalQuality") : bitrate);
            var state = Lines(file.State switch
            {
                "cached" => T("preparedFiles.state.cached"), "expired" => T("preparedFiles.state.expired"),
                "in_use" => T("preparedFiles.state.inUse"), _ => file.State,
            }, Expires(file.ExpiresAt));
            string usage = Dot(file.Downloading > 0 ? Count("presentation.usage.downloading", file.Downloading) : null,
                file.Waiting > 0 ? Count("presentation.usage.waiting", file.Waiting) : null,
                file.Finished > 0 ? Count("presentation.usage.finished", file.Finished) : null);
            var used = Lines(usage.Length == 0 ? T("presentation.usage.none") : usage);
            if (file.StaleWaiting > 0 && file.OldestWaiting is { } waiting)
            {
                string name = Dot(waiting.DeviceName, waiting.Username);
                if (name.Length == 0)
                {
                    name = T("preparedFiles.aDevice");
                }
                var hint = Label(waiting.LastSeenAt.HasValue
                    ? T("preparedFiles.staleSeen", ("device", name), ("when", Date(waiting.LastSeenAt)))
                    : T("preparedFiles.staleNever", ("device", name)), 11);
                hint.Foreground = Amber;
                used.Children.Add(hint);
            }
            Row(table, Check(file.Id, T("preparedFiles.selectFile", ("title", title)), file.Deletable),
                Lines(title, sub), recipe, Label(file.LocationName ?? file.Location ?? "—"), Label(Size(file.Bytes), bold: true),
                state, used, Label(Date(file.LastUsedAt), 12, true));
        }
    }

    private async Task DeleteAsync(IReadOnlyList<PreparedFile> files)
    {
        var cached = files.Where(f => f.State == "cached").ToArray();
        var inUse = files.Where(f => f.State == "in_use").ToArray();
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(Label(T("preparedFiles.dialog.description", ("size", Size(files.Sum(f => (decimal)f.Bytes))))));
        var include = new CheckBox { IsChecked = false, Content = Count("preparedFiles.dialog.includeInUse", inUse.Length) };
        void List(string key, PreparedFile[] rows)
        {
            if (rows.Length == 0)
            {
                return;
            }
            string names = string.Join(", ", rows.Take(3).Select(FileTitle));
            if (rows.Length > 3)
            {
                names = T("preparedFiles.namesMore", ("names", names), ("count", rows.Length - 3), ("count_text", AppText.Number(rows.Length - 3)));
            }
            body.Children.Add(Lines(T($"preparedFiles.dialog.{key}List", ("count", rows.Length),
                ("count_text", AppText.Number(rows.Length)), ("names", names)), T($"preparedFiles.dialog.{key}Note", ("count", rows.Length))));
        }
        List("cached", cached);
        List("inUse", inUse);
        if (inUse.Length > 0)
        {
            body.Children.Add(include);
        }

        string ButtonTitle() => include.IsChecked == true || inUse.Length == 0
            ? Count("preparedFiles.dialog.deleteFiles", files.Count) : Count("preparedFiles.dialog.deleteCached", cached.Length);
        void Update(ContentDialog dialog)
        {
            dialog.PrimaryButtonText = ButtonTitle();
            dialog.IsPrimaryButtonEnabled = cached.Length > 0 || include.IsChecked == true;
        }
        include.Click += (_, _) =>
        {
            if (_dialog is not null)
            {
                Update(_dialog);
            }
        };
        if (await ConfirmAsync(Count("preparedFiles.dialog.title", files.Count), body, ButtonTitle(), configure: Update))
        {
            await ViewModel.DeleteFilesAsync(files, include.IsChecked == true);
        }
    }

    private void DrawHistory()
    {
        var storage = ViewModel.Storage;
        Summary.Children.Add(Tiles(_columns >= 4 ? 4 : Math.Min(_columns, 2),
            Stat(T("history.freed"), storage is null ? "—" : Size(storage.FreedLast30DaysBytes), T("history.freedDetail")),
            Stat(T("history.cacheFor"), storage is null ? "—" : Count("history.cacheHours", storage.CacheHours), T("history.cacheDetail")),
            Stat(T("history.diskCeiling"), storage is null ? "—" : T("history.diskCeilingValue",
                ("percent", storage.DiskCeilingPercent)), T("history.diskCeilingDetail")),
            Stat(T("history.kept"), T("history.keptValue", ("count", 90)), T("history.keptDetail"))));
        if (ViewModel.History.Count == 0)
        {
            ContentRows.Children.Add(Card(Label(T("history.empty"), muted: true)));
            return;
        }
        string Head(string field) => T("history.column." + field);
        var table = Table((Head("when"), 1), (Head("whatHappened"), 1.3), (Head("item"), 2),
            (Head("location"), 1), (Head("size"), 0.7), (Head("by"), 1));
        foreach (var row in ViewModel.History)
        {
            string? reason = Reasons.FirstOrDefault(k => k.Value == row.Reason).Label;
            string place = row.Location switch
            {
                "device" => T("presentation.event.locationDevice"), "server" => T("presentation.event.locationServer"),
                _ => row.LocationName ?? row.Location ?? "—",
            };
            string? detail = row.Reason == "untracked" ? null : !string.IsNullOrWhiteSpace(row.Detail) ? row.Detail
                : row.Reason == "revoked" ? T("history.waitingForDevice") : null;
            if (row.Titles is { Length: > 0 } titles && row.Count > 1)
            {
                detail = Dot(detail, string.Join(", ", titles));
            }
            Row(table, Label(Date(row.OccurredAt), 12, true), Label(reason is null ? row.Reason : T("presentation.reason." + reason)),
                Lines(Item(row), detail), Label(place), Label(Size(row.Bytes)), Label(row.Actor?.Username
                    ?? T(row.Reason == "device_removed" ? "history.deviceConfirmed" : "history.automatic"), 12, true));
        }

        static string Item(StorageEvent row)
        {
            if (row.Reason is "revoked" or "device_removed")
            {
                string device = string.IsNullOrWhiteSpace(row.LocationName) ? T("presentation.event.unknownDevice") : row.LocationName;
                return row.Account?.Username is { Length: > 0 } name
                    ? T("presentation.event.downloadsWithOwner", ("count", row.Count), ("count_text", AppText.Number(row.Count)),
                        ("device", device), ("owner", name))
                    : T("presentation.event.downloads", ("count", row.Count), ("count_text", AppText.Number(row.Count)), ("device", device));
            }
            if (row.Count == 1 && row.Titles?.FirstOrDefault() is { Length: > 0 } title)
            {
                return title;
            }
            return row.Reason == "untracked" && !string.IsNullOrEmpty(row.Detail) ? row.Detail : Count("presentation.event.files", row.Count);
        }
    }
}
