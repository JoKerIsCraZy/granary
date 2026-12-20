using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>The shared building blocks of admin-insights/insightsShared.tsx, ready for the native controls.</summary>
public sealed record InsightCard(string Label, string Value, string? Hint = null, string Accent = "Foreground");
public sealed record InsightLink(string? TitleId = null, string? UserId = null, string? ProfileId = null, string? LibraryId = null);
public sealed record InsightRow(string Label, string[] Cells, double? Amount = null, InsightLink? Link = null, InsightRow[]? Children = null, double[]? Values = null);
public sealed record InsightPoint(string Label, double[] Values);
public sealed record InsightPlot(string Label, string[] Legend, InsightPoint[] Points, bool Lines = false);
public sealed record InsightSection(string Title, InsightRow[] Rows, string? Hint = null, string[]? Headers = null,
    InsightPlot[]? Plots = null, bool Wide = false, string? Empty = null, bool Heatmap = false);

public sealed record InsightReport(InsightCard[] Cards, InsightSection[] Sections, string? Notice = null, string? Title = null)
{
    public static readonly InsightReport Empty = new([], []);
}

/// <summary>Headings, units and ordering follow Silo's web/src/pages/admin-insights.</summary>
internal static partial class InsightPresentation
{
    private static string Text(string key, params ReadOnlySpan<(string Name, object? Value)> values) =>
        AppText.Get($"web.admin.insights.{key}", values);

    private static string Number(long n) => AdminText.Count(n);
    private static string Time(long seconds) => AdminText.WatchTime(seconds);
    private static string Percent(double rate) => Text("percent", ("value", NumberText.Decimal(100 * rate, 1, 0)));
    private static string Share(long a, long b) => b > 0 ? Percent((double)a / b) : AdminText.None;
    private static string Stamp(DateTimeOffset? value, TimeZoneInfo zone) => value is { } date
        ? DateText.DateTime(TimeZoneInfo.ConvertTime(date, zone).DateTime, seconds: false) : AdminText.None;
    private static string Count(string key, long n) => Text(key, ("count", n), ("count_text", Number(n)));
    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    private static string Name(string? name, int? year = null) => string.IsNullOrWhiteSpace(name)
        ? Text("titles.unknownTitle") : year is null ? name : $"{name} ({year})";

    private static string? Partial(InsightCoverage? coverage) =>
        coverage is { } c && c.TotalSessions > c.MeasuredSessions
            ? Text("coverage.watchTimePartial", ("total_count", c.TotalSessions), ("measured", Number(c.MeasuredSessions)),
                ("total", Number(c.TotalSessions))) : null;

    private static InsightSection Bars(string title, InsightTally[]? values, string? hint = null, bool plays = false,
        Func<string, string>? label = null, string? empty = null) =>
        new(Text(title), [.. (values ?? []).Select(row =>
        {
            long value = plays ? row.Plays : row.Sessions;
            return new InsightRow(label?.Invoke(row.Key) ?? row.Key, [Number(value)], value);
        })], hint is null ? null : Text(hint), Empty: empty is null ? null : Text(empty));

    private static InsightSection Graph(string title, string? hint, InsightPlot[] plots, bool wide = true) =>
        new(Text(title), [], hint is null ? null : Text(hint), Plots: plots, Wide: wide);

    private static readonly string[] Methods = ["directPlay", "directStream", "transcode"];

    private static string[] MethodLabels() =>
        [.. Methods.Select(m => AppText.Get($"web.admin.dashboard.widgets.playbackActivity.series.{m}"))];

    private static InsightSection Volume(InsightBucket[] data) =>
        Graph("activity.volume.title", "activity.volume.subtitle",
        [
            new(Text("activity.volume.splitMethod"), MethodLabels(),
                [.. data.Select(r => new InsightPoint(r.LabelDate, [r.Direct, r.Remux, r.Transcode]))]),
            new(Text("activity.volume.splitMediaType"), [Text("activity.volume.seriesMovies"), Text("activity.volume.seriesEpisodes"), Text("activity.volume.seriesOther")],
                [.. data.Select(r => new InsightPoint(r.LabelDate, [r.Movies, r.Episodes, r.OtherMedia]))]),
            new(Text("activity.volume.metricWatchTime"), [Text("activity.kpi.watchTime")],
                [.. data.Select(r => new InsightPoint(r.LabelDate, [r.WatchSeconds / 3600d]))], true),
        ]);

