using Granary.App.Controls;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;

namespace Granary.App.Views.Admin;

// Physical left-to-right coordinates follow LineChart.tsx and StackedColumnChart.tsx in every language.
public sealed partial class AdminInsightsView
{
    private const double TopInset = 6;

    private static ReadingRow HitArea(double width, double height) => new()
    {
        Width = width, Height = height, VerticalContentAlignment = VerticalAlignment.Stretch,
        Content = new Border { Background = Brush("HitArea") },
    };

    private static void Place(Canvas canvas, FrameworkElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        canvas.Children.Add(element);
    }

    private static void DrawPlot(Canvas canvas, InsightPlot plot, double width, double height)
    {
        canvas.Children.Clear();
        bool histogram = plot.Kind == InsightPlotKind.Histogram;
        var ticks = plot.Ticks;
        double maximum = ticks.Length > 0 ? ticks[^1] : plot.Maximum;
        if (maximum <= 0)
        {
            maximum = 1;
        }
        double left = plot.Lines ? 48 : histogram ? 36 : 0;
        var labels = ticks.Select(t => Label(plot.Format(t, tick: true), histogram ? 11 : 10)).ToArray();
        foreach (var label in labels)
        {
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            left = Math.Max(left, label.DesiredSize.Width + 8);
        }
        double inner = width - left - (histogram ? 8 : 0);
        if (inner < 1)
        {
            return;
        }
        for (int i = 0; i < ticks.Length; i++)
        {
            double y = TopInset + (1 - ticks[i] / maximum) * height;
            var guide = new Line
            {
                X1 = left, X2 = left + inner, Y1 = y, Y2 = y, StrokeThickness = 1,
                Stroke = Brush("Border"), Opacity = ticks[i] == 0 ? 0.9 : 0.5,
            };
            if (histogram && ticks[i] > 0)
            {
                guide.StrokeDashArray = new DoubleCollection { 4, 3 };
            }
            canvas.Children.Add(guide);
            var label = labels[i];
            Place(canvas, label, left - label.DesiredSize.Width - 8, y - label.DesiredSize.Height / 2);
        }

        var marks = new Canvas { Width = inner, Height = height };
        var reading = new Canvas { Width = inner, Height = height, IsHitTestVisible = false };
        Place(canvas, marks, left, TopInset);
        Place(canvas, reading, left, TopInset);
        if (plot.Lines)
        {
            DrawLines(marks, reading, plot, maximum);
        }
        else
        {
            DrawColumns(marks, reading, plot, maximum);
        }
        DrawTicks(canvas, plot, left, inner, height);
    }

    private static void DrawTicks(Canvas canvas, InsightPlot plot, double left, double width, double height)
    {
        bool histogram = plot.Kind == InsightPlotKind.Histogram;
        double previous = -1;
        var indexes = plot.TickIndexes(width);
        // A single day is drawn in the middle of a line chart. Both window edges still name it.
        if (plot.Lines && indexes.Length == 1)
        {
            indexes = [0, 0];
        }
        for (int tick = 0; tick < indexes.Length; tick++)
        {
            int i = indexes[tick];
            var point = plot.Points[i];
            var label = Label(point.Tick ?? point.Title, histogram && width >= 460 ? 11 : 10);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.MaxWidth = plot.Lines ? Math.Max(0, width / 2 - 2) : width;
            label.Measure(new Size(label.MaxWidth, double.PositiveInfinity));
            double ratio = plot.Lines ? tick : plot.Ratio(i);
            double anchor = !histogram && ratio < 0.1 ? 0 : !histogram && ratio > 0.9 ? 1 : 0.5;
            double x = Math.Clamp(width * ratio - label.DesiredSize.Width * anchor, 0, Math.Max(0, width - label.DesiredSize.Width));
            if (x >= previous)
            {
                Place(canvas, label, left + x, TopInset + height + 6);
                previous = x + label.DesiredSize.Width + 2;
            }
        }
    }

    private static void DrawColumns(Canvas marks, Canvas reading, InsightPlot plot, double maximum)
    {
        double width = marks.Width;
        double height = marks.Height;
        bool histogram = plot.Kind == InsightPlotKind.Histogram;
        int count = plot.Points.Length;
        double gap = histogram ? 0 : Math.Min(2, width / count / 3);
        double stride = (width + gap) / count;
        double slot = stride - gap;
        double bar = histogram ? Math.Max(0.65 * slot, slot - Math.Clamp(0.0115 * width, 3, 18)) : Math.Min(24, slot);
        var hits = new ReadingRow[count];
        for (int i = 0; i < count; i++)
        {
            int index = i;
            double x = i * stride;
            var segments = plot.Column(i, height, maximum);
            foreach (var segment in segments)
            {
                var rect = new Border
                {
                    Width = bar, Height = segment.Height, Background = PlotBrush(plot, segment.Series),
                    Opacity = plot.Highlighted?[segment.Series] == false ? 0.45 : 1,
                    CornerRadius = segment == segments[^1] ? new CornerRadius(4, 4, 0, 0) : default,
                };
                Place(marks, rect, x + (slot - bar) / 2, segment.Top);
            }

            var point = plot.Points[i];
            var hit = HitArea(slot, height);
            AutomationProperties.SetName(hit, AppText.Get("web.admin.dashboard.chart.columnReading",
                ("bucket", point.Title), ("value", plot.Format(point.Total))));
            void ShowReading()
            {
                reading.Children.Clear();
                Place(reading, new Border
                {
                    Width = slot, Height = height, CornerRadius = new CornerRadius(3), Background = Brush("Foreground"), Opacity = 0.05,
                }, x, 0);
                ShowTooltip(reading, plot, index);
            }
            hit.PointerEntered += (_, _) => ShowReading();
            hit.GotFocus += (_, _) => ShowReading();
            hit.PointerExited += (_, _) => reading.Children.Clear();
            hit.LostFocus += (_, _) => reading.Children.Clear();
            hit.KeyDown += (_, e) =>
            {
                if (e.Key is VirtualKey.Left or VirtualKey.Right)
                {
                    hits[Math.Clamp(index + (e.Key == VirtualKey.Left ? -1 : 1), 0, count - 1)].Focus(FocusState.Keyboard);
                    e.Handled = true;
                }
            };
            Place(marks, hit, x, 0);
            hits[i] = hit;
        }
        Place(marks, new Border { Width = width, Height = 1, Background = Brush("Border"), IsHitTestVisible = false }, 0, height - 1);
    }

