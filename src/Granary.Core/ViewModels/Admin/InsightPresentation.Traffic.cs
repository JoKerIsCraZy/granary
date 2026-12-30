using System.Globalization;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

internal static partial class InsightPresentation
{
    // BandwidthTab and AiUsageTab keep the largest four named bands. "Other" sits below them.
    private const int NamedBands = 4;
    private const int Neutral = -1;
    private sealed record Band<T>(string Label, int Color, Func<T, double> Read);

    private static Band<T> Other<T>(Func<T, double> read) =>
        new(AppText.Get("web.admin.dashboard.widgets.egress.otherBand"), Neutral, read);

    private static InsightPlot UsageChart<T>(Sample<T>[] days, string label, string? split, InsightUnit unit, Band<T> main,
        List<Band<T>> series, bool stacked) where T : class
    {
        bool tokens = unit == InsightUnit.Tokens;
        InsightPoint Point(Sample<T> sample)
        {
            if (sample.Reading is not { } reading)
            {
                // A quiet AI day is a measured zero. A missing bandwidth sample breaks the line.
                return sample.Point(tokens ? new double[series.Count + 1] : []);
            }
            return sample.Point([main.Read(reading), .. series.Select(b => b.Read(reading))]);
        }
        return new(label, [main.Label, .. series.Select(b => b.Label)], [.. days.Select(Point)],
            stacked && series.Count > 0 ? InsightPlotKind.Stacked : InsightPlotKind.Lines)
        {
            Name = Text(unit switch
            {
                InsightUnit.Tokens => "ai.chart.label",
                InsightUnit.Bytes => "bandwidth.chart.volumeLabel",
                _ => "bandwidth.chart.peakLabel",
            }),
            Colors = [main.Color, .. series.Select(b => b.Color)],
            Unit = unit,
            Split = split,
            Empty = Text(tokens ? "ai.chart.empty" : "bandwidth.chart.empty"),
            Height = 220,
        };
    }

    private static string SourceName(InsightSource source) =>
        source.Kind == "api" ? Text("bandwidth.chart.apiServer") : source.Name;

    // As egressBands.ts, give the API first choice of color, then nodes in identity order.
    // The second color belongs to downloads even on the separate node view.
    private static Dictionary<string, int> SourceColors(InsightSource[] sources)
    {
        static long Identity(InsightSource source) =>
            long.TryParse(source.NodeId, NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? id : 0;
        int[] slots = [0, 2, 3, 4];
        var colors = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var source in sources.OrderByDescending(s => s.Kind == "api").ThenBy(Identity))
        {
            int index = source.Kind == "api" ? 0 : (int)(Identity(source) % NamedBands);
            while (colors.ContainsValue(slots[index]))
            {
                index = (index + 1) % NamedBands;
            }
            colors[source.Key] = slots[index];
        }
        return colors;
    }

    private static InsightPlot[] TrafficCharts(InsightBandwidth data)
    {
        var points = data.Points ?? [];
        var days = DailyGrid(points, p => p.Date);
        var sources = data.Sources ?? [];
        bool split = data.HasRemoteNodes && sources.Length > 1;
        var top = split
            ? sources.Where(s => !string.IsNullOrEmpty(s.Key)).OrderByDescending(s => s.EgressBytes)
                .ThenBy(s => s.Key, StringComparer.Ordinal).DistinctBy(s => s.Key).Take(NamedBands).ToArray()
            : [];
        var colors = SourceColors(top);
        string Source(InsightSource source)
        {
            string label = SourceName(source);
            return source.NodeId is { Length: > 0 } id && id != "0" && top.Count(s => SourceName(s) == label) > 1
                ? AppText.Get("web.admin.dashboard.widgets.egress.duplicateNodeName", ("name", label), ("id", id)) : label;
        }

        InsightPlot Chart(bool peak, bool nodes)
        {
            string label = Text(peak ? "bandwidth.chart.metricPeak" : "bandwidth.chart.metricVolume");
            string? scope = split ? Text(nodes ? "bandwidth.chart.viewNodes" : "bandwidth.chart.viewTotal") : null;
            var main = new Band<InsightTraffic>(peak && nodes ? AppText.Get("web.admin.dashboard.chart.total") : label,
                nodes ? Neutral : 0, p => peak ? p.PeakEgressKbps / 1000 : p.EgressBytes);
            var series = new List<Band<InsightTraffic>>();
            if (nodes)
            {
                foreach (var src in top)
                {
                    series.Add(new(Source(src), colors[src.Key], p => peak
                        ? (p.PeakKbpsBySource?.GetValueOrDefault(src.Key) ?? 0) / 1000
                        : p.BytesBySource?.GetValueOrDefault(src.Key) ?? 0));
                }
                double Remainder(InsightTraffic p) =>
                    Math.Max(0, p.EgressBytes - top.Sum(src => p.BytesBySource?.GetValueOrDefault(src.Key) ?? 0));
                if (!peak && points.Any(p => Remainder(p) > 0))
                {
                    series.Insert(0, Other<InsightTraffic>(Remainder));
                }
            }
            else if (points.Any(p => peak ? p.PeakDownloadKbps > 0 : p.DownloadEgressBytes > 0))
            {
                series.Add(new(AppText.Get("web.admin.dashboard.widgets.egress.downloadsSeries"), 1,
                    p => peak ? p.PeakDownloadKbps / 1000 : p.DownloadEgressBytes));
            }
            // Independent peak rates can come from different minutes. Only byte volumes add up.
            return UsageChart(days, label, scope, peak ? InsightUnit.Mbps : InsightUnit.Bytes, main, series, nodes && !peak);
        }

        return split
            ? [Chart(false, false), Chart(false, true), Chart(true, false), Chart(true, true)]
            : [Chart(false, false), Chart(true, false)];
    }

