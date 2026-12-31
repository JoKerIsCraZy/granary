using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Granary.App.Views.Admin;

// The table of the web's DownloadsTab.tsx, and the lines its cells share with the playback history's.
public sealed partial class AdminInsightsView
{
    // Each column's share of the width, wide enough for its texts: started, file, account, app, sent, speed.
    private static readonly double[] DownloadWidths = [1.5, 1.6, 1.1, 1.4, 1.6, 1.4];

    // The history was read again for the filter: its new button takes the focus of the one that was pressed.
    private bool _focusDirectFilter;

    private void ShowDownloads(InsightReport report)
    {
        DownloadsTable.Children.Clear();
        if (report.Sections.FirstOrDefault(section => section.Downloads) is not { } section)
        {
            // The read failed; Error says so.
            return;
        }
        if (section.Rows.Length == 0)
        {
            DownloadsTable.Children.Add(List(section));
            return;
        }
        var rows = new StackPanel { MinWidth = 1000 };
        rows.Children.Add(Line([.. section.Headers!.Select(header => Label(header, 12, "Medium"))]));
        foreach (var row in section.Rows)
        {
            rows.Children.Add(Line([.. row.Stacked!.Select(cell => StackedCell(cell!, HorizontalAlignment.Left))]));
        }
        DownloadsTable.Children.Add(new ScrollViewer
        {
            Content = rows, HorizontalScrollMode = ScrollMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false,
        });

        static Grid Line(FrameworkElement[] cells)
        {
            var line = new Grid
            {
                ColumnSpacing = 16, Padding = new Thickness(4, 10, 4, 10),
                BorderBrush = Brush("Border"), BorderThickness = new Thickness(0, 0, 0, 1),
            };
            for (int i = 0; i < cells.Length; i++)
            {
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DownloadWidths[i], GridUnitType.Star) });
                Grid.SetColumn(cells[i], i);
                line.Children.Add(cells[i]);
            }
            return line;
        }
    }

    // Each line stays on one line and shows the rest in its tooltip, as the web's StackedCell truncates.
    private static StackPanel StackedCell(InsightCell cell, HorizontalAlignment side)
    {
        var lines = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        Add(cell.Main, 12, cell.IsName ? "Medium" : "Regular", "Foreground");
        foreach (string detail in cell.Details)
        {
            Add(detail, 11, "Regular", "Muted");
        }
        if (cell.Badge is { } badge)
        {
            var pill = Badge(badge);
            pill.HorizontalAlignment = side;
            lines.Children.Add(pill);
        }
        return lines;

        void Add(string text, double size, string font, string color)
        {
            var line = Label(text, size, font, color);
            line.TextWrapping = TextWrapping.NoWrap;
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            line.HorizontalAlignment = side;
            ToolTipService.SetToolTip(line, text);
            lines.Children.Add(line);
        }
    }

    // The Silo Direct button among the filters of the web's AdminPlaybackHistory.tsx. It reads the history again.
    private void AddDirectFilter(Panel content, string title, InsightHistoryFilter? history)
    {
        var filter = history ?? new InsightHistoryFilter(null, null, null, null);
        var button = new ToggleButton
        {
            Content = AppText.Get("web.player.routeBadge.siloDirect"), IsChecked = filter.SiloDirect, FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        string about = AppText.Get("web.player.routeBadge.siloDirectTitle");
        ToolTipService.SetToolTip(button, about);
        AutomationProperties.SetHelpText(button, about);
        button.Click += async (_, _) =>
        {
            _focusDirectFilter = true;
            await OpenAsync(title, null, filter with { SiloDirect = !filter.SiloDirect });
        };
        if (_focusDirectFilter)
        {
            _focusDirectFilter = false;
            button.Loaded += (_, _) => button.Focus(FocusState.Programmatic);
        }
        content.Children.Add(button);
    }
}
