using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Player;

namespace Granary.Core.ViewModels.Admin;

// Silo's DevicesTab.tsx and DevicesUsageSections.tsx. Each card has its own sample population.
internal static partial class InsightPresentation
{
    private static string Known(string key, string fallback) =>
        TextCatalog.Embedded(AppLanguage.English).Contains(key) ? AppText.Get(key) : fallback;

    private static string SessionCount(long number) => Count("sessionCount", number);

    private static string ClientName(string? name) => string.IsNullOrWhiteSpace(name) ? Text("devices.unknownClient") : name;

    private static string[]? Jellyfin(bool enabled) => enabled ? [AppText.Get("web.player.jellyfinSession.label")] : null;

    internal static InsightReport Devices(InsightDevices data, TimeZoneInfo zone, InsightFilters filters)
    {
        var s = data.Summary;
        var scope = new InsightHistoryFilter(data.From, data.To, filters.LibraryId, filters.UserId);
        long encoded = s.HwTranscodeSessions + s.SwTranscodeSessions;
        var cards = new InsightCard[]
        {
            new(Text("devices.kpi.directPlayRate"), Percent(s.DirectRate),
                Text("devices.kpi.directPlayDetail", ("direct", Number(s.DirectSessions)), ("remux", Number(s.RemuxSessions)),
                    ("transcode", Number(s.TranscodeSessions))), "Success"),
            new(Text("devices.kpi.hwSplit"), Share(s.HwTranscodeSessions, encoded), encoded == 0 ? Text("devices.kpi.hwSplitNone")
                : Text("devices.kpi.hwSplitDetail", ("hw", Number(s.HwTranscodeSessions)), ("sw", Number(s.SwTranscodeSessions))), "Info"),
            new(Text("devices.kpi.subtitleBurnIn"), Number(s.SubtitleBurnInSessions),
                Text("devices.kpi.subtitleBurnInDetail", ("percent", Rate(s.TranscodeSessions > 0
                    ? (double)s.SubtitleBurnInSessions / s.TranscodeSessions : 0))), s.SubtitleBurnInSessions > 0 ? "Warning" : "Foreground"),
            new(Text("devices.kpi.hdrToneMap"), Number(s.HdrTonemapSessions), Text("devices.kpi.hdrToneMapDetail",
                ("hw", Number(s.HdrTonemapHwSessions)), ("sw", Number(s.HdrTonemapSwSessions)))),
        };
        var sections = new List<InsightSection>
        {
            Matrix(data, scope),
            new(Text("devices.reasons.title"), [.. (data.AdaptationReasons ?? []).Select(r => new InsightRow(Reason(r.Reason),
                [SessionCount(r.Sessions), Percent(r.ShareOfAdapted)], r.Sessions, new() { History = scope with { AdaptationReason = r.Reason } }))],
                Text("devices.reasons.subtitle"), Empty: Text("devices.reasons.empty")) { Series = 2 },
            new(Text("devices.topTranscoders.title"), [.. (data.TopTranscoders ?? []).Select(c =>
                new InsightRow(Join(ClientName(c.ClientName), c.DevicePlatform),
                    [SessionCount(c.TranscodeSessions), Text("devices.topTranscoders.transcodeShare",
                        ("transcodes", Number(c.TranscodeSessions)), ("total", Number(c.TotalSessions)), ("total_count", c.TotalSessions))],
                    c.TranscodeSessions, new() { History = ClientHistory(c, scope) with { PlayMethod = "transcode" } }))],
                Empty: Text("devices.topTranscoders.empty")),
            DeviceList("hwAccel.title", data.HwAccelBreakdown, 1, Hardware, "hwAccel.empty"),
            DeviceList("burnInCodecs.title", data.SubtitleBurnInCodecs, 3, Codec, "burnInCodecs.empty") with
            {
                History = data.SubtitleBurnInCodecs is { Length: > 0 } ? scope with { SubtitleBurnIn = true } : null,
            },
            new(Text("devices.resolution.title"), [], Text("devices.resolution.subtitle"), Wide: true)
            {
                Groups = [
                    DeviceList("resolution.source", data.SourceResolutions, 0, Resolution),
                    DeviceList("resolution.delivered", data.DeliveredResolutions, 1, Resolution),
                    new(Text("devices.resolution.downscaled"), [.. (data.ResolutionChanges ?? []).Select(r =>
                        new InsightRow(Text("devices.resolution.change", ("from", Resolution(r.From)), ("to", Resolution(r.To))),
                            [SessionCount(r.Sessions)], r.Sessions))], Empty: Text("devices.resolution.downscaledEmpty")) { Series = 2 },
                ],
            },
            Protocol(data),
            new(Text("devices.versions.title"), [.. (data.ClientVersions ?? []).Select(v => new InsightRow(ClientName(v.ClientName),
                [AdminText.AppVersion(v.ClientVersion, v.ClientBuild), SessionCount(v.Sessions), v.LastSeenAt is { } at
                    ? DateText.MediumDate(TimeZoneInfo.ConvertTime(at, zone).DateTime) : AdminText.None])
                { Detail = v.DevicePlatform, Badges = Jellyfin(v.IsJellyfinClient) })], Text("devices.versions.subtitle"),
                [Text("devices.matrix.clientColumn"), Text("devices.versions.versionColumn"), Text("devices.versions.sessionsColumn"),
                    Text("devices.versions.lastSeenColumn")], Empty: Text("devices.versions.empty")),
        };
        if (data.Subtitles is { } sub)
        {
            sections.Add(SubtitleUsage(sub));
        }
        if (data.Audio is { } audio)
        {
            sections.Add(AudioUsage(audio));
        }
        string? notice = data.Coverage switch
        {
            { TotalSessions: > 0, RouteFactsSessions: 0 } => Text("coverage.routeFactsNone"),
            { } c when c.RouteFactsSessions < c.TotalSessions => Text("coverage.routeFactsPartial",
                ("recorded", Number(c.RouteFactsSessions)), ("total", Number(c.TotalSessions)), ("total_count", c.TotalSessions),
                ("since", c.OldestRouteFactsAt is { } recorded ? DateText.MediumDate(TimeZoneInfo.ConvertTime(recorded, zone).DateTime) : AdminText.None)),
            _ => null,
        };
        return new(cards, [.. sections], notice);
    }

