using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>The shared building blocks of admin-insights/insightsShared.tsx, ready for the native controls.</summary>
public sealed partial record InsightCard(string Label, string Value, string? Hint = null, string Accent = "Foreground");
public sealed partial record InsightLink(string? TitleId = null, string? UserId = null, string? ProfileId = null, string? LibraryId = null);
public sealed partial record InsightRow(string Label, string[] Cells, double? Amount = null, InsightLink? Link = null, InsightRow[]? Children = null, double[]? Values = null);
public sealed partial record InsightSection(string Title, InsightRow[] Rows, string? Hint = null, string[]? Headers = null,
    InsightPlot[]? Plots = null, bool Wide = false, string? Empty = null, bool Heatmap = false);

public sealed partial record InsightReport(InsightCard[] Cards, InsightSection[] Sections, string? Notice = null, string? Title = null)
{
    public static readonly InsightReport Empty = new([], []);
    public InsightDetailScope? Scope { get; init; }
}

/// <summary>Headings, units and ordering follow Silo's web/src/pages/admin-insights.</summary>
internal static partial class InsightPresentation
{
    private static string Text(string key, params ReadOnlySpan<(string Name, object? Value)> values) =>
        AppText.Get($"web.admin.insights.{key}", values);

    private static string Number(long n) => AdminText.Count(n);
    private static string Time(long seconds) => AdminText.WatchTime(seconds);

    // insightsHelpers.formatRatePercentNumber keeps the decimal only below ten percent.
    private static string Rate(double rate)
    {
        double value = double.IsFinite(rate) ? Math.Clamp(rate * 100, 0, 100) : 0;
        int decimals = value is > 0 and < 10 ? 1 : 0;
        return NumberText.Grouped(value, decimals, decimals);
    }

    private static string Percent(double rate) => Text("percent", ("value", Rate(rate)));
    private static string Share(long a, long b) => b > 0 ? Percent((double)a / b) : AdminText.None;
    private static string Stamp(DateTimeOffset? value, TimeZoneInfo zone) => value is { } date
        ? DateText.DateTime(TimeZoneInfo.ConvertTime(date, zone).DateTime) : AdminText.None;
    private static string Count(string key, long n) => Text(key, ("count", n), ("count_text", Number(n)));
    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    private static string Name(string? name, int? year = null) => string.IsNullOrWhiteSpace(name)
        ? Text("titles.unknownTitle") : year is null ? name : $"{name} ({year})";

    private static string? Partial(InsightCoverage? coverage) =>
        coverage is { } c && c.TotalSessions > c.MeasuredSessions
            ? Text("coverage.watchTimePartial", ("total_count", c.TotalSessions), ("measured", Number(c.MeasuredSessions)),
                ("total", Number(c.TotalSessions))) : null;

    private static InsightSection Graph(string title, string? hint, InsightPlot[] plots, bool wide = true) =>
        new(Text(title), [], hint is null ? null : Text(hint), Plots: [.. plots.Select(p =>
            p.Name is null ? p with { Name = Text(title) } : p)], Wide: wide);
}
