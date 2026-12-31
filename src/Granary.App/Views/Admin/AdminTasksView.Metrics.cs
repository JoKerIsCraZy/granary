using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

public sealed partial class AdminTasksView
{
    /// <summary>The five readings in AdminTasks.tsx and the first three reasons for the backlog.</summary>
    public static UIElement? MetricsSummary(TaskMetrics? metrics)
    {
        if (metrics is null)
        {
            return null;
        }
        var box = new StackPanel { Spacing = 12 };
        box.Children.Add(Measures(metrics, compact: true));
        if (metrics.ReasonCounts?.Count > 0)
        {
            box.Children.Add(Reasons(metrics, 3));
        }
        return box;
    }

    /// <summary>Queue health, as AdminTaskDetail.tsx. Only the safe categories leave the API layer.</summary>
    public static UIElement? MetricsReport(TaskMetrics? metrics)
    {
        if (metrics is null)
        {
            return null;
        }
        var box = new StackPanel { Spacing = 16 };
        box.Children.Add(Measures(metrics, compact: false));
        var pair = new ColumnsPanel { MaxColumns = 2, MinColumnWidth = 335, Spacing = 16 };
        var reasons = new StackPanel { Spacing = 12 };
        reasons.Children.Add(Line(AppText.Get("web.admin.tasks.detail.reasonBreakdown")));
        reasons.Children.Add(Reasons(metrics, int.MaxValue));
        var buckets = new ColumnsPanel { MaxColumns = 3, MinColumnWidth = 104, Spacing = 8 };
        foreach (var bucket in metrics.AttemptBuckets ?? [])
        {
            var tile = new StackPanel { Spacing = 4 };
            tile.Children.Add(Line(AppText.Get("web.admin.tasks.detail.attemptBucket", "range", bucket.Label), 12, muted: true));
            tile.Children.Add(Line(AdminText.Count(bucket.Count), 18));
            buckets.Children.Add(Card(tile, raised: true));
        }
        reasons.Children.Add(buckets);
        pair.Children.Add(Card(reasons));
        var errors = new StackPanel { Spacing = 12 };
        errors.Children.Add(Line(AppText.Get("web.admin.tasks.detail.recentErrors")));
        if (metrics.RecentErrors is not { Count: > 0 })
        {
            errors.Children.Add(Line(AppText.Get("web.admin.tasks.detail.noRecentErrors"), muted: true));
        }
        foreach (var sample in metrics.RecentErrors ?? [])
        {
            var row = new StackPanel { Spacing = 4 };
            row.Children.Add(Line(TaskWords.Sample(sample)));
            string attempts = AppText.Get("web.admin.tasks.detail.recentErrorAttempts",
                ("type", TaskWords.ItemType(sample.Type)), ("count", sample.AttemptCount), ("count_text", AdminText.Count(sample.AttemptCount)));
            row.Children.Add(Line(attempts + "  ·  " + TaskWords.At(sample.LastAttemptAt), 12, muted: true));
            row.Children.Add(Line(AppText.Get("web.admin.tasks.detail.refreshFailed"), 12));
            errors.Children.Add(Card(row, raised: true));
        }
        pair.Children.Add(Card(errors));
        box.Children.Add(pair);
        var samples = new StackPanel { Spacing = 12 };
        samples.Children.Add(Line(AppText.Get("web.admin.tasks.detail.dueSamples")));
        samples.Children.Add(SampleRow(true, AppText.Get("web.admin.tasks.detail.columns.item"),
            AppText.Get("web.admin.tasks.detail.columns.nextRefresh"), AppText.Get("web.admin.tasks.detail.columns.attempts"),
            AppText.Get("web.admin.tasks.detail.columns.lastAttempt")));
        if (metrics.DueSamples is not { Count: > 0 })
        {
            samples.Children.Add(Line(AppText.Get("web.admin.tasks.detail.noDueItems"), muted: true));
        }
        foreach (var sample in metrics.DueSamples ?? [])
        {
            samples.Children.Add(SampleRow(false, TaskWords.Sample(sample), TaskWords.At(sample.NextRefreshAt),
                AdminText.Count(sample.AttemptCount), TaskWords.At(sample.LastAttemptAt)));
        }
        box.Children.Add(Card(samples));
        return box;
    }

    private static Grid SampleRow(bool heading, params string[] values)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        for (int i = 0; i < values.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(i == 0 ? 3 : i == 2 ? 1 : 2, GridUnitType.Star) });
            var text = Line(values[i], heading ? 12 : 14, heading);
            Grid.SetColumn(text, i);
            grid.Children.Add(text);
        }
        return grid;
    }

    private static ColumnsPanel Measures(TaskMetrics metrics, bool compact)
    {
        var tiles = new ColumnsPanel { MinColumnWidth = compact ? 115 : 166, MaxColumns = 5, Spacing = 12 };
        foreach (var (title, value) in TaskWords.Measures(metrics))
        {
            var contents = new StackPanel { Spacing = compact ? 3 : 8 };
            contents.Children.Add(Line(compact ? title : AppText.Upper(title), 12, muted: true));
            contents.Children.Add(Line(value, !compact && tiles.Children.Count < 3 ? 24 : 14));
            tiles.Children.Add(compact ? contents : Card(contents));
        }
        return tiles;
    }

    private static WrapPanel Reasons(TaskMetrics metrics, int count)
    {
        var chips = new WrapPanel();
        foreach (var reason in TaskWords.Reasons(metrics).Take(count))
        {
            chips.Children.Add(new Border
            {
                Background = (Brush)Application.Current.Resources["SiloPrimaryTint10Brush"],
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(10, 3, 10, 3),
                Child = Line(reason, 12),
            });
        }
        if (chips.Children.Count == 0)
        {
            chips.Children.Add(Line(AppText.Get("web.admin.tasks.detail.noQueuedDebt"), muted: true));
        }
        return chips;
    }

    private static Border Card(UIElement child, bool raised = false) => new()
    {
        CornerRadius = new CornerRadius(raised ? 12 : 16),
        Background = (Brush)Application.Current.Resources[raised ? "SiloSurfaceRaisedBrush" : "SiloSurfaceBrush"],
        Padding = new Thickness(raised ? 12 : 16),
        Child = child,
    };

    private static TextBlock Line(string text, int size = 14, bool muted = false) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontSize = size,
        FontWeight = size >= 18 ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Medium,
        FontFamily = (FontFamily)Application.Current.Resources[size >= 18 ? "SiloFontSemiBold" : "SiloFontMedium"],
        Foreground = (Brush)Application.Current.Resources[muted ? "SiloMutedBrush" : "SiloForegroundBrush"],
    };
}
