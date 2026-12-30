using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public sealed record InsightHour(string Hour, string WatchTime, string Description, int Level);

public sealed partial record InsightRow
{
    public InsightHour[]? Hours { get; init; }
}

internal static partial class InsightPresentation
{
    private static readonly string[] Methods = ["directPlay", "directStream", "transcode"];

    private static string[] MethodLabels() =>
        [.. Methods.Select(m => AppText.Get($"web.admin.dashboard.widgets.playbackActivity.series.{m}"))];

    internal static InsightReport Playback(InsightPlayback data, TimeZoneInfo zone, InsightFilters? filters = null)
    {
        var s = data.Summary;
        var grid = ActivityGrid(data.Buckets, data.From, data.To, data.Tz ?? zone.Id, data.BucketUnit);
        var heat = data.Heatmap ?? [];
        // The server numbers days from Monday. A known Monday keeps the labels in the format locale.
        var monday = new DateTime(2024, 1, 1);
        string[] days = [.. Enumerable.Range(0, 7).Select(d => DateText.InFormatLocale(monday.AddDays(d), DateText.ShortWeekday))];
        string[] hours = [.. Enumerable.Range(0, 24).Select(h => DateText.InFormatLocale(monday.AddHours(h), DateText.Hour))];
        string subtitle = Text("activity.heatmap.subtitle", ("tz", data.Tz ?? filters?.Zone ?? zone.Id));
        string measured = data.Coverage is { } c && c.TotalSessions > c.MeasuredSessions
            ? Text("activity.kpi.watchTimeMeasured", ("total_count", c.TotalSessions), ("measured", Number(c.MeasuredSessions)),
                ("total", Number(c.TotalSessions)))
            : Count("sessionCount", data.Coverage?.TotalSessions ?? 0);
        return new(
        [
            new(Text("activity.kpi.plays"), Number(s.Plays), Text("activity.kpi.playsBreakdown",
                ("movie_count", s.Movies), ("movies", Number(s.Movies)), ("episode_count", s.Episodes), ("episodes", Number(s.Episodes)))),
            new(Text("activity.kpi.watchTime"), Time(s.WatchSeconds), measured),
            new(Text("activity.kpi.completionRate"), Percent(s.CompletionRate),
                Text("activity.kpi.completionDetail", ("completed", Number(s.CompletedPlays)), ("total", Number(s.Plays))), "Success"),
            new(Text("activity.kpi.peakStreams"), Number(s.PeakConcurrentStreams), s.PeakConcurrentAt is null
                ? Text("activity.kpi.peakStreamsNone") : Text("activity.kpi.peakStreamsAt", ("date", Stamp(s.PeakConcurrentAt, zone))), "Info"),
        ],
        [
            Volume(grid),
            ViewingHours(heat, subtitle, days, hours),
            PeakStreams(data.PeakStreams ?? [], filters?.LibraryId is not null || filters?.UserId is not null),
            ViewingTime(days, heat.ToLookup(c => c.DayOfWeek), subtitle, true),
            ViewingTime(hours, heat.ToLookup(c => c.Hour), subtitle, false),
            ActivePeople(grid),
            EndReasons(data.EndReasons ?? []),
        ], Partial(data.Coverage));
    }

    private static InsightSection Volume(Sample<InsightBucket>[] grid)
    {
        string plays = Text("activity.volume.metricPlays");
        string watch = Text("activity.volume.metricWatchTime");
        bool noPlays = !grid.Any(p => p.Reading?.Plays > 0);
        string name = Text("activity.volume.chartLabel");
        return Graph("activity.volume.title", "activity.volume.subtitle",
        [
            new(plays, MethodLabels(),
                [.. grid.Select(p => p.Point([p.Reading?.Direct ?? 0, p.Reading?.Remux ?? 0, p.Reading?.Transcode ?? 0]))])
            {
                Name = name, Split = Text("activity.volume.splitMethod"), TotalLabel = plays, Height = 210, IsEmpty = noPlays,
            },
            new(plays, [Text("activity.volume.seriesMovies"), Text("activity.volume.seriesEpisodes"), Text("activity.volume.seriesOther")],
                [.. grid.Select(p => p.Point([p.Reading?.Movies ?? 0, p.Reading?.Episodes ?? 0, p.Reading?.OtherMedia ?? 0]))])
            {
                Name = name, Split = Text("activity.volume.splitMediaType"), TotalLabel = plays, Height = 210, IsEmpty = noPlays,
            },
            new(watch, [watch], [.. grid.Select(p => p.Point([p.Reading?.WatchSeconds ?? 0]))])
            {
                Name = name, Unit = InsightUnit.WatchTime, Height = 210, IsEmpty = !grid.Any(p => p.Reading?.WatchSeconds > 0),
            },
        ]) with { WidgetId = "insights-plays" };
    }

