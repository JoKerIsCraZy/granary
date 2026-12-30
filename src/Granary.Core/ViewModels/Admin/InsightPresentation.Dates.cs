using System.Globalization;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

internal static partial class InsightPresentation
{
    private sealed record Sample<T>(string Label, string Title, DateOnly? Date, T? Reading) where T : class
    {
        public InsightPoint Point(double[] values) => new(Label, values, Title, Date);
    }

    private static DateOnly? ParseDay(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    // insightsHelpers.buildActivityBucketGrid follows Postgres date_trunc in the requested time zone.
    // End is exclusive. Counting local calendar days keeps the columns even through a daylight saving change.
    private static Sample<InsightBucket>[] ActivityGrid(InsightBucket[]? readings, DateTimeOffset? from, DateTimeOffset? to,
        string? tz, string? unit)
    {
        var zone = tz is not null && TimeZoneInfo.TryFindSystemTimeZoneById(tz, out var found) ? found : TimeZoneInfo.Utc;
        DateOnly Day(DateTimeOffset value) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, zone).DateTime);
        DateOnly? start = from is { } first ? Day(first) : null;
        DateOnly? end = to is { } last && last > DateTimeOffset.MinValue ? Day(last.AddTicks(-1)) : null;
        if (start is { } day)
        {
            start = unit switch
            {
                "week" => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
                "month" => day.AddDays(1 - day.Day),
                _ => day,
            };
        }
        return CalendarGrid(readings ?? [], b => b.LabelDate, start, end, unit ?? "day");
    }

    // Daily server metrics span exactly the first to last UTC sample. AI provides its own tracking window.
    private static Sample<T>[] DailyGrid<T>(T[] readings, Func<T, string> key, DateOnly? first = null, DateOnly? last = null)
        where T : class => readings.Length == 0 ? [] : CalendarGrid(readings, key,
            first ?? ParseDay(key(readings[0])), last ?? ParseDay(key(readings[^1])), null);

    private static Sample<T>[] CalendarGrid<T>(T[] readings, Func<T, string> key, DateOnly? start, DateOnly? end, string? unit)
        where T : class
    {
        if (readings.Length == 0)
        {
            return [];
        }
        string skeleton = unit switch { "month" => DateText.ShortMonthYear, null => DateText.MediumDay, _ => DateText.MonthDay };
        Sample<T> SampleFor(string label, DateOnly? date, T? reading) => new(label,
            date is { } day ? DateText.Format(day.ToDateTime(TimeOnly.MinValue), skeleton) : label, date, reading);
        if (start is not { } cursor || end is not { } through)
        {
            return [.. readings.Select(reading => SampleFor(key(reading), ParseDay(key(reading)), reading))];
        }

        var byDate = readings.ToLookup(key);
        var samples = new List<Sample<T>>();
        int limit = unit is null ? 3665 : 4000;
        while (cursor <= through && samples.Count < limit)
        {
            string label = cursor.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            samples.Add(SampleFor(label, cursor, byDate[label].LastOrDefault()));
            int step = unit switch
            {
                "week" => 7,
                "month" => DateTime.DaysInMonth(cursor.Year, cursor.Month),
                _ => 1,
            };
            if (through.DayNumber - cursor.DayNumber < step)
            {
                break;
            }
            cursor = cursor.AddDays(step);
        }
        return [.. samples];
    }

    // InsightsPlaysChart.tsx is shared by the title and person detail sheets.
    internal static InsightSection DetailPlays(InsightBucket[]? buckets, DateTimeOffset? from, DateTimeOffset? to, string? tz,
        string? unit, string empty)
    {
        var grid = ActivityGrid(buckets, from, to, tz, unit);
        return Graph("detail.playsOverTime", null,
        [
            new("", [Text("activity.volume.metricPlays")], [.. grid.Select(p => p.Point([p.Reading?.Plays ?? 0]))])
            {
                Height = 150,
                IsEmpty = !grid.Any(p => p.Reading?.Plays > 0),
                Empty = empty,
            },
        ]);
    }

    internal static InsightSection Protocol(InsightDevices data)
    {
        var grid = ActivityGrid(data.ProtocolBuckets, data.From, data.To, data.Tz, data.BucketUnit);
        return Graph("devices.protocol.title", "devices.protocol.subtitle",
        [
            new("", [Text("devices.protocol.silo"), Text("devices.protocol.jellyfin")],
                [.. grid.Select(p => p.Point([p.Reading?.NativeSessions ?? 0, p.Reading?.JellyfinSessions ?? 0]))])
            {
                IsEmpty = !grid.Any(p => p.Reading is { NativeSessions: > 0 } or { JellyfinSessions: > 0 }),
                TotalLabel = Text("devices.protocol.total"),
                Empty = Text("devices.resolution.empty"),
            },
        ], false);
    }
}
