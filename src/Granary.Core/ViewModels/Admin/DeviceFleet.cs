using System.Text.RegularExpressions;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;

namespace Granary.Core.ViewModels.Admin;

public sealed record DeviceFilter(string Query = "", string GroupBy = "user", bool OverridesOnly = false, string View = "",
    IReadOnlyList<string>? Platforms = null, IReadOnlyList<string>? Ranges = null, IReadOnlyList<string>? Ages = null)
{
    internal bool ByAccount => Query.Length == 0 && GroupBy == "user" && !OverridesOnly && View.Length == 0
        && Platforms is not { Count: > 0 } && Ranges is not { Count: > 0 } && Ages is not { Count: > 0 };

    internal bool Matches(RegisteredDevice row) =>
        (Platforms is not { Count: > 0 } || Platforms.Contains(row.Platform)) &&
        (Ranges is not { Count: > 0 } || Ranges.Contains(row.Range)) &&
        (Ages is not { Count: > 0 } || Ages.Contains(row.Age)) && row.InView(View) &&
        (string.IsNullOrWhiteSpace(Query) || row.SearchText.Contains(Query.Trim(), StringComparison.OrdinalIgnoreCase));
}

public sealed record RegisteredDevice(DeviceRegistration Device, int Median, DateTimeOffset Now)
{
    public string Name => string.IsNullOrWhiteSpace(Device.DeviceName) ? AppText.Get("web.admin.devices.unnamedDevice") : Device.DeviceName;
    public string Owner => DeviceFleet.UserLabel(Device.Username, Device.Email, Device.UserId);
    public string Platform => DeviceFleet.Platform(Device.DevicePlatform);
    public string PlatformName => AppText.Get($"web.common.devicePlatform.kind.{Platform}");
    public string Version => string.IsNullOrWhiteSpace(Device.ClientBuild) ? Device.ClientVersion ?? ""
        : string.IsNullOrWhiteSpace(Device.ClientVersion) ? Device.ClientBuild : $"{Device.ClientVersion} ({Device.ClientBuild})";
    public string LastUpdate => Device.LastUpdated is { } time
        ? (Now - time).TotalDays >= 30 ? DateText.MediumDate(time.LocalDateTime) : DeviceText.DeviceLastSeen(time, Now)
        : AdminText.None;
    public double? Days => Device.LastUpdated is { } last ? (Now - last).TotalDays : null;
    public bool Anomaly => DeviceFleet.Flagged(Device.OverrideCount, Median, Days);
    public string Age => Days switch { < 1 => "recency24h", < 7 => "recency7d", < 30 => "recency30d", _ => "recencyOlder" };
    public string Range => DeviceFleet.Range(Device.OverrideCount);

    public string Explanation
    {
        get
        {
            int count = Device.OverrideCount;
            string reason = "";
            if (DeviceFleet.Flagged(count, Median, 0))
            {
                reason = Median > 0
                    ? AppText.Get("web.admin.devices.anomaly.detailMedian", ("count", count), ("count_text", AppText.Number(count)),
                        ("platform", PlatformName), ("median", AppText.Number(Median)), ("ratio", AppText.Number(Math.Round((decimal)count / Median, 1))))
                    : AppText.Get("web.admin.devices.anomaly.detailTypical", ("count", count), ("count_text", AppText.Number(count)),
                        ("platform", PlatformName));
            }
            if (Days is > 30 && count > 0)
            {
                int days = (int)Days.Value;
                string stale = AppText.Get("web.admin.devices.anomaly.detailStale", ("days", days), ("days_text", AppText.Number(days)));
                return reason.Length > 0 ? AppText.Get("web.admin.devices.anomaly.detailJoin", ("first", reason), ("second", stale)) : stale;
            }
            return reason;
        }
    }

    internal string SearchText => string.Join(" ", Name, Device.DeviceId, Device.Username, Device.Email, Device.DevicePlatform, Version,
        string.Join(" ", Device.Profiles.Select(p => p.ProfileName + " " + p.ProfileId)));