    internal static InsightReport Bandwidth(InsightBandwidth data, TimeZoneInfo zone)
    {
        var s = data.Summary;
        long located = s.RemoteSessions + s.LocalSessions;
        var sections = new List<InsightSection>
        {
            Graph("bandwidth.chart.title", "bandwidth.chart.subtitle", TrafficCharts(data)),
        };
        if (data.HasRemoteNodes)
        {
            static InsightRow Node(InsightSource src) => new(SourceName(src),
                [AdminText.DataTotal(src.EgressBytes), Percent(src.ShareOfTotal), AdminText.Mbps(src.PeakEgressKbps / 1000)])
            {
                Share = src.ShareOfTotal,
                Badges = src.NodeType switch
                {
                    "proxy" => [AppText.Get("web.admin.activity.route.proxy")],
                    "transcode" => [AppText.Get("web.admin.activity.route.transcode")],
                    null or "" => null,
                    _ => [src.NodeType],
                },
            };
            sections.Add(new(Text("bandwidth.nodes.title"), [.. (data.Sources ?? []).Select(Node)],
                Headers: [Text("bandwidth.nodes.column.node"), Text("bandwidth.nodes.column.total"), Text("bandwidth.nodes.column.share"),
                    Text("bandwidth.nodes.column.peak")], Wide: true, Empty: Text("bandwidth.nodes.empty")) { ShareColumn = 1 });
        }
        string? notice = data.OldestMetricAt is { } since && data.From < since
            ? Text("coverage.metricsStart", ("since", DateText.Format(TimeZoneInfo.ConvertTime(since, zone).DateTime, DateText.MediumDay))) : null;
        return new(
        [
            new(Text("bandwidth.kpi.totalEgress"), AdminText.DataTotal(s.TotalEgressBytes), data.HasRemoteNodes
                ? Text("bandwidth.kpi.nodeSplit", ("api", AdminText.DataTotal(s.ApiEgressBytes)), ("nodes", AdminText.DataTotal(s.NodeEgressBytes)))
                : Text("bandwidth.kpi.egressSplit", ("playback", AdminText.DataTotal(s.PlaybackEgressBytes)), ("downloads", AdminText.DataTotal(s.DownloadEgressBytes)))),
            new(Text("bandwidth.kpi.peakEgress"), AdminText.Mbps(s.PeakEgressKbps / 1000), s.PeakEgressAt is null ? AdminText.None
                : Text("bandwidth.kpi.peakEgressAt", ("date", Stamp(s.PeakEgressAt, zone))), "Info"),
            new(Text("bandwidth.kpi.dailyAverage"), AdminText.DataTotal(s.AvgDailyBytes), Text("bandwidth.kpi.dailyAverageSub", ("count", s.ActiveDays))),
            new(Text("bandwidth.kpi.remoteShare"), Share(s.RemoteSessions, located), located == 0 ? Text("bandwidth.kpi.remoteShareUnknown")
                : Text("bandwidth.kpi.remoteShareDetail", ("remote", Number(s.RemoteSessions)), ("local", Number(s.LocalSessions)))),
        ], [.. sections], notice);
    }
}
