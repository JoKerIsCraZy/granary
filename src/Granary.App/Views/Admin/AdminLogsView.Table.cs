using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

public sealed partial class AdminLogsView
{
    private sealed record Column(string Key, int Width, double Minimum, Func<LogRow, string> Value);

    private static readonly Column[] ApplicationColumns =
    [
        new("time", 18, 510, r => r.Time),
        new("level", 8, 0, r => AppText.Upper(r.Level)),
        new("component", 13, 370, r => r.Component),
        new("status", 7, 740, r => r.Status),
        new("duration", 9, 820, r => r.Duration),
        new("message", 45, 0, r => r.Message),
    ];

    // An id's column shows once the table is wide enough for its short form; the end sheet has it in full.
    private static readonly Column[] AuditColumns =
    [
        new("time", 16, 420, r => r.Time),
        new("actionChanges", 23, 0, r => r.Changes.Length > 0 ? r.Action + "\n" + r.Changes : r.Action),
        new("target", 13, 660, r => r.Target),
        new("method", 8, 780, r => r.Method),
        new("path", 17, 535, r => r.Path),
        new("status", 7, 0, r => r.Status),
        new("client", 13, 960, r => r.Client),
        new("actor", 9, 865, r => r.Actor),
        new("session", 12, 1250, r => r.ShortSession),
        new("playback", 12, 1370, r => r.ShortPlayback),
        new("request", 12, 1480, r => r.ShortRequest),
    ];

    private Column[] _shown = [];

    private void OnResultsWidth(object sender, SizeChangedEventArgs args)
    {
        if (_active && args.NewSize.Width > 0 && args.PreviousSize.Width != args.NewSize.Width)
        {
            ShowRows();
        }
    }

    private void ShowRows()
    {
        Column[] columns = ViewModel.Audit ? AuditColumns : ApplicationColumns;
        var shown = columns.Where(c => c.Minimum <= Results.ActualWidth).ToArray();
        if (!_shown.SequenceEqual(shown))
        {
            _shown = shown;
            Entries.Children.Clear();
            Headings.Child = Cells(null);
        }
        // Keep the existing buttons (and their focus) when the live stream prepends rows.
        var rows = ViewModel.Rows;
        var present = rows.Select(row => row.Entry).ToHashSet(ReferenceEqualityComparer.Instance);
        var children = Entries.Children;
        for (int i = children.Count - 1; i >= 0; i--)
        {
            if (children[i] is Button { Tag: LogRow previous } && !present.Contains(previous.Entry))
            {
                children.RemoveAt(i);
            }
        }
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (i < children.Count && children[i] is Button { Tag: LogRow existing } && ReferenceEquals(existing.Entry, row.Entry))
            {
                continue;
            }
            var button = new Button
            {
                Tag = row,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Style = (Style)Resources["AdminGhostButtonStyle"],
                Padding = new Thickness(12, 10, 12, 10),
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(0),
                BorderBrush = ColorFor("SiloBorderBrush"),
                Content = Cells(row),
            };
            AutomationProperties.SetName(button, ViewModel.Audit ? string.Join(" · ", row.Time, row.Action, row.Target, row.Status) : row.Label);
            button.Click += OnDetail;
            children.Insert(i, button);
        }
    }

    private Grid Cells(LogRow? row)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        foreach (var column in _shown)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(column.Width, GridUnitType.Star) });
            var cell = new TextBlock
            {
                Text = row is null ? AppText.Get($"web.admin.logs.columns.{column.Key}") : column.Value(row),
                Style = (Style)Resources[row is null ? "AdminColumnHeadingStyle" : "AdminCellStyle"],
            };
            if (row is not null)
            {
                if (column.Key is "message" or "actionChanges")
                {
                    cell.TextWrapping = TextWrapping.Wrap;
                    cell.MaxLines = 3;
                }
                if (column.Key is "time" or "path" or "session" or "playback" or "request" or "client")
                {
                    cell.Foreground = ColorFor("SiloMutedBrush");
                    cell.FlowDirection = FlowDirection.LeftToRight;
                    cell.FontFamily = new FontFamily("Consolas");
                    cell.FontSize = 12;
                }
                if (column.Key == "level")
                {
                    cell.Foreground = ColorFor(row.Entry.Level switch
                    {
                        "error" => "SiloDestructiveBrush",
                        "warn" => "SiloWarningBrush",
                        "info" => "SiloInfoBrush",
                        _ => "SiloMutedBrush",
                    });
                }
            }
            Grid.SetColumn(cell, grid.Children.Count);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private void OnDetail(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { Tag: LogRow row } button || !ViewModel.Active || _detail is not null)
        {
            return;
        }
        bool audit = ViewModel.Audit;
        var sheet = new AdminSideSheet(this, button, audit ? row.Action : row.Component, audit ? row.Time : row.Time + " · " + row.Level);
        _detail = sheet;
        var body = sheet.Body.Children;
        body.Add(Value(audit ? row.Changes : row.Message));
        var fields = new Grid { ColumnSpacing = 12, RowSpacing = 14 };
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        body.Add(fields);
        if (audit)
        {
            Field("columns.actor", row.Actor);
            Field("columns.target", row.Target);
        }
        Field("detail.status", row.Status);
        Field("detail.duration", row.Duration);
        Field("detail.method", row.Method);
        Field("detail.clientIp", row.Client);
        Field("detail.userId", row.User);
        Field("detail.node", row.Node);
        Field("detail.sessionId", row.Session);
        Field("detail.requestId", row.Request);
        Field("detail.playbackSession", row.Playback);
        if (row.Playback != "-")
        {
            var link = new HyperlinkButton
            {
                Content = AppText.Get("web.admin.logs.detail.viewPlaybackSessionLogs"),
                Padding = new Thickness(0),
            };
            link.Click += (_, _) =>
            {
                if (ViewModel.Active)
                {
                    sheet.Close();
                    PlaybackInput.Text = row.Playback;
                    AppTab.IsChecked = true;
                    QueueFilters(immediate: true);
                }
            };
            body.Add(link);
        }
        Block("path", row.Path);
        Block("attributes", row.Attributes);
        sheet.Closed += (_, _) => _detail = null;
        sheet.Show();

        void Field(string key, string text)
        {
            var cell = new StackPanel { Spacing = 5 };
            cell.Children.Add(new TextBlock
            {
                Style = (Style)Resources["AdminColumnHeadingStyle"],
                Text = AppText.Get($"web.admin.logs.{key}"),
            });
            cell.Children.Add(Value(text, mono: true));
            int index = fields.Children.Count;
            if (index % 2 == 0)
            {
                fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
            Grid.SetRow(cell, index / 2);
            Grid.SetColumn(cell, index % 2);
            fields.Children.Add(cell);
        }

        void Block(string key, string text)
        {
            if (text == "-")
            {
                return;
            }
            body.Add(new TextBlock { Text = AppText.Get($"web.admin.logs.detail.{key}"), FontSize = 14 });
            body.Add(new Border
            {
                FlowDirection = FlowDirection.LeftToRight,
                Child = Value(text, mono: true),
                Background = ColorFor("SiloSurfaceRaisedBrush"),
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(8),
            });
        }

        static TextBlock Value(string text, bool mono = false) => new()
        {
            Text = text,
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.Wrap,
            FontSize = mono ? 12 : 14,
            FontFamily = mono ? new FontFamily("Consolas") : (FontFamily)Application.Current.Resources["SiloFontRegular"],
        };
    }
}