    internal bool InView(string view) => view switch
    {
        "anomalies" => Anomaly,
        "recent" => Days is < 7,
        "dormant" => Days is > 30,
        "heavyCustomizers" => Device.OverrideCount >= 3,
        // A saved-view hint, as in fleet.ts, never a claim based on a hardware probe.
        "hdr" => Regex.IsMatch(Device.DevicePlatform + " " + Device.DeviceName, "tv|shield", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        _ => true,
    };
}

public sealed record DeviceGroup(string Key, string Title, string? UserId, long Count, long Profiles, long Overrides,
    long Anomalies, bool Expanded, IReadOnlyList<RegisteredDevice> Devices)
{
    public string Meta => AppText.Get("web.admin.devices.group.meta", ("devices", AdminText.Count(Count)),
        ("profiles", AdminText.Count(Profiles)), ("overrides", AdminText.Count(Overrides)));
}

public sealed record DeviceTotals(long Users, long Devices, long Profiles, long Overrides, long WithOverrides,
    IReadOnlyDictionary<string, long> Counts, IReadOnlyList<(int Overrides, int Devices)> Density)
{
    public long Count(string facet) => Counts.GetValueOrDefault(facet);
}

/// <summary>The counts, saved views and platform outlier rule in pages/adminDevices/fleet.ts.</summary>
public static partial class DeviceFleet
{
    public static readonly IReadOnlyList<string> Platforms = ["tv", "mobile", "tablet", "desktop", "unknown"];
    public static readonly IReadOnlyList<string> Ages = ["recency24h", "recency7d", "recency30d", "recencyOlder"];
    public static readonly IReadOnlyList<string> Ranges = ["overrideNone", "1-2", "3-5", "6+"];
    public static readonly IReadOnlyList<string> Views = ["anomalies", "recent", "hdr", "heavyCustomizers", "dormant"];

    [GeneratedRegex(@"tvos|apple tv|android[ _-]?tv|roku|fire ?tv|webos|tizen|\btv\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Television();

    public static string Platform(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "unknown";
        }
        if (Television().IsMatch(value))
        {
            return "tv";
        }
        if (Matches("ipad", "tablet"))
        {
            return "tablet";
        }
        if (Matches("ios", "iphone", "android", "mobile", "phone"))
        {
            return "mobile";
        }
        return Matches("mac", "win", "linux", "desktop", "chrome", "safari", "firefox", "edge", "web", "browser") ? "desktop" : "unknown";

        bool Matches(params string[] names) => names.Any(n => value.Contains(n, StringComparison.OrdinalIgnoreCase));
    }

    internal static string Range(int count) => count switch { 0 => "overrideNone", <= 2 => "1-2", <= 5 => "3-5", _ => "6+" };
    internal static bool Flagged(int count, int median, double? days) =>
        count >= 6 || (median > 0 && count >= 4 && count >= median * 2L) || (days is > 30 && count > 0);

    internal static string UserLabel(string? name, string? email, string id) => !string.IsNullOrWhiteSpace(name) ? name :
        !string.IsNullOrWhiteSpace(email) ? email : AppText.Get("web.admin.devices.group.userFallback", "id", id);

    internal static IReadOnlyList<RegisteredDevice> Register(IReadOnlyList<DeviceRegistration> raw, DateTimeOffset now,
        DeviceSummary? summary = null)
    {
        var medians = summary?.PlatformKinds.DistinctBy(k => k.Kind).ToDictionary(k => k.Kind, k => k.MedianOverrides)
            ?? raw.GroupBy(r => Platform(r.DevicePlatform)).ToDictionary(g => g.Key, g => g.Select(r => r.OverrideCount).Order().ElementAt(g.Count() / 2));
        return raw.Select(d => new RegisteredDevice(d, medians.GetValueOrDefault(Platform(d.DevicePlatform)), now)).ToArray();
    }

    internal static DeviceTotals Totals(DeviceSummary summary)
    {
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var item in summary.PlatformKinds)
        {
            counts[item.Kind] = item.Devices;
        }
        var activity = summary.Activity;
        counts["recency24h"] = activity.Day;
        counts["recency7d"] = activity.Week;
        counts["recency30d"] = activity.Month;
        counts["recencyOlder"] = (long)activity.Older + activity.Unknown;
        counts["anomalies"] = summary.FlaggedDevices;
        counts["recent"] = (long)activity.Day + activity.Week;
        counts["dormant"] = activity.Older;
        counts["hdr"] = summary.HdrCapable;
        long total = 0, customized = 0;
        foreach (var item in summary.OverrideCounts)
        {
            string range = Range(item.Overrides);
            counts[range] = counts.GetValueOrDefault(range) + item.Devices;
            if (item.Overrides > 0)
            {
                customized += item.Devices;
            }
            if (item.Overrides >= 3)
            {
                counts["heavyCustomizers"] = counts.GetValueOrDefault("heavyCustomizers") + item.Devices;
            }
            total = checked(total + (long)item.Overrides * item.Devices);
        }
        return new DeviceTotals(summary.Accounts, summary.Devices, summary.Profiles, total, customized, counts,
            summary.OverrideCounts.Select(i => (i.Overrides, i.Devices)).OrderByDescending(i => i.Overrides).ToArray());
    }