    private static InsightHistoryFilter ClientHistory(InsightClient client, InsightHistoryFilter scope) => scope with
    {
        ClientName = string.IsNullOrEmpty(client.ClientName) ? "unknown" : client.ClientName,
        DevicePlatform = string.IsNullOrEmpty(client.DevicePlatform) ? "unknown" : client.DevicePlatform,
    };

    private static InsightSection Matrix(InsightDevices data, InsightHistoryFilter scope)
    {
        string[] codecs = data.Codecs ?? [];
        InsightRow Client(InsightClient c)
        {
            var cells = codecs.Select(codec => c.Cells?.FirstOrDefault(r => r.SourceVideoCodec == codec)).ToArray();
            string name = ClientName(c.ClientName);
            return new(name, [.. cells.Select(cell => cell is null ? AdminText.None : Percent(cell.DirectRate)), Percent(c.DirectRate)])
            {
                Detail = c.DevicePlatform,
                Badges = Jellyfin(c.IsJellyfinClient),
                Values = [.. cells.Select(cell => cell?.DirectRate ?? 0)],
                Counts = [.. cells.Select(cell => cell is null ? "" : Number(cell.Sessions)), Number(c.TotalSessions)],
                CellHistory = [.. cells.Select(cell => cell is null ? null : ClientHistory(c, scope) with { SourceVideoCodec = cell.SourceVideoCodec })],
                Tooltips = [.. cells.Select(cell => cell is null ? "" : Text("devices.matrix.cellTooltip",
                    ("client", name), ("codec", Codec(cell.SourceVideoCodec)), ("direct_rate", Rate(cell.DirectRate)),
                    ("sessions", SessionCount(cell.Sessions)), ("transcodes", Number(cell.TranscodeSessions)),
                    ("transcode_count", cell.TranscodeSessions)))],
            };
        }
        return new(Text("devices.matrix.title"), codecs.Length == 0 ? [] : [.. (data.Matrix ?? []).Select(Client)],
            Text("devices.matrix.subtitle"), [Text("devices.matrix.clientColumn"), .. codecs.Select(Codec), Text("devices.matrix.totalColumn")],
            Wide: true, Empty: Text("devices.matrix.empty")) { Matrix = true };
    }