    private static InsightSection ActivePeople(Sample<InsightBucket>[] grid) =>
        Graph("activity.activePeople.title", "activity.activePeople.subtitle",
        [
            new("", [Text("people.kpi.activeProfiles"), Text("people.kpi.activeAccounts")],
                [.. grid.Select(p => p.Point([p.Reading?.ActiveProfiles ?? 0, p.Reading?.ActiveAccounts ?? 0]))], InsightPlotKind.Lines)
            {
                Height = 200, IsEmpty = !grid.Any(p => p.Reading?.ActiveProfiles > 0),
            },
        ], false) with { WidgetId = "insights-active-people" };

    // PeakDirect and its siblings can come from different minutes. Only the busiest minute's split adds up.
    private static InsightSection PeakStreams(InsightPeak[] readings, bool scoped)
    {
        var days = DailyGrid(readings, p => p.Date);
        const string prefix = "web.admin.dashboard.widgets.concurrentStreams.";
        string label = AppText.Get(prefix + "seriesLabel");
        InsightPlot View(string key, string[] legend, int[] colors, InsightPlotKind kind, Func<InsightPeak, double[]> values) =>
            new(AppText.Get(prefix + key), legend, [.. days.Select(p => p.Point(p.Reading is { } r ? values(r) : []))], kind)
            {
                Colors = colors,
                Height = 200,
                Name = Text("activity.peak.chartLabel"),
                ToggleName = AppText.Get(prefix + key + "Label"),
                Empty = Text("activity.peak.empty"),
                Notice = scoped ? Text("activity.peak.scopeNotice") : null,
            };
        return Graph("activity.peak.title", "activity.peak.subtitle",
        [
            View("viewLines", [AppText.Get("web.admin.dashboard.chart.total"), .. MethodLabels()], [-1, 0, 1, 2],
                InsightPlotKind.Lines, p => [p.PeakStreams, p.PeakDirect, p.PeakRemux, p.PeakTranscode]),
            View("viewStacked", [label, .. MethodLabels()], [-1, 0, 1, 2],
                InsightPlotKind.Stacked, p => [p.PeakStreams, p.PeakStreamsDirect, p.PeakStreamsRemux, p.PeakStreamsTranscode]),
            View("viewTotal", [label], [0], InsightPlotKind.Lines, p => [p.PeakStreams]),
        ], false);
    }

    private static InsightSection ViewingHours(InsightHeat[] heat, string subtitle, string[] days, string[] hours)
    {
        var cells = heat.ToLookup(c => (c.DayOfWeek, c.Hour));
        double max = heat.Length > 0 ? heat.Max(c => c.Plays) : 0;
        InsightRow Row(string day, int d)
        {
            var values = new double[24];
            var labels = new string[24];
            var tiles = new InsightHour[24];
            for (int h = 0; h < 24; h++)
            {
                var cell = cells[(d, h)].LastOrDefault();
                int plays = cell?.Plays ?? 0;
                values[h] = plays;
                labels[h] = Number(plays);
                string watch = Time(cell?.WatchSeconds ?? 0);
                string description = Text("activity.heatmap.cellTooltip", ("day", day), ("hour", hours[h]),
                    ("plays", Count("playCount", plays)), ("watch_time", watch));
                int level = plays <= 0 || max <= 0 ? 0 : (int)Math.Ceiling(4d * plays / max);
                tiles[h] = new InsightHour(hours[h], watch, description, level);
            }
            return new InsightRow(day, labels, Values: values) { Hours = tiles };
        }
        return new(Text("activity.heatmap.title"), heat.Length == 0 ? [] : [.. days.Select(Row)], subtitle,
            Empty: Text("activity.heatmap.empty"), Heatmap: true)
        {
            WidgetId = "insights-viewing-hours",
        };
    }

    private static InsightSection ViewingTime(string[] labels, ILookup<int, InsightHeat> cells, string subtitle, bool weekday)
    {
        InsightPlot Metric(string key, InsightUnit unit, Func<InsightHeat, long> pick)
        {
            string label = Text("activity.volume." + key);
            var points = labels.Select((name, i) => new InsightPoint(name, [cells[i].Sum(pick)])).ToArray();
            return new(label, [label], points)
            {
                Unit = unit, Empty = Text("activity.heatmap.empty"), IsEmpty = points.All(p => p.Total == 0),
            };
        }
        return Graph(weekday ? "activity.weekday.title" : "activity.hour.title", null,
        [
            Metric("metricPlays", InsightUnit.Count, c => c.Plays),
            Metric("metricWatchTime", InsightUnit.WatchTime, c => c.WatchSeconds),
        ], false) with { Hint = subtitle, WidgetId = weekday ? "insights-weekday" : "insights-hour-of-day" };
    }

    private static InsightSection EndReasons(InsightTally[] reasons)
    {
        long total = reasons.Sum(r => r.Sessions);
        static string Reason(string key) => key is "stopped" or "terminated" or "expired" or "aborted" or "replaced"
            ? AppText.Get($"web.admin.history.endReason.{key}")
            : Text("activity.endReasons.unknown");
        return new(Text("activity.endReasons.title"), [.. reasons.Select(r => new InsightRow(Reason(r.Key),
            [Count("sessionCount", r.Sessions), Percent(total > 0 ? (double)r.Sessions / total : 0)], r.Sessions))],
            Text("activity.endReasons.subtitle")) { Series = 3 };
    }
}
