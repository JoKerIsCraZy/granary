using Granary.App.Controls;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Views.Admin;

public sealed partial class AdminInsightsView
{
    // Keep the user's view while the report refreshes. The split reappears when the selected metric supports it.
    private readonly Dictionary<string, (int Metric, int Split)> _chartChoices = new(StringComparer.Ordinal);

    private static SolidColorBrush Series(int index) => new(index switch
    {
        < 0 => ((SolidColorBrush)Brush("Muted")).Color,
        < 3 => PlaybackChart.SeriesColors[index],
        3 => Color.FromArgb(255, 0xC2, 0x57, 0x8F),
        _ => Color.FromArgb(255, 0x3F, 0x97, 0xCF),
    });

    private static Brush PlotBrush(InsightPlot plot, int index) => plot.Kind == InsightPlotKind.Histogram
        ? AdminProblemsView.SeriesBrush(index) : Series(plot.Colors?[index] ?? index);

    // WidgetViewToggle.tsx uses compact, independently focusable segments. Exactly one stays pressed.
    private static Border ChartToggle(IReadOnlyList<string> labels, int selected, Action<int> change, string[]? names = null)
    {
        selected = Math.Clamp(selected, 0, Math.Max(0, labels.Count - 1));
        var group = new WrapPanel { HorizontalSpacing = 2, VerticalSpacing = 2 };
        foreach (string state in new[] { "", "PointerOver", "Pressed" })
        {
            group.Resources["ToggleButtonBackgroundChecked" + state] = Brush(state == "" ? "PrimaryTint15" : "PrimaryTint20");
            group.Resources["ToggleButtonBorderBrushChecked" + state] = Brush("PrimaryTint40");
            group.Resources["ToggleButtonForegroundChecked" + state] = Brush("Foreground");
        }
        for (int i = 0; i < labels.Count; i++)
        {
            int index = i;
            var button = new ToggleButton
            {
                IsChecked = i == selected, Content = labels[i], CornerRadius = new CornerRadius(14),
                MinHeight = 20, MinWidth = 0, Padding = new Thickness(6, 2, 6, 2), BorderThickness = new Thickness(1),
                BorderBrush = Brush("HitArea"), Background = Brush("HitArea"), Foreground = Brush("Muted"),
                FontFamily = (FontFamily)Application.Current.Resources["SiloFontSemiBold"],
                FontWeight = FontWeights.SemiBold, FontSize = 10,
            };
            AutomationProperties.SetName(button, names?[index] ?? labels[index]);
            button.Click += (_, _) =>
            {
                button.IsChecked = true;
                if (selected == index)
                {
                    return;
                }
                ((ToggleButton)group.Children[selected]).IsChecked = false;
                selected = index;
                change(index);
            };
            group.Children.Add(button);
        }
        return new Border
        {
            Child = group, Padding = new Thickness(2), Background = Brush("Surface"),
            CornerRadius = new CornerRadius(16), BorderBrush = Brush("Border"), BorderThickness = new Thickness(1),
        };
    }

    private void AddChart(StackPanel parent, InsightPlot[] plots, Microsoft.UI.Xaml.Controls.Panel actions)
    {
        var content = new StackPanel { Spacing = 12 };
        parent.Children.Add(content);
        if (plots.Length == 1)
        {
            content.Children.Add(PlotContent(plots[0]));
            return;
        }

        string key = plots[0].Name ?? plots[0].Label;
        var choices = plots.GroupBy(p => p.Label).Select(g => g.ToArray()).ToArray();
        var (metric, split) = _chartChoices.GetValueOrDefault(key);
        metric = Math.Clamp(metric, 0, choices.Length - 1);
        var splits = choices.MaxBy(group => group.Length)!;
        Border? switchSplit = null;
        void Select()
        {
            var group = choices[metric];
            if (switchSplit is not null)
            {
                switchSplit.Visibility = Show(group.Length > 1);
            }
            _chartChoices[key] = (metric, split);
            var active = group[Math.Min(group.Length - 1, split)];
            content.Children.Clear();
            if (active.Notice is { } notice)
            {
                var banner = new Grid
                {
                    BorderThickness = new Thickness(1), BorderBrush = Brush("Border"), Background = Brush("Surface"),
                    Padding = new Thickness(14, 10, 14, 10), CornerRadius = new CornerRadius(12), ColumnSpacing = 10,
                };
                banner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                banner.ColumnDefinitions.Add(new ColumnDefinition());
                banner.Children.Add(new FontIcon { Glyph = "\uE946", FontSize = 14, Foreground = Brush("Muted") });
                var message = Label(notice);
                Grid.SetColumn(message, 1);
                banner.Children.Add(message);
                content.Children.Add(banner);
            }
            content.Children.Add(PlotContent(active));
        }
        actions.Children.Add(ChartToggle([.. choices.Select(group => group[0].Label)], metric, index =>
        {
            metric = index;
            Select();
        }, [.. choices.Select(group => group[0].ToggleName ?? group[0].Label)]));
        if (splits.Length > 1)
        {
            switchSplit = ChartToggle([.. splits.Select(p => p.Split ?? "")], split, index =>
            {
                split = index;
                Select();
            });
            actions.Children.Add(switchSplit);
        }
        Select();
    }