    private static string Reason(string reason)
    {
        var words = reason.Split('_', StringSplitOptions.RemoveEmptyEntries);
        string key = string.Concat(words.Select((word, index) => index == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..]));
        return Known($"web.admin.activity.reason.{key}.label", reason);
    }

    private static string Codec(string key) => AdminSessionText.Codec(key) ?? AdminText.None;

    private static string Resolution(string key) => key switch
    {
        "4320p" => Text("devices.resolution.fuhd"),
        "2160p" => Text("devices.resolution.uhd"),
        "1080p" or "720p" => key,
        "480p" => Text("devices.resolution.sd"),
        _ => Text("devices.resolution.unknown"),
    };

    private static string Hardware(string key) => key.ToLowerInvariant() switch
    {
        "software" or "none" => Text("devices.hwAccel.software"),
        "unknown" or "" => Text("devices.hwAccel.unknown"),
        "videotoolbox" => "VideoToolbox",
        _ => key.ToUpperInvariant(),
    };

    private static InsightSection DeviceList(string title, InsightTally[]? values, int series, Func<string, string> label,
        string empty = "resolution.empty", long? total = null) =>
        new(Text("devices." + title), [.. (values ?? []).Select(r => new InsightRow(label(r.Key),
            total is null ? [SessionCount(r.Sessions)] : [SessionCount(r.Sessions),
                Percent(total > 0 ? r.Sessions / (double)total.Value : 0)], r.Sessions))],
            Empty: Text("devices." + empty)) { Series = series };

    private static string TrackLanguage(string key) =>
        key == "unknown" ? AppText.Get("web.languageName.unknown") : TrackText.LanguageName(key);

    private static string TrackLabel(string group, string key) =>
        Known("web.admin.insights.devices." + group + "." + key, Text("devices.hwAccel.unknown"));

    private static InsightSection SubtitleUsage(InsightTrackUse sub) =>
        new(Text("devices.subtitles.title"), [], sub.Sessions == 0 ? Text("devices.subtitles.noFacts") : Text("devices.subtitles.summary",
            ("percent", Rate((double)sub.SubtitledSessions / sub.Sessions)), ("subtitled", Number(sub.SubtitledSessions)),
            ("total", Number(sub.Sessions)), ("total_count", sub.Sessions)), Wide: true)
        {
            Groups = [
                DeviceList("languages", sub.Languages, 0, TrackLanguage, "subtitles.empty", sub.SubtitledSessions),
                DeviceList("subtitles.deliveryTitle", sub.Deliveries, 1, key => TrackLabel("subtitles.delivery", key switch
                {
                    "burn_in" => "burnIn",
                    "hls_rendition" => "hlsRendition",
                    _ => key,
                }), "subtitles.empty") with
                {
                    Footer = sub.ForcedSessions + sub.HearingImpairedSessions == 0 ? null : Text("devices.subtitles.flags",
                        ("forced", Number(sub.ForcedSessions)), ("hearing_impaired", Number(sub.HearingImpairedSessions))),
                },
            ],
        };

    private static InsightSection AudioUsage(InsightTrackUse audio) =>
        new(Text("devices.audio.title"), [], Text(audio.Sessions > 0 ? "devices.audio.subtitle" : "devices.subtitles.noFacts"), Wide: true)
        {
            Groups = [
                DeviceList("languages", audio.Languages, 0, TrackLanguage, total: audio.Sessions),
                DeviceList("audio.decisionTitle", audio.Decisions, 1, key => TrackLabel("audio.decision", key)),
                DeviceList("audio.channelsTitle", audio.DeliveredChannels, 2, key => TrackLabel("audio.channels", key)),
            ],
        };
}
