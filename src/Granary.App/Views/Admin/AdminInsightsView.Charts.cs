using Granary.App.Controls;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Granary.App.Views.Admin;

// As the web's line chart and stacked columns. Draw at the available width, including after resizing the window.
public sealed partial class AdminInsightsView
{
    private static SolidColorBrush Series(int index) => new(index switch
    {
        < 3 => PlaybackChart.SeriesColors[index],
        3 => Color.FromArgb(255, 173, 101, 207),
        4 => Color.FromArgb(255, 214, 89, 116),
        _ => PlaybackChart.SeriesColors[index % 3],
    });

    private void AddChart(StackPanel parent, InsightPlot[] plots)
    {
        var chart = new Canvas { Height = 192 };
        var legend = new WrapPanel { HorizontalSpacing = 16 };
        var axis = new Grid();
        var first = Label("", 11);
        var last = Label("", 11);
        last.HorizontalAlignment = HorizontalAlignment.Right;
        axis.Children.Add(first);
        axis.Children.Add(last);
        var plot = plots[0];
        void Select(InsightPlot next)
        {
            plot = next;
            first.Text = plot.Points.FirstOrDefault()?.Label ?? "";
            last.Text = plot.Points.Length > 1 ? plot.Points[^1].Label : "";
            legend.Children.Clear();
            for (int i = 0; i < plot.Legend.Length; i++)
            {
                var key = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                key.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(3), Background = Series(i) });
                key.Children.Add(Label(plot.Legend[i], 11));
                legend.Children.Add(key);
            }
            Plot(chart, plot);
        }
        if (plots.Length > 1)
        {
            var select = new ComboBox
            {
                Style = (Style)Resources["SiloSettingsComboBoxStyle"],
                ItemsSource = plots.Select(p => p.Label).ToArray(),
                SelectedIndex = 0,
                HorizontalAlignment = HorizontalAlignment.Right,
                FontSize = 12,
            };
            AutomationProperties.SetName(select, plots[0].Label);
            select.SelectionChanged += (_, _) =>
            {
                if (select.SelectedIndex >= 0)
                {
                    Select(plots[select.SelectedIndex]);
                }
            };
            parent.Children.Add(select);
        }
        chart.SizeChanged += (_, _) => Plot(chart, plot);
        parent.Children.Add(chart);
        parent.Children.Add(axis);
        parent.Children.Add(legend);
        Select(plot);
    }

    private static void Plot(Canvas chart, InsightPlot plot)
    {
        chart.Children.Clear();
        double width = chart.ActualWidth;
        if (width < 1)
        {
            return;
        }
        const double height = 180;
        var points = plot.Points;
        if (points.Length == 0)
        {
            var empty = Label(Text("activity.volume.empty"));
            empty.TextAlignment = TextAlignment.Center;
            empty.Width = width;
            Canvas.SetTop(empty, height / 2);
            chart.Children.Add(empty);
            return;
        }
        double maximum = points.Max(p => plot.Lines ? p.Values.Max() : p.Values.Sum());
        double scale = maximum > 0 ? height / maximum : 0;
        double slot = width / points.Length;
        double bar = Math.Max(0.5, Math.Min(28, slot * 0.8));
        for (int i = 0; i <= 4; i++)
        {
            var guide = new Border { Width = width, Height = 1, Background = Brush("Border"), Opacity = 0.65 };
            Canvas.SetTop(guide, 8 + i * height / 4);
            chart.Children.Add(guide);
        }
        for (int s = 0; s < plot.Legend.Length; s++)
        {
            var color = Series(s);
            var line = new Polyline { Stroke = color, StrokeThickness = 2, IsHitTestVisible = false };
            for (int i = 0; i < points.Length; i++)
            {
                double x = (i + 0.5) * slot;
                var values = points[i].Values;
                double h = Math.Max(0, values[s] * scale);
                if (plot.Lines)
                {
                    line.Points.Add(new Point(x, 8 + height - h));
                    if (points.Length <= 40)
                    {
                        var dot = new Ellipse { Width = 6, Height = 6, Fill = color };
                        Canvas.SetLeft(dot, x - 3);
                        Canvas.SetTop(dot, 5 + height - h);
                        chart.Children.Add(dot);
                    }
                }
                else if (h > 0)
                {
                    var block = new Border { Width = bar, Height = Math.Max(1, h - 1), Background = color, CornerRadius = new CornerRadius(2) };
                    Canvas.SetLeft(block, x - bar / 2);
                    Canvas.SetTop(block, 8 + height - values.Take(s + 1).Sum() * scale);
                    chart.Children.Add(block);
                }
            }
            if (plot.Lines)
            {
                chart.Children.Add(line);
            }
        }
        for (int i = 0; i < points.Length; i++)
        {
            var point = points[i];
            var hit = new Border { Width = slot, Height = chart.Height, Background = Brush("HitArea") };
            string label = point.Label + "\n" + string.Join("\n", plot.Legend.Select((name, s) => name + "   " + NumberText.Grouped(point.Values[s], 0, 2)));
            AutomationProperties.SetName(hit, label);
            ToolTipService.SetToolTip(hit, label);
            Canvas.SetLeft(hit, slot * i);
            chart.Children.Add(hit);
        }
    }

    private static Grid Heatmap(InsightRow[] rows)
    {
        var grid = new Grid { ColumnSpacing = 3, RowSpacing = 3 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int h = 0; h < 24; h++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            if (h % 3 == 0)
            {
                var tick = Label(NumberText.Digits(h), 11);
                Grid.SetColumn(tick, h + 1);
                grid.Children.Add(tick);
            }
        }
        double maximum = Math.Max(1, rows.SelectMany(r => r.Values ?? []).Max());
        foreach (var row in rows)
        {
            int index = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            var day = Label(row.Label, 11);
            Grid.SetRow(day, index);
            grid.Children.Add(day);
            for (int h = 0; h < row.Cells.Length; h++)
            {
                var tile = new Border
                {
                    CornerRadius = new CornerRadius(3),
                    Background = Series(0),
                    Opacity = 0.1 + 0.9 * (row.Values?[h] ?? 0) / maximum,
                };
                string hint = $"{row.Label}  {NumberText.Digits(h)}:00  ·  {row.Cells[h]}";
                ToolTipService.SetToolTip(tile, hint);
                AutomationProperties.SetName(tile, hint);
                Grid.SetRow(tile, index);
                Grid.SetColumn(tile, h + 1);
                grid.Children.Add(tile);
            }
        }
        return grid;
    }
}