    // ProblemDistribution.tsx supplies its own clickable legend and count below the histogram.
    public static FrameworkElement ProblemHistogram(ProblemChart chart)
    {
        bool selected = chart.Legend.Any(s => s.Selected);
        return PlotContent(new("", [.. chart.Legend.Select(s => s.Label)],
            [.. chart.Buckets.Select(b => new InsightPoint(b.Label, b.Values, Tick: b.Tick))], InsightPlotKind.Histogram)
        {
            Name = Text(chart.List == ProblemList.Problems ? "problems.recentProblems" : "problems.refusedStarts"),
            Highlighted = selected ? [.. chart.Legend.Select(s => s.Selected)] : null,
            Height = 126,
        });
    }

    private static FrameworkElement ChartPlaceholder(string? message)
    {
        var empty = Label(message ?? Text("activity.volume.empty"), 14);
        empty.TextAlignment = TextAlignment.Center;
        return new Border { MinHeight = 160, Child = empty };
    }

    private static FrameworkElement PlotContent(InsightPlot plot)
    {
        if (plot.IsEmpty)
        {
            return ChartPlaceholder(plot.Empty);
        }

        var panel = new StackPanel { Spacing = plot.Lines ? 6 : 10, FlowDirection = FlowDirection.LeftToRight };
        bool stacked = plot.Kind == InsightPlotKind.Stacked;
        int first = stacked ? 1 : 0;
        if (plot.Legend.Length - first > 1 && plot.Kind != InsightPlotKind.Histogram)
        {
            var legend = new WrapPanel { HorizontalSpacing = 12, VerticalSpacing = 4, Margin = new Thickness(plot.Lines ? 48 : 0, 0, 0, 0) };
            for (int i = first; i < plot.Legend.Length; i++)
            {
                int index = stacked ? plot.Legend.Length - i : i;
                var entry = new Grid { ColumnSpacing = 6 };
                entry.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                entry.ColumnDefinitions.Add(new ColumnDefinition());
                entry.Children.Add(KeyMark(PlotBrush(plot, index), plot.Lines));
                var text = Label(plot.Legend[index], 11);
                Grid.SetColumn(text, 1);
                entry.Children.Add(text);
                legend.Children.Add(entry);
            }
            panel.Children.Add(legend);
        }
        var canvas = new Canvas { Height = plot.Height + 26 };
        AutomationProperties.SetName(canvas, plot.Name ?? plot.Label);
        canvas.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width > 0 && e.NewSize.Width != e.PreviousSize.Width)
            {
                double height = plot.Kind == InsightPlotKind.Histogram ? Math.Clamp(e.NewSize.Width * 0.13, 126, 172) : plot.Height;
                canvas.Height = height + 26;
                DrawPlot(canvas, plot, e.NewSize.Width, height);
            }
        };
        panel.Children.Add(canvas);
        return panel;
    }

    private static Border KeyMark(Brush color, bool line) => new()
    {
        Width = line ? 12 : 8, Height = line ? 2 : 8, Background = color,
        CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center,
    };
}
