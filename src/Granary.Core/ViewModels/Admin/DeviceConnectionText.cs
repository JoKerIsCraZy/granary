using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;

namespace Granary.Core.ViewModels.Admin;

/// <summary>Connection-specific observations and learned limits, as on DeviceConnections.tsx.</summary>
public static class DeviceConnectionText
{
    public static string Title(string connection) => connection switch
    {
        "local" or "remote" or "direct" => AppText.Get($"web.admin.common.deviceConnections.{connection}"),
        _ when connection.StartsWith("provider:", StringComparison.Ordinal) =>
            AppText.Get("web.admin.common.deviceConnections.provider", "provider", connection[9..]),
        _ => connection,
    };

    public static IReadOnlyList<string> Lines(DeviceLink link, DateTimeOffset now)
    {
        List<string> lines = [];
        string When(DateTimeOffset? stamp) => stamp is { } date ? DeviceText.DeviceLastSeen(date, now) : AdminText.None;
        if (link.Probe is { } probe)
        {
            string transport = probe.Transport switch
            {
                "wifi" or "ethernet" or "cellular" => AppText.Get($"web.admin.common.deviceConnections.transport.{probe.Transport}"),
                "other" => AppText.Get("web.admin.common.deviceConnections.transport.otherNetwork"),
                _ => probe.Transport ?? AdminText.None,
            };
            lines.Add(AppText.Get("web.admin.common.deviceConnections.probe", ("lower_bound", probe.LowerBound ? "yes" : "no"),
                ("rate", Rate(probe.Kbps)), ("transport", transport), ("measured", When(probe.MeasuredAt))));
        }
        if (link.PlaybackSample is { } sample)
        {
            lines.Add(AppText.Get("web.admin.common.deviceConnections.playbackSample", ("rate", Rate(sample.Kbps)),
                ("seen", When(sample.MeasuredAt))));
        }
        if (link.LearnedLimit is { } limit)
        {
            string until = limit.ExpiresAt is { } expiry ? DateText.MediumDate(expiry.LocalDateTime) : AdminText.None;
            lines.Add(AppText.Get("web.admin.common.deviceConnections.learnedLimit", ("rate", Rate(limit.Kbps)), ("until", until)));
        }
        if (link.PlanSummary is { Diagnostics.ValueKind: JsonValueKind.Object } plan)
        {
            long Read(string key) => plan.Diagnostics.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.Number
                && field.TryGetInt64(out long number) ? Math.Max(0, number) : 0;
            long stalls = Read("stall_count");
            decimal seconds = Math.Round(Read("stall_total_ms") / 1000m, MidpointRounding.AwayFromZero);
            string action = plan.Diagnostics.TryGetProperty("buffering_action", out var field) && field.ValueKind == JsonValueKind.String
                ? field.GetString() ?? "none" : "none";
            string result = action switch
            {
                "ignored" or "lowered" or "restored" or "accepted" or "kept" or "none" =>
                    AppText.Get($"web.admin.common.deviceConnections.bufferingAction.{action}"),
                "timed_out" => AppText.Get("web.admin.common.deviceConnections.bufferingAction.timedOut"),
                "cant_lower" => AppText.Get("web.admin.common.deviceConnections.bufferingAction.cantLower"),
                _ => action,
            };
            var summary = string.Join(" · ",
                AppText.Get("web.admin.common.deviceConnections.stalls", ("count", stalls), ("count_text", AdminText.Count(stalls))),
                AppText.Get("web.admin.common.deviceConnections.bufferingSeconds", ("count", seconds), ("count_text", AppText.Number(seconds))),
                result, When(plan.ReportedAt));
            lines.Add(AppText.Get("web.admin.common.deviceConnections.latestPlayback", "summary", summary));
        }
        return lines;
    }

    internal static string Rate(long kbps) => kbps switch
    {
        < 1000 => AppText.Get("web.common.format.bitrate.kbps", "rate", AdminText.Count(Math.Max(0, kbps))),
        < 10000 => AppText.Get("web.common.format.bitrate.mbps", "rate", NumberText.Decimal((kbps / 100) / 10.0, 1)),
        _ => AppText.Get("web.common.format.bitrate.mbps", "rate", AdminText.Count(kbps / 1000)),
    };
}
