using System.Globalization;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv;

public enum TvFactStyle
{
    Plain,

    /// <summary>What the program is, with the color its kind is told by.</summary>
    Kind,

    /// <summary>In the quieter text color.</summary>
    Muted,
    Live,

    /// <summary>A premiere or a first airing.</summary>
    New,

    /// <summary>The star rating, after a star.</summary>
    Stars,
}

/// <summary>One of a program's short facts.</summary>
/// <param name="Label">What a screen reader says for it.</param>
/// <param name="Color">The kind's color; only with <see cref="TvFactStyle.Kind"/>.</param>
public sealed record TvFact(string Text, TvFactStyle Style, string Label, TvChannelColor? Color = null)
{
    public TvFact(string text, TvFactStyle style)
        : this(text, style, text)
    {
    }
}

/// <summary>A program that follows: when, and what.</summary>
public sealed record TvUpNext(string Time, string Heading);

/// <summary>Everyone who did one thing for a program: "Cast", and their names in one line.</summary>
public sealed record TvCreditLine(string Role, string Names);

/// <summary>
/// What the details of a program say at one moment (the web's <c>ProgramPanel.tsx</c> and <c>ProgramFacts.tsx</c>).
/// </summary>
public sealed record ProgramDetailsText
{
    private const int MostUpNext = 3;
    private const int MostGenres = 3;

    /// <summary>It runs now. A program that ended while the next read is on its way is not said to be on.</summary>
    public bool IsOn { get; private init; }

    /// <summary>"8:00 PM – 9:30 PM", with its day before it when it is not on now.</summary>
    public string When { get; private init; } = "";

    public string Heading { get; private init; } = "";

    public string EpisodeLine { get; private init; } = "";

    /// <summary>How far it is, in whole percent, and "37m left"; only while it is on.</summary>
    public int Percent { get; private init; }

    public string TimeLeft { get; private init; } = "";

    /// <summary>"Up next on 12 Daily News", or "After this on …" for a program that is not on now.</summary>
    public string UpNextTitle { get; private init; } = "";

    public bool HasEpisodeLine => EpisodeLine.Length > 0;

    public static ProgramDetailsText Of(TvChannel channel, TvSlot slot, DateTimeOffset now, TvZone zone)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(zone);
        var (start, end) = (slot.Program.StartAt, slot.Program.EndAt);
        bool isOn = start <= now && now < end;
        string range = TvText.TimeRange(start, end, zone);
        return new ProgramDetailsText
        {
            IsOn = isOn,
            When = isOn ? range : zone.Day(start, isShort: true) + TvText.Separator + range,
            Heading = TvText.Heading(slot),
            EpisodeLine = TvText.EpisodeLine(slot),
            Percent = isOn ? (int)Math.Round(TvProgramTimes.Progress(start, end, now) * 100, MidpointRounding.AwayFromZero) : 0,
            TimeLeft = isOn ? TvText.LeftLabel(TvText.TimeLeftExact(end, now)) : "",
            UpNextTitle = AppText.Get(isOn ? "web.tv.detail.upNext" : "web.tv.detail.afterThis", ("channel", TvText.ChannelName(channel))),
        };
    }

    /// <summary>
    /// Its kind, rating, length, that it is live, up to three genres (the guide's categories for one the library does not
    /// know), whether it is new or a premiere, and its star rating. Its year is in its title.
    /// </summary>
    public static IReadOnlyList<TvFact> FactsOf(TvSlot slot, bool isOn)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var (program, summary) = slot;
        var facts = new List<TvFact>();
        string? kind = TvText.KindName(program.Kind);
        if (kind is not null)
        {
            facts.Add(new TvFact(kind, TvFactStyle.Kind, kind, TvChannelColors.ForKind(program.Kind)));
        }
        if ((string.IsNullOrEmpty(summary?.ContentRating) ? program.Rating : summary.ContentRating) is { Length: > 0 } rating)
        {
            facts.Add(new TvFact(rating, TvFactStyle.Plain));
        }
        facts.Add(new TvFact(summary?.Runtime is > 0 and int runtime ? DetailRuntime(runtime) : TvText.SlotLength(program.StartAt, program.EndAt), TvFactStyle.Muted));
        var mark = OnNowText.MarkOf(program, isOn);
        if (mark == TvProgramMark.Live)
        {
            facts.Add(new TvFact(AppText.Upper(AppText.Get("web.tv.detail.live")), TvFactStyle.Live, AppText.Get("web.tv.detail.live")));
        }
        // A guide's categories are not always tidy: no blanks, each once, and not the kind's own name again.
        facts.AddRange((summary?.Genres is { Count: > 0 } genres ? genres : program.Categories ?? [])
            .Select(name => name.Trim()).Where(name => name.Length > 0).Distinct(StringComparer.Ordinal).Take(MostGenres)
            .Where(name => !string.Equals(name, kind, StringComparison.CurrentCultureIgnoreCase)).Select(name => new TvFact(name, TvFactStyle.Muted)));
        if (OnNowText.MarkOf(program, isOn: false) is var airing and not TvProgramMark.None)
        {
            string text = AppText.Get(airing == TvProgramMark.Premiere ? "web.tv.detail.premiere" : "web.tv.onNow.new");
            facts.Add(new TvFact(AppText.Upper(text), TvFactStyle.New, text));
        }
        if (program.StarRating is { Length: > 0 } stars)
        {
            facts.Add(new TvFact(stars, TvFactStyle.Stars, AppText.Get("web.tv.detail.starRating", ("rating", stars))));
        }
        return facts;
    }

    /// <summary>
    /// The next programs, to the minute, or all to the second when two of them start inside one minute, or with the zone when the
    /// clocks go back between them: no time is said twice.
    /// </summary>
    public static IReadOnlyList<TvUpNext> UpNextOf(IReadOnlyList<TvSlot> upcoming, TvZone zone)
    {
        ArgumentNullException.ThrowIfNull(upcoming);
        ArgumentNullException.ThrowIfNull(zone);
        var next = upcoming.Where(slot => !slot.Program.IsUnlisted).Take(MostUpNext).ToList();
        Func<DateTimeOffset, string>[] ways =
        [
            at => zone.Time(at), at => zone.Time(at, seconds: true), at => $"{zone.Time(at)} {zone.Abbreviation(at)}",
            at => $"{zone.Time(at, seconds: true)} {zone.Abbreviation(at)}",
        ];
        var time = ways.FirstOrDefault(way => next.Select(slot => way(slot.Program.StartAt)).Distinct(StringComparer.Ordinal).Count() == next.Count, ways[^1]);
        return [.. next.Select(slot => new TvUpNext(time(slot.Program.StartAt), TvText.Heading(slot)))];
    }

    /// <summary>Each role once, in the order the guide first names it, with its names in the guide's order.</summary>
    public static IReadOnlyList<TvCreditLine> CreditsOf(IReadOnlyList<TvProgramCredit>? credits) =>
        [.. (credits ?? []).GroupBy(credit => credit.Role, StringComparer.Ordinal)
            .Select(role => (Name: TvText.RoleName(role.Key), Names: role.Select(credit => credit.Name)))
            .Where(role => role.Name is not null)
            .Select(role => new TvCreditLine(role.Name!, TextList.And([.. role.Names])))];

    private static string DetailRuntime(int minutes) => Detail.DetailText.Runtime(minutes) ?? minutes.ToString(CultureInfo.CurrentCulture);
}