    internal static InsightReport Playback(InsightPlayback data, TimeZoneInfo zone)
    {
        var s = data.Summary;
        var buckets = data.Buckets ?? [];
        var heat = data.Heatmap ?? [];
        // The server uses ISO weekday order (0 = Monday). DateTimeFormat starts its names on Sunday.
        var names = AppText.Language.Culture.DateTimeFormat.AbbreviatedDayNames;
        string[] days = [.. names.Skip(1), names[0]];
        var cards = new InsightCard[]
        {
            new(Text("activity.kpi.plays"), Number(s.Plays), Text("activity.kpi.playsBreakdown",
                ("movie_count", s.Movies), ("movies", Number(s.Movies)), ("episode_count", s.Episodes), ("episodes", Number(s.Episodes)))),
            new(Text("activity.kpi.watchTime"), Time(s.WatchSeconds), Count("sessionCount", data.Coverage?.TotalSessions ?? 0)),
            new(Text("activity.kpi.completionRate"), Percent(s.CompletionRate),
                Text("activity.kpi.completionDetail", ("completed", Number(s.CompletedPlays)), ("total", Number(s.Plays))), "Success"),
            new(Text("activity.kpi.peakStreams"), Number(s.PeakConcurrentStreams), s.PeakConcurrentAt is null
                ? Text("activity.kpi.peakStreamsNone") : Text("activity.kpi.peakStreamsAt", ("date", Stamp(s.PeakConcurrentAt, zone))), "Primary"),
        };
        var hours = heat.ToLookup(v => v.Hour);
        var weekdays = heat.ToLookup(v => v.DayOfWeek);
        var cells = heat.ToLookup(v => (v.DayOfWeek, v.Hour));
        return new(cards,
        [
            Volume(buckets),
            new(Text("activity.heatmap.title"), heat.Length == 0 ? [] : [.. Enumerable.Range(0, 7).Select(d => new InsightRow(days[d],
                [.. Enumerable.Range(0, 24).Select(h => Number(cells[(d, h)].Sum(v => v.Plays)))],
                Values: [.. Enumerable.Range(0, 24).Select(h => (double)cells[(d, h)].Sum(v => v.Plays))]))],
                Text("activity.heatmap.subtitle", ("tz", zone.Id)), Wide: false, Empty: Text("activity.heatmap.empty"), Heatmap: true),
            Graph("activity.peak.title", "activity.peak.subtitle",
                [new(Text("activity.peak.title"), [Text("activity.kpi.peakStreams"), .. MethodLabels()],
                    [.. (data.PeakStreams ?? []).Select(p => new InsightPoint(p.Date, [p.PeakStreams, p.PeakDirect, p.PeakRemux, p.PeakTranscode]))], true)], false),
            Graph("activity.weekday.title", null,
            [
                new(Text("activity.volume.metricPlays"), [Text("activity.kpi.plays")],
                    [.. Enumerable.Range(0, 7).Select(d => new InsightPoint(days[d], [weekdays[d].Sum(v => v.Plays)]))]),
                new(Text("activity.volume.metricWatchTime"), [Text("activity.kpi.watchTime")],
                    [.. Enumerable.Range(0, 7).Select(d => new InsightPoint(days[d], [weekdays[d].Sum(v => v.WatchSeconds) / 3600d]))]),
            ], false),
            Graph("activity.hour.title", null,
            [
                new(Text("activity.volume.metricPlays"), [Text("activity.kpi.plays")],
                    [.. Enumerable.Range(0, 24).Select(h => new InsightPoint(Number(h), [hours[h].Sum(v => v.Plays)]))]),
                new(Text("activity.volume.metricWatchTime"), [Text("activity.kpi.watchTime")],
                    [.. Enumerable.Range(0, 24).Select(h => new InsightPoint(Number(h), [hours[h].Sum(v => v.WatchSeconds) / 3600d]))]),
            ], false),
            Graph("activity.activePeople.title", "activity.activePeople.subtitle",
                [new(Text("activity.activePeople.title"), [Text("people.kpi.activeAccounts"), Text("people.kpi.activeProfiles")],
                    [.. buckets.Select(b => new InsightPoint(b.LabelDate, [b.ActiveAccounts, b.ActiveProfiles]))], true)], false),
            Bars("activity.endReasons.title", data.EndReasons, "activity.endReasons.subtitle"),
        ], Partial(data.Coverage));
    }
}