    internal static DeviceTotals Totals(IReadOnlyList<RegisteredDevice> rows)
    {
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            counts[row.Platform] = counts.GetValueOrDefault(row.Platform) + 1;
            counts[row.Range] = counts.GetValueOrDefault(row.Range) + 1;
            counts[row.Age] = counts.GetValueOrDefault(row.Age) + 1;
            foreach (var key in Views)
            {
                if (row.InView(key))
                {
                    counts[key] = counts.GetValueOrDefault(key) + 1;
                }
            }
        }
        return new DeviceTotals(rows.Select(d => d.Device.UserId).Distinct().Count(), rows.Count, rows.Sum(d => (long)d.Device.Profiles.Count),
            rows.Sum(d => (long)d.Device.OverrideCount), rows.Count(d => d.Device.OverrideCount > 0), counts,
            rows.GroupBy(r => r.Device.OverrideCount).OrderByDescending(g => g.Key).Select(g => (g.Key, g.Count())).ToArray());
    }

    internal static IReadOnlyList<DeviceGroup> Groups(IEnumerable<RegisteredDevice> filtered, string groupBy, IReadOnlySet<string> open)
    {
        var list = filtered.GroupBy(r => groupBy switch { "platform" => r.Platform, "activity" => r.Age, _ => r.Device.UserId })
            .Select(group =>
            {
                var rows = group.OrderByDescending(r => r.Device.LastUpdated).ToArray();
                string title = groupBy switch
                {
                    "platform" => rows[0].PlatformName,
                    "activity" => AppText.Get($"web.admin.devices.group.{Activity(group.Key)}"),
                    _ => rows[0].Owner,
                };
                return new DeviceGroup(group.Key, title, groupBy == "user" ? group.Key : null, rows.Length,
                    rows.Sum(d => (long)d.Device.Profiles.Count), rows.Sum(d => (long)d.Device.OverrideCount),
                    rows.Count(r => r.Anomaly), open.Contains(group.Key), rows);
            });
        return groupBy switch
        {
            "platform" => list.OrderBy(g => Platforms.ToList().IndexOf(g.Key)).ToArray(),
            "activity" => list.OrderBy(g => Ages.ToList().IndexOf(g.Key)).ToArray(),
            _ => list.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToArray(),
        };

        static string Activity(string key) => key switch
        {
            "recency24h" => "last24h",
            "recency7d" => "thisWeek",
            "recency30d" => "thisMonth",
            _ => "older",
        };
    }
}
