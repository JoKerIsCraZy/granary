using System.Text.RegularExpressions;
using Granary.Core.Texts;

namespace Granary.Core.LiveTv;

/// <summary>
/// The time zone Live TV shows its times in, by its IANA id, and how zones are named (the web's <c>lib/tv/timeZone.ts</c>).
/// </summary>
public sealed partial class TvZone
{
    private static readonly string[] AbbreviationLocales = ["en-US", "en-GB", "en-AU", "en-IN"];

    // Zones are whole quarter hours apart, so their hours and days begin on one.
    private static readonly TimeSpan Quarter = TimeSpan.FromMinutes(15);

    private readonly TimeZoneInfo _zone;

    private TvZone(string id, TimeZoneInfo zone)
    {
        Id = id;
        _zone = zone;
    }

    /// <summary>The IANA id, "Europe/Zurich".</summary>
    public string Id { get; }

    /// <summary>This PC's own zone.</summary>
    public static TvZone OfDevice() => Of(TimeZoneInfo.Local);

    /// <summary>Every zone a viewer can pick, by its IANA id.</summary>
    public static IReadOnlyList<string> Choices() =>
        [.. TimeZoneInfo.GetSystemTimeZones().Select(IanaId).Append("UTC").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>The zone of an IANA id; null when this PC does not know it.</summary>
    public static TvZone? Find(string? id) =>
        !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? new TvZone(id, zone) : null;

    /// <summary>The wall clock in the zone at <paramref name="at"/>, for <see cref="DateText"/>.</summary>
    public DateTime At(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, _zone).DateTime;

    /// <summary>"9:00 PM": <paramref name="at"/> on the zone's clock, to the second when <paramref name="seconds"/>.</summary>
    public string Time(DateTimeOffset at, bool seconds = false) =>
        DateText.Format(At(at), seconds ? DateText.HourMinuteSecond : DateText.HourMinute);

    /// <summary>"Thursday, December 3", or "Thu, Dec 3" when <paramref name="isShort"/>.</summary>
    public string Day(DateTimeOffset at, bool isShort = false) =>
        DateText.Format(At(at), isShort ? DateText.WeekdayMonthDay : DateText.LongWeekdayMonthDay);

    /// <summary>The first instant after <paramref name="at"/> that is on the hour in the zone, whose offset need not be whole hours.</summary>
    public DateTimeOffset NextHour(DateTimeOffset at)
    {
        var next = QuarterAfter(at);
        for (int step = 0; step < 8 && At(next).Minute != 0; step++)
        {
            next += Quarter;
        }
        return next;
    }

    /// <summary>
    /// The first instant after <paramref name="at"/>, and before <paramref name="end"/>, that another day begins at in the zone; null
    /// when none does. Where the clocks change at midnight a day begins at another hour.
    /// </summary>
    public DateTimeOffset? NextDay(DateTimeOffset at, DateTimeOffset end)
    {
        var next = QuarterAfter(at);
        for (var day = At(next - Quarter).Date; next < end; next += Quarter)
        {
            if (At(next).Date != day)
            {
                return next;
            }
        }
        return null;
    }

    /// <summary>
    /// The zone as people call it: "Central European Time". Where the language has no name for it, the one in force at
    /// <paramref name="at"/>, and where it has none at all, the city with its offset.
    /// </summary>
    public string Name(DateTimeOffset at)
    {
        string? generic = NameIn(at, "vvvv");
        if (generic is not null && !OffsetName().IsMatch(generic))
        {
            return generic;
        }
        string? specific = NameIn(at, "zzzz");
        if (specific is not null && !OffsetName().IsMatch(specific))
        {
            return specific;
        }
        string offset = specific ?? generic ?? OffsetAt(at);
        return Id.Contains('/', StringComparison.Ordinal) ? $"{City(Id)} ({offset})" : offset;
    }

    /// <summary>The zone in a few letters, "CET", or its offset where nobody has any for it.</summary>
    public string Abbreviation(DateTimeOffset at)
    {
        string? own = NameIn(at, "z");
        if (own is not null && !OffsetName().IsMatch(own))
        {
            return own;
        }
        // A language abbreviates the zones of its own region only; the English ones are in use everywhere.
        return AbbreviationLocales.Select(locale => IcuDates.ZoneName(locale, Id, at, "z")).FirstOrDefault(name => name is not null && !OffsetName().IsMatch(name))
            ?? own ?? OffsetAt(at);
    }

    /// <summary>The zone in the list to pick from: the city that tells it apart, then its name.</summary>
    public string ChoiceLabel(DateTimeOffset at)
    {
        string name = Name(at);
        string city = City(Id);
        return name.StartsWith(city, StringComparison.Ordinal) ? name : city + TvText.Separator + name;
    }

    private static DateTimeOffset QuarterAfter(DateTimeOffset at) => new(at.UtcTicks - (at.UtcTicks % Quarter.Ticks) + Quarter.Ticks, TimeSpan.Zero);

    private static string City(string id) => id[(id.LastIndexOf('/') + 1)..].Replace('_', ' ');

    private static TvZone Of(TimeZoneInfo zone) => new(IanaId(zone), zone);

    // Windows names its zones its own way ("W. Europe Standard Time"); the server and ICU take IANA's.
    private static string IanaId(TimeZoneInfo zone) =>
        zone.HasIanaId ? zone.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out string? iana) ? iana : "UTC";

    private string? NameIn(DateTimeOffset at, string pattern) => IcuDates.ZoneName(AppText.Language.Formats.IcuName, Id, at, pattern);

    private string OffsetAt(DateTimeOffset at)
    {
        var offset = _zone.GetUtcOffset(at);
        return offset == TimeSpan.Zero ? "GMT" : (offset < TimeSpan.Zero ? "GMT-" : "GMT+") + offset.ToString(@"h\:mm", System.Globalization.CultureInfo.InvariantCulture);
    }

    // "GMT+05:45": what ICU gives a zone it has no name for.
    [GeneratedRegex("^(GMT|UTC)([+\u2212-]|$)")]
    private static partial Regex OffsetName();
}
