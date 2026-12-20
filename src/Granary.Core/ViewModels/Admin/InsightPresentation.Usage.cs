using System.Globalization;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

internal static partial class InsightPresentation
{
    private static string Known(string key, string fallback) =>
        TextCatalog.Embedded(AppLanguage.English).Contains(key) ? AppText.Get(key) : fallback;

    internal static InsightReport Devices(InsightDevices data, TimeZoneInfo zone)
    {
        var s = data.Summary;
        long encoded = s.HwTranscodeSessions + s.SwTranscodeSessions;
        string[] codecs = data.Codecs ?? [];
        string Client(string? name, string? platform) => Join(string.IsNullOrWhiteSpace(name) ? Text("devices.unknownClient") : name, platform);
        static string Reason(string reason)
        {
            var words = reason.Split('_', StringSplitOptions.RemoveEmptyEntries);
            string key = string.Concat(words.Select((word, index) => index == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..]));
            return Known($"web.admin.activity.reason.{key}.label", reason.Replace('_', ' '));
        }
        var cards = new InsightCard[]
        {
            new(Text("devices.kpi.directPlayRate"), Percent(s.DirectRate),
                Text("devices.kpi.directPlayDetail", ("direct", Number(s.DirectSessions)), ("remux", Number(s.RemuxSessions)),
                    ("transcode", Number(s.TranscodeSessions))), "Success"),
            new(Text("devices.kpi.hwSplit"), Share(s.HwTranscodeSessions, encoded), encoded == 0 ? Text("devices.kpi.hwSplitNone")
                : Text("devices.kpi.hwSplitDetail", ("hw", Number(s.HwTranscodeSessions)), ("sw", Number(s.SwTranscodeSessions))), "Primary"),
            new(Text("devices.kpi.subtitleBurnIn"), Number(s.SubtitleBurnInSessions),
                Text("devices.kpi.subtitleBurnInDetail", ("percent", NumberText.Decimal(100d * s.SubtitleBurnInSessions / Math.Max(1, s.TranscodeSessions), 1, 0))),
                s.SubtitleBurnInSessions > 0 ? "Warning" : "Foreground"),
            new(Text("devices.kpi.hdrToneMap"), Number(s.HdrTonemapSessions), Text("devices.kpi.hdrToneMapDetail",
                ("hw", Number(s.HdrTonemapHwSessions)), ("sw", Number(s.HdrTonemapSwSessions)))),
        };
        var sections = new List<InsightSection>
        {
            new(Text("devices.matrix.title"), [.. (data.Matrix ?? []).Select(c => new InsightRow(Client(c.ClientName, c.DevicePlatform),
                [.. codecs.Select(codec => c.Cells?.FirstOrDefault(r => r.SourceVideoCodec == codec) is { } cell
                    ? Percent(cell.DirectRate) : AdminText.None), Percent(c.DirectRate)]))],
                Text("devices.matrix.subtitle"), [Text("devices.matrix.clientColumn"), .. codecs, Text("devices.matrix.totalColumn")],
                Wide: true, Empty: Text("devices.matrix.empty")),
            new(Text("devices.reasons.title"), [.. (data.AdaptationReasons ?? []).Select(r => new InsightRow(Reason(r.Reason),
                [Count("sessionCount", r.Sessions)], r.Sessions))], Text("devices.reasons.subtitle"), Empty: Text("devices.reasons.empty")),
            new(Text("devices.topTranscoders.title"), [.. (data.TopTranscoders ?? []).Select(c => new InsightRow(Client(c.ClientName, c.DevicePlatform),
                [Number(c.TranscodeSessions), Share(c.TranscodeSessions, c.TotalSessions)], c.TranscodeSessions))], Empty: Text("devices.topTranscoders.empty")),
            Bars("devices.hwAccel.title", data.HwAccelBreakdown, label: k => k == "software" ? Text("devices.hwAccel.software") : k,
                empty: "devices.hwAccel.empty"),
            Bars("devices.burnInCodecs.title", data.SubtitleBurnInCodecs, empty: "devices.burnInCodecs.empty"),
            Bars("devices.resolution.source", data.SourceResolutions, "devices.resolution.subtitle"),
            Bars("devices.resolution.delivered", data.DeliveredResolutions),
            new(Text("devices.resolution.downscaled"), [.. (data.ResolutionChanges ?? []).Select(r =>
                new InsightRow(r.From + " → " + r.To, [Number(r.Sessions)], r.Sessions))], Wide: true, Empty: Text("devices.resolution.downscaledEmpty")),
            Graph("devices.protocol.title", "devices.protocol.subtitle",
                [new("", [Text("devices.protocol.silo"), Text("devices.protocol.jellyfin")],
                    [.. (data.ProtocolBuckets ?? []).Select(p => new InsightPoint(p.LabelDate, [p.NativeSessions, p.JellyfinSessions]))])]),
            new(Text("devices.versions.title"), [.. (data.ClientVersions ?? []).Select(v => new InsightRow(Client(v.ClientName, v.DevicePlatform),
                [v.ClientVersion, Number(v.Sessions), Stamp(v.LastSeenAt, zone)]))], Text("devices.versions.subtitle"),
                [Text("devices.matrix.clientColumn"), Text("devices.versions.versionColumn"), Text("devices.versions.sessionsColumn"),
                    Text("devices.versions.lastSeenColumn")], Wide: true, Empty: Text("devices.versions.empty")),
        };
        if (data.Subtitles is { } sub)
        {
            sections.Add(Bars("devices.subtitles.title", sub.Languages) with
            {
                Hint = sub.Sessions == 0 ? Text("devices.subtitles.noFacts") : Text("devices.subtitles.summary",
                    ("percent", NumberText.Decimal(100d * sub.SubtitledSessions / sub.Sessions, 1, 0)), ("subtitled", Number(sub.SubtitledSessions)),
                    ("total", Number(sub.Sessions)), ("total_count", sub.Sessions)),
            });
            sections.Add(Bars("devices.subtitles.deliveryTitle", sub.Deliveries, label: k =>
                Known("web.admin.insights.devices.subtitles.delivery." + (k switch { "burn_in" => "burnIn", "hls_rendition" => "hlsRendition", _ => k }), k)));
        }
        if (data.Audio is { } audio)
        {
            sections.Add(Bars("devices.audio.title", audio.Languages, "devices.audio.subtitle") with { Wide = true });
            sections.Add(Bars("devices.audio.decisionTitle", audio.Decisions, label: k => Known("web.admin.insights.devices.audio.decision." + k, k)));
            sections.Add(Bars("devices.audio.channelsTitle", audio.DeliveredChannels, label: k => Known("web.admin.insights.devices.audio.channels." + k, k)));
        }
        return new(cards, [.. sections], data.Coverage is { TotalSessions: > 0, RouteFactsSessions: 0 } ? Text("coverage.routeFactsNone") : null);
    }

    internal static InsightReport Bandwidth(InsightBandwidth data, TimeZoneInfo zone)
    {
        var s = data.Summary;
        var points = data.Points ?? [];
        var sources = data.Sources ?? [];
        long located = s.RemoteSessions + s.LocalSessions;
        string Source(InsightSource src) => src.Kind == "api" ? Text("bandwidth.chart.apiServer") : src.Name;
        var charts = new List<InsightPlot>
        {
            new(Text("bandwidth.chart.metricVolume"), ["GB"],
                [.. points.Select(p => new InsightPoint(p.Date, [p.EgressBytes / 1e9]))]),
            new(Text("bandwidth.chart.metricPeak"), ["Mbps"],
                [.. points.Select(p => new InsightPoint(p.Date, [p.PeakEgressKbps / 1000]))], true),
        };
        if (data.HasRemoteNodes && sources.Length > 0)
        {
            charts.Add(new(Text("bandwidth.chart.viewNodes"), [.. sources.Select(Source)],
                [.. points.Select(p => new InsightPoint(p.Date, [.. sources.Select(src =>
                    (p.BytesBySource?.GetValueOrDefault(src.Key) ?? 0) / 1e9)]))]));
        }
        return new(
        [
            new(Text("bandwidth.kpi.totalEgress"), AdminText.DataTotal(s.TotalEgressBytes), data.HasRemoteNodes
                ? Text("bandwidth.kpi.nodeSplit", ("api", AdminText.DataTotal(s.ApiEgressBytes)), ("nodes", AdminText.DataTotal(s.NodeEgressBytes)))
                : Text("bandwidth.kpi.egressSplit", ("playback", AdminText.DataTotal(s.PlaybackEgressBytes)), ("downloads", AdminText.DataTotal(s.DownloadEgressBytes)))),
            new(Text("bandwidth.kpi.peakEgress"), AdminText.Mbps(s.PeakEgressKbps / 1000), s.PeakEgressAt is null ? null
                : Text("bandwidth.kpi.peakEgressAt", ("date", Stamp(s.PeakEgressAt, zone))), "Primary"),
            new(Text("bandwidth.kpi.dailyAverage"), AdminText.DataTotal(s.AvgDailyBytes), Text("bandwidth.kpi.dailyAverageSub", ("count", s.ActiveDays))),
            new(Text("bandwidth.kpi.remoteShare"), Share(s.RemoteSessions, located), located == 0 ? Text("bandwidth.kpi.remoteShareUnknown")
                : Text("bandwidth.kpi.remoteShareDetail", ("remote", Number(s.RemoteSessions)), ("local", Number(s.LocalSessions)))),
        ],
        [
            Graph("bandwidth.chart.title", "bandwidth.chart.subtitle", [.. charts]),
            new(Text("bandwidth.nodes.title"), [.. sources.Select(src => new InsightRow(Source(src),
                [AdminText.DataTotal(src.EgressBytes), AdminText.Mbps(src.PeakEgressKbps / 1000), Percent(src.ShareOfTotal)]))],
                Headers: [Text("bandwidth.nodes.column.node"), Text("bandwidth.nodes.column.total"), Text("bandwidth.nodes.column.peak"),
                    Text("bandwidth.nodes.column.share")], Wide: true, Empty: Text("bandwidth.nodes.empty")),
        ]);
    }

    // AiUsageTab.tsx fills silent UTC days with zero. The report's upper bound is exclusive.
    private static InsightTokens[] DailyTokens(InsightAi data)
    {
        var points = data.Points ?? [];
        if (points.Length == 0 || data.From is not { } from || data.To is not { } to || to <= from)
        {
            return points;
        }
        var start = DateOnly.FromDateTime(from.UtcDateTime);
        var end = DateOnly.FromDateTime(to.UtcDateTime.AddTicks(-1));
        if (DateOnly.TryParseExact(data.TrackingSince, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var since) && since > start)
        {
            start = since;
        }
        int count = end.DayNumber - start.DayNumber + 1;
        if (count is <= 0 or > 10000)
        {
            return points;
        }
        var byDate = points.ToLookup(p => p.Date);
        return [.. Enumerable.Range(0, count).Select(index =>
        {
            string key = start.AddDays(index).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return byDate[key].FirstOrDefault() ?? new InsightTokens(key, 0, 0, null, null);
        })];
    }

    internal static InsightReport Ai(InsightAi data)
    {
        var s = data.Summary;
        var points = DailyTokens(data);
        var models = data.Models ?? [];
        var top = models.FirstOrDefault(m => m.TotalTokens > 0);
        static string Feature(string? feature) => Text("ai.feature." + (feature switch
        {
            "subtitle_translation" => "subtitleTranslation",
            "metadata_translation" => "metadataTranslation",
            "transcription" => "transcription",
            "embeddings" => "embeddings",
            _ => "unattributed",
        }));
        InsightSection Usage(InsightUsage[] values, bool model) => new(Text(model ? "ai.models.title" : "ai.features.title"),
            [.. values.Select(row => new InsightRow(model ? Join(row.Model, row.ProviderName) : Feature(row.Feature),
                [Number(row.Requests), Number(row.InputTokens), Number(row.CachedInputTokens), Number(row.OutputTokens),
                    row.AudioSeconds > 0 ? Time((long)row.AudioSeconds) : Number(row.TotalTokens), Share(row.TotalTokens, s.TotalTokens)]))],
            Headers: [Text(model ? "ai.column.model" : "ai.column.feature"), Text("ai.column.requests"), Text("ai.column.input"),
                Text("ai.column.cached"), Text("ai.column.output"), Text("ai.column.total"), Text("ai.column.share")], Wide: true, Empty: Text("ai.empty"));
        var charts = new List<InsightPlot>
        {
            new(Text("ai.chart.total"), [Text("ai.chart.input"), Text("ai.chart.output")],
                [.. points.Select(p => new InsightPoint(p.Date, [p.InputTokens, p.OutputTokens]))]),
        };
        void Split(string label, Func<InsightTokens, Dictionary<string, long>?> pick, Func<string, string> name)
        {
            var keys = points.SelectMany(p => pick(p)?.Keys.AsEnumerable() ?? []).Distinct().ToArray();
            if (keys.Length > 0)
            {
                charts.Add(new(Text(label), [.. keys.Select(name)], [.. points.Select(p =>
                    new InsightPoint(p.Date, [.. keys.Select(k => (double)(pick(p)?.GetValueOrDefault(k) ?? 0))]))]));
            }
        }
        Split("ai.chart.byFeature", p => p.TokensByFeature, Feature);
        Split("ai.chart.byModel", p => p.TokensByModel, k => k.Split('/').Last());
        return new(
        [
            new(Text("ai.kpi.totalTokens"), Number(s.TotalTokens), Text("ai.kpi.tokenSplit", ("input", Number(s.InputTokens)), ("output", Number(s.OutputTokens)))),
            new(Text("ai.kpi.requests"), Number(s.Requests), Text("ai.kpi.requestsPerDay", ("count", Number((long)Math.Round(s.Requests / (double)Math.Max(1, points.Length), MidpointRounding.AwayFromZero)))), "Primary"),
            new(Text("ai.kpi.audio"), s.AudioSeconds > 0 ? Time((long)s.AudioSeconds) : AdminText.None, Text("ai.kpi.audioDetail")),
            new(Text("ai.kpi.topModel"), top?.Model ?? AdminText.None, top is null ? null : Text("ai.kpi.topModelDetail",
                ("share", Share(top.TotalTokens, s.TotalTokens)), ("provider", top.ProviderName ?? ""))),
        ],
        [
            Graph("ai.chart.title", "ai.chart.subtitle", [.. charts]),
            Usage(models, true), Usage(data.Features ?? [], false),
        ], data.TrackingSince is null ? null : Text("ai.trackingSince", ("since", data.TrackingSince)));
    }
}