    // Draw each contiguous run separately. A gap in server measurements must break both line and fill.
    private static void DrawLines(Canvas marks, Canvas reading, InsightPlot plot, double maximum)
    {
        bool stacked = plot.Kind == InsightPlotKind.Stacked;
        int first = stacked ? 1 : 0;
        var strokes = new Canvas { Width = marks.Width, Height = marks.Height, IsHitTestVisible = false };
        Point Position(int index, int series) => new(plot.Ratio(index) * marks.Width,
            (1 - Math.Clamp(plot.Level(index, series) / maximum, 0, 1)) * marks.Height);
        for (int start = 0; start < plot.Points.Length;)
        {
            if (plot.Points[start].Missing)
            {
                start++;
                continue;
            }
            int end = start + 1;
            while (end < plot.Points.Length && !plot.Points[end].Missing)
            {
                end++;
            }
            for (int s = first; s < plot.Legend.Length; s++)
            {
                var color = PlotBrush(plot, s);
                if (end == start + 1)
                {
                    var p = Position(start, s);
                    Place(strokes, new Ellipse { Width = 3, Height = 3, Fill = color }, p.X - 1.5, p.Y - 1.5);
                    continue;
                }
                var line = new Polyline
                {
                    Points = new PointCollection(),
                    Stroke = color, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                };
                var area = stacked || s == first ? new Polygon { Points = new PointCollection(), Fill = color, Opacity = 0.12 } : null;
                for (int i = start; i < end; i++)
                {
                    var p = Position(i, s);
                    line.Points.Add(p);
                    area?.Points.Add(p);
                }
                if (area is not null)
                {
                    if (s == first)
                    {
                        area.Points.Add(new Point(line.Points[^1].X, marks.Height));
                        area.Points.Add(new Point(line.Points[0].X, marks.Height));
                    }
                    else
                    {
                        for (int i = end - 1; i >= start; i--)
                        {
                            area.Points.Add(Position(i, s - 1));
                        }
                    }
                    marks.Children.Add(area);
                }
                strokes.Children.Add(line);
            }
            start = end;
        }
        marks.Children.Add(strokes);

        var hit = HitArea(marks.Width, marks.Height);
        string name = AppText.Get("web.admin.dashboard.chart.inspectSamples", ("chart", plot.Name ?? plot.Label));
        AutomationProperties.SetName(hit, name);
        int? current = null;
        void Inspect(int? index)
        {
            if (current == index)
            {
                return;
            }
            current = index;
            reading.Children.Clear();
            if (index is not { } sample)
            {
                AutomationProperties.SetName(hit, name);
                return;
            }
            Place(reading, new Border { Width = 1, Height = marks.Height, Background = Brush("Border") }, plot.Ratio(sample) * marks.Width, 0);
            for (int s = first; s < (stacked ? plot.Legend.Length : 1); s++)
            {
                var position = Position(sample, s);
                var dot = new Ellipse { Width = 12, Height = 12, StrokeThickness = 2, Stroke = Brush("SurfaceRaised"), Fill = PlotBrush(plot, s) };
                Place(reading, dot, position.X - 6, position.Y - 6);
            }
            var rows = ShowTooltip(reading, plot, sample);
            string values = string.Join(", ", rows.Select(row => $"{row.Label} {row.Value}"));
            AutomationProperties.SetName(hit, $"{plot.Points[sample].Title}, {values}");
        }
        hit.PointerMoved += (_, e) => Inspect(plot.Nearest(e.GetCurrentPoint(hit).Position.X / marks.Width));
        hit.PointerExited += (_, _) => Inspect(null);
        hit.LostFocus += (_, _) => Inspect(null);
        hit.KeyDown += (_, e) =>
        {
            if (e.Key is VirtualKey.Left or VirtualKey.Right)
            {
                Inspect(plot.Step(current, e.Key == VirtualKey.Left ? -1 : 1));
                e.Handled = true;
            }
        };
        marks.Children.Add(hit);
    }
}
