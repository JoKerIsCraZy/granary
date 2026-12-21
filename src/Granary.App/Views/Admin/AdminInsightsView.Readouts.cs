using Granary.App.Controls;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;

namespace Granary.App.Views.Admin;

public sealed partial class AdminInsightsView
{
    // chartChrome.tsx: the same readout for pointer and keyboard, kept inside the plot at both ends.
    private static InsightReadout[] ShowTooltip(Canvas canvas, InsightPlot plot, int index)
    {
        var rows = plot.Readout(index);
        var card = ReadoutCard(plot.Points[index].Title, rows, plot);
        card.MaxWidth = canvas.Width;
        card.Measure(new Size(canvas.Width, double.PositiveInfinity));
        double ratio = plot.Ratio(index);
        double shift = ratio < 0.15 ? 0 : ratio > 0.85 ? 1 : 0.5;
        double x = ratio * canvas.Width - shift * card.DesiredSize.Width;
        Place(canvas, card, Math.Clamp(x, 0, Math.Max(0, canvas.Width - card.DesiredSize.Width)), 0);
        return rows;
    }

    private static Border ReadoutCard(string title, InsightReadout[] rows, InsightPlot? plot = null)
    {
        var body = new StackPanel { Spacing = 2 };
        var heading = Label(title, 10);
        heading.Margin = new Thickness(0, 0, 0, 2);
        body.Children.Add(heading);
        foreach (var row in rows)
        {
            var line = new Grid { ColumnSpacing = 8 };
            if (row.Series is { } series && plot is not null)
            {
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                line.Children.Add(KeyMark(PlotBrush(plot, series), true));
            }
            else if (plot is { Lines: false })
            {
                line.BorderBrush = Brush("Border");
                line.BorderThickness = new Thickness(0, 1, 0, 0);
                line.Padding = new Thickness(0, 4, 0, 0);
                line.Margin = new Thickness(0, 2, 0, 0);
            }
            var name = Label(row.Label, 11);
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(name, line.ColumnDefinitions.Count);
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.Children.Add(name);
            var value = Label(row.Value, 11, "SemiBold", "Foreground");
            Grid.SetColumn(value, line.ColumnDefinitions.Count);
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(value);
            body.Children.Add(line);
        }
        return new Border
        {
            Child = body, Background = new SolidColorBrush(Color.FromArgb(242, 0x18, 0x18, 0x1C)),
            BorderBrush = Brush("Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6), IsHitTestVisible = false,
        };
    }

    private static Brush HeatColor(int level) => level switch
    {
        0 => Tint(Brush("Surface"), 89),
        1 => Tint(Series(0), 102),
        2 => Tint(Series(0), 179),
        3 => Series(0),
        // ViewingHeatmap mixes 45% of --chart-1 with the dark theme's white contrast boost.
        _ => new SolidColorBrush(Color.FromArgb(255, 0xB7, 0xC0, 0xF7)),
    };

    private static FrameworkElement Heatmap(InsightRow[] rows, bool compact = false)
    {
        var panel = new StackPanel { Spacing = compact ? 8 : 12 };
        var host = new Grid { FlowDirection = FlowDirection.LeftToRight };
        var grid = new Grid { ColumnSpacing = 4, RowSpacing = compact ? 2 : 4, MinWidth = 440 };
        var viewer = new ScrollViewer
        {
            Content = grid, HorizontalScrollMode = ScrollMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, ZoomMode = ZoomMode.Disabled, IsTabStop = false,
        };
        // The overlay sits outside the horizontal scroller, so the readout survives at both edges.
        var overlay = new Canvas { IsHitTestVisible = false };
        host.Children.Add(viewer);
        host.Children.Add(overlay);
        // A horizontal ScrollViewer measures its content with unbounded width. Fill all of a wider card.
        host.SizeChanged += (_, e) => grid.Width = Math.Max(grid.MinWidth, e.NewSize.Width);
        panel.Children.Add(host);
        AutomationProperties.SetName(grid, Text("activity.heatmap.title"));
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
        for (int h = 0; h < 24; h++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            if (h % 6 == 0)
            {
                var hour = Label(rows[0].Hours![h].Hour, 10);
                hour.TextWrapping = TextWrapping.NoWrap;
                hour.TextAlignment = TextAlignment.Center;
                hour.Margin = new Thickness(-20, 0, -20, 0);
                Grid.SetColumn(hour, h + 1);
                grid.Children.Add(hour);
            }
        }

        var cells = new ReadingRow[rows.Length * 24];
        int active = 0;
        void MoveTo(int next, FocusState state)
        {
            cells[next].IsTabStop = true;
            cells[next].Focus(state);
            if (next != active)
            {
                cells[active].IsTabStop = false;
                active = next;
            }
        }
        for (int d = 0; d < rows.Length; d++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(compact ? 16 : 20) });
            var row = rows[d];
            var day = Label(row.Label, 11, "Medium");
            day.TextAlignment = TextAlignment.Right;
            day.Margin = new Thickness(0, 0, 4, 0);
            Grid.SetRow(day, d + 1);
            grid.Children.Add(day);
            for (int h = 0; h < 24; h++)
            {
                int index = d * 24 + h;
                var hour = row.Hours![h];
                string plays = row.Cells[h];
                var tile = new Border
                {
                    CornerRadius = new CornerRadius(4), Background = HeatColor(hour.Level),
                    BorderBrush = Brush("HitArea"), BorderThickness = new Thickness(2),
                };
                var cell = new ReadingRow
                {
                    Content = tile, IsTabStop = index == active, VerticalContentAlignment = VerticalAlignment.Stretch,
                };
                cells[index] = cell;
                AutomationProperties.SetName(cell, hour.Description);
                void Inspect()
                {
                    tile.BorderBrush = Brush("Foreground");
                    overlay.Children.Clear();
                    var card = ReadoutCard($"{row.Label} · {hour.Hour}",
                        [new(Text("activity.kpi.plays"), plays, null), new(Text("activity.kpi.watchTime"), hour.WatchTime, null)]);
                    card.MaxWidth = host.ActualWidth;
                    card.Measure(new Size(host.ActualWidth, double.PositiveInfinity));
                    var center = cell.TransformToVisual(overlay).TransformPoint(new Point(cell.ActualWidth / 2, 0));
                    double x = Math.Clamp(center.X - card.DesiredSize.Width / 2, 0, Math.Max(0, host.ActualWidth - card.DesiredSize.Width));
                    double y = center.Y - card.DesiredSize.Height - 4;
                    Place(overlay, card, x, y < 0 ? center.Y + cell.ActualHeight + 4 : y);
                }
                void Dismiss()
                {
                    tile.BorderBrush = Brush("HitArea");
                    overlay.Children.Clear();
                }
                cell.PointerEntered += (_, _) => Inspect();
                cell.PointerExited += (_, _) => Dismiss();
                cell.GotFocus += (_, _) => Inspect();
                cell.LostFocus += (_, _) => Dismiss();
                cell.Tapped += (_, _) => MoveTo(index, FocusState.Pointer);
                cell.KeyDown += (_, e) =>
                {
                    bool control = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
                    int start = index / 24 * 24;
                    int next = e.Key switch
                    {
                        VirtualKey.Right => Math.Min(start + 23, index + 1),
                        VirtualKey.Left => Math.Max(start, index - 1),
                        VirtualKey.Down => index + 24 < cells.Length ? index + 24 : index,
                        VirtualKey.Up => index >= 24 ? index - 24 : index,
                        VirtualKey.Home => control ? 0 : start,
                        VirtualKey.End => control ? cells.Length - 1 : start + 23,
                        _ => -1,
                    };
                    if (next >= 0)
                    {
                        e.Handled = true;
                        MoveTo(next, FocusState.Keyboard);
                    }
                };
                Grid.SetColumn(cell, h + 1);
                Grid.SetRow(cell, d + 1);
                grid.Children.Add(cell);
            }
        }
        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        legend.Children.Add(Label(Text("activity.heatmap.less"), 11));
        for (int level = 0; level < 5; level++)
        {
            legend.Children.Add(new Border { Background = HeatColor(level), Width = 12, Height = 12, CornerRadius = new CornerRadius(3) });
        }
        legend.Children.Add(Label(Text("activity.heatmap.more"), 11));
        panel.Children.Add(legend);
        return panel;
    }
}
