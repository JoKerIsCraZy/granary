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
    private static string Status(string status) => status switch
    {
        "completed" or "finished" => T("deviceCopies.status.finished"),
        "queued" or "preparing" or "ready" => T("deviceCopies.status.waiting"),
        "downloading" or "revoked" or "failed" or "cancelled" => T("deviceCopies.status." + status),
        _ => status,
    };

    private static string DeviceName(CopyDevice row) => string.IsNullOrWhiteSpace(row.DeviceName) ? row.DeviceId : row.DeviceName;

    private void DrawDevices()
    {
        if (ViewModel.Devices.Count == 0)
        {
            ContentRows.Children.Add(Card(Label(T(Query.Stale ? "deviceCopies.emptyStale" : "deviceCopies.empty"), muted: true)));
            return;
        }
        string Head(string field) => T("deviceCopies.column." + field);
        var table = Table((Head("person"), 1.1), (Head("device"), 1.3), (Head("lastSeen"), 1),
            (Head("copies"), 1.7), (Head("onDevice"), 0.8), ("", -128));
        foreach (var row in ViewModel.Devices)
        {
            string name = DeviceName(row);
            bool open = ReferenceEquals(ViewModel.Expanded, row);
            var toggle = Action(name, () => ViewModel.ExpandAsync(row), style: "AdminGhostButtonStyle",
                icon: open ? "ChevronDown" : "ChevronRight", iconSize: 16);
            toggle.Padding = new Thickness(0);
            toggle.MinHeight = 0;
            AutomationProperties.SetName(toggle, T(open ? "deviceCopies.hideEntries" : "deviceCopies.showEntries", ("device", name)));
            var device = new StackPanel();
            device.Children.Add(toggle);
            device.Children.Add(Label(string.IsNullOrWhiteSpace(row.Platform) ? T("deviceCopies.unknownPlatform") : row.Platform, 11, true));
            var seen = Label(row.LastSeenAt.HasValue ? Date(row.LastSeenAt) : T("deviceCopies.neverSeen"), 12, true);
            if (row.Stale)
            {
                seen.Foreground = Amber;
            }
            string description = Dot(row.Finished > 0 ? Count("deviceCopies.finished", row.Finished) : null,
                row.Waiting > 0 ? Count("deviceCopies.waiting", row.Waiting) : null,
                row.Failed > 0 ? Count("deviceCopies.failed", row.Failed) : null);
            var copies = Lines(T("deviceCopies.copiesSummary", ("copies", row.Copies),
                ("summary", description.Length > 0 ? description : T("deviceCopies.noneActive"))),
                row.Revoked > 0 ? Count("deviceCopies.revokedPending", row.Revoked)
                    : row.Monitors > 0 ? Count("deviceCopies.monitors", row.Monitors) : null);
            var revoke = Action(T("deviceCopies.revokeAll"), () => RevokeAsync(row, null), row.Copies > 0);
            AutomationProperties.SetName(revoke, T("deviceCopies.revokeAllLabel", ("device", name)));
            Row(table, Lines(row.Username ?? row.UserId, row.ProfileName), device, seen, copies, Label(Size(row.BytesOnDevice), bold: true), revoke);
            if (open)
            {
                table.Children.Add(Entries(row));
            }
        }
    }

    private static string EntryTitle(CopyEntry row) => row.Episode is { } episode
        ? T("deviceCopies.episodeTitle", ("season", episode.SeasonNumber), ("episode", episode.EpisodeNumber),
            ("series", string.IsNullOrWhiteSpace(row.Title) ? T("deviceCopies.unknownSeries") : row.Title))
        : string.IsNullOrWhiteSpace(row.Title) ? T("deviceCopies.unknownTitle") : row.Title;

    private StackPanel Entries(CopyDevice device)
    {
        var list = new StackPanel { Spacing = 6, Padding = new Thickness(12, 10, 12, 10) };
        foreach (var row in ViewModel.Entries)
        {
            bool sent = row.Status == "revoked";
            string title = EntryTitle(row);
            var check = Check(row.Id, T("deviceCopies.selectEntry", ("title", title)), !sent);
            string? quality = row.EffectiveQuality ?? row.Quality;
            string? recipe = row.TargetBitrateKbps > 0
                ? T("deviceCopies.qualityBitrate", ("mbps", NumberText.Decimal(row.TargetBitrateKbps / 1000d, 1, 0)))
                : quality == "original" ? T("deviceCopies.qualityOriginal") : quality;
            string? location = string.IsNullOrWhiteSpace(row.LocationName) ? null : T("deviceCopies.preparedOn", ("location", row.LocationName));
            var heading = Lines(title, Dot(recipe, row.DeliveryFormat, location));
            var status = Label(Status(row.Status), 12, muted: true);
            var size = Label(Size(row.FileSize), 12);
            var action = Action(T(sent ? "deviceCopies.sent" : "deviceCopies.revoke"), () => RevokeAsync(device, [row]), !sent);
            if (!sent)
            {
                AutomationProperties.SetName(action, T("deviceCopies.revokeEntry", ("title", title)));
            }
            if (_columns >= 3)
            {
                list.Children.Add(Columns([("", -28), ("", 2), ("", 1), ("", 1), ("", -112)], [check, heading, status, size, action]));
            }
            else
            {
                list.Children.Add(heading);
                var tools = new WrapPanel();
                foreach (var item in new FrameworkElement[] { check, status, size, action })
                {
                    tools.Children.Add(item);
                }
                list.Children.Add(tools);
            }
        }
        if (ViewModel.Entries.Count == 0)
        {
            list.Children.Add(Label(T("deviceCopies.noneActive"), muted: true));
        }
        if (ViewModel.HasMoreEntries)
        {
            list.Children.Add(Action(T("deviceCopies.showMore"), ViewModel.MoreEntriesAsync));
        }
        return list;
    }

    // null is the explicit device-wide command. An empty list must never become a device-wide revocation.
    private async Task RevokeAsync(CopyDevice row, IReadOnlyList<CopyEntry>? entries)
    {
        long count = entries?.Count ?? row.Copies;
        if (count <= 0)
        {
            return;
        }
        string device = DeviceName(row);
        string title = entries is { Count: 1 }
            ? T("deviceCopies.revokeDialog.titleEntry", ("title", EntryTitle(entries[0])), ("device", device))
            : T("deviceCopies.revokeDialog.titleCount", ("count", count), ("count_text", AppText.Number(count)), ("device", device));
        string note = string.IsNullOrWhiteSpace(row.ProfileName)
            ? T("deviceCopies.revokeDialog.description", ("count", count), ("device", device))
            : T("deviceCopies.revokeDialog.descriptionProfile", ("count", count), ("device", device), ("profile", row.ProfileName));
        if (row.Stale)
        {
            string stale = row.LastSeenAt.HasValue ? T("deviceCopies.revokeDialog.staleSeen", ("when", Date(row.LastSeenAt)))
                : T("deviceCopies.revokeDialog.staleUnknown");
            note = T("deviceCopies.revokeDialog.withStale", ("description", note), ("stale", stale));
        }
        var box = new StackPanel { Spacing = 12 };
        box.Children.Add(Label(Dot(row.Username, note)));
        decimal bytes = entries?.Where(e => e.Status == "completed").Sum(e => (decimal)e.FileSize) ?? row.BytesOnDevice;
        if (bytes > 0)
        {
            box.Children.Add(Label(T("deviceCopies.revokeDialog.frees", ("size", Size(bytes))), 12, true));
        }
        box.Children.Add(Label(ViewModel.Storage is { } storage ? Count("deviceCopies.revokeDialog.cacheHours", storage.CacheHours)
            : T("deviceCopies.revokeDialog.cacheUnknown"), 12, true));
        var pause = new CheckBox { IsChecked = true, Content = Count("deviceCopies.revokeDialog.pauseMonitors", row.Monitors) };
        if (entries is null && row.Monitors > 0)
        {
            box.Children.Add(pause);
            box.Children.Add(Label(T("deviceCopies.revokeDialog.pauseHint"), 12, true));
        }
        var reason = new TextBox
        {
            Header = T("deviceCopies.revokeDialog.reason"), PlaceholderText = T("deviceCopies.revokeDialog.reasonPlaceholder"),
            MaxLength = 500, TextWrapping = TextWrapping.Wrap, Style = (Style)Resources["AdminTextBoxStyle"],
        };
        box.Children.Add(reason);
        box.Children.Add(Label(T("deviceCopies.revokeDialog.oldApps"), 12, true));
        if (!await ConfirmAsync(title, box, Count("deviceCopies.revokeDialog.confirm", count)))
        {
            return;
        }
        if (entries is not null)
        {
            await ViewModel.RevokeEntriesAsync(entries, reason.Text);
        }
        else
        {
            await ViewModel.RevokeDeviceAsync(row, pause.IsChecked == true, reason.Text);
        }
    }
}
