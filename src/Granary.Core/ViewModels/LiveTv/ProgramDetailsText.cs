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

/// <summary>What follows: when, and what.</summary>
public sealed record TvUpNext(string Time, string Heading);

/// <summary>Everyone who did one thing for a program: "Cast", and their names in one line.</summary>
public sealed record TvCreditLine(string Role, string Names);

/// <summary>
/// What the details of a program say at one moment (the web's <c>ProgramPanel.tsx</c> and <c>ProgramFacts.tsx</c>).
/// </summary>
public sealed record ProgramDetailsText
{
    private const int MostGenres = 3;

    /// <summary>It runs now. A program that ended while the next read is on its way is not said to be on.</summary>
    public bool IsOn { get; private init; }

    /// <summary>There is something in this time: a program, or a run of short ones.</summary>
    public bool IsScheduled { get; private init; }

    /// <summary>"8:00 PM – 9:30 PM", with its day before it when it is not on now; empty with nothing scheduled.</summary>
    public string When { get; private init; } = "";

    /// <summary>The same without the day.</summary>
    public string Times { get; private init; } = "";

    public string Heading { get; private init; } = "";

    public string EpisodeLine { get; private init; } = "";

    /// <summary>How far it is, in whole percent, and "37m left"; only while it is on.</summary>
    public int Percent { get; private init; }

    public string TimeLeft { get; private init; } = "";

    /// <summary>"Up next on 12 Daily News", or "After this on …" for a program that is not on now.</summary>
    public string UpNextTitle { get; private init; } = "";

    /// <summary>How long a run of short programs is, and "About 3m each"; empty for anything else.</summary>
    public string RunLength { get; private init; } = "";

    public string RunAverage { get; private init; } = "";

    /// <summary>What plays in the run right now, and "2m left" of it; empty while the page does not know.</summary>
    public string PlayingHeading { get; private init; } = "";

    public string PlayingLeft { get; private init; } = "";

    /// <summary>What stands where a program would say what it is about; empty for a program.</summary>
    public string Note { get; private init; } = "";

    public bool HasEpisodeLine => EpisodeLine.Length > 0;

    public bool IsRun => RunLength.Length > 0;

    public bool IsPlayingKnown => PlayingHeading.Length > 0;

    public static ProgramDetailsText Of(TvPanel panel, DateTimeOffset now, TvZone zone)
    {
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(zone);
        var (start, end) = (panel.Start, panel.End);
        bool isOn = panel.IsOnAir && panel.IsScheduled && start <= now && now < end;
        string range = TvText.TimeRange(start, end, zone);
        var playing = isOn && panel.ShortPrograms is not null && panel.Playing is { } plays && now < plays.Program.EndAt ? plays : null;
        return new ProgramDetailsText
        {
            IsOn = isOn,
            IsScheduled = panel.IsScheduled,
            Times = panel.IsScheduled ? range : "",
            When = !panel.IsScheduled ? "" : isOn ? range : zone.Day(start, isShort: true) + TvText.Separator + range,
            Heading = panel.Slot is { } slot ? TvText.Heading(slot)
                : panel.ShortPrograms is { } run ? TvText.ShortPrograms(run)
                : AppText.Get(panel.IsUnlisted ? "tv.guide.noListings" : "web.tv.cell.unavailable"),
            EpisodeLine = panel.Slot is { } episode ? TvText.EpisodeLine(episode) : "",
            Percent = isOn ? (int)Math.Round(TvProgramTimes.Progress(start, end, now) * 100, MidpointRounding.AwayFromZero) : 0,
            TimeLeft = isOn ? TvText.LeftLabel(TvText.TimeLeftExact(end, now)) : "",
            RunLength = panel.ShortPrograms is null ? "" : TvText.SlotLength(start, end),
            RunAverage = panel.ShortPrograms is { } count ? AppText.Get("web.tv.block.average", ("time", TvText.AverageLength(end - start, count))) : "",
            PlayingHeading = playing is null ? "" : TvText.Heading(playing),
            PlayingLeft = playing is null ? "" : TvText.LeftLabel(TvText.TimeLeftExact(playing.Program.EndAt, now)),
            Note = panel.Slot is null ? NoteOf(panel, playing is not null) : "",
            UpNextTitle = AppText.Get(panel.IsScheduled && !isOn ? "web.tv.detail.afterThis" : "web.tv.detail.upNext", ("channel", TvText.ChannelName(panel.Channel))),
        };
    }

    // Watching is how to see what plays, unless the details name it.
    private static string NoteOf(TvPanel panel, bool isNamed) => AppText.Get(
        panel.IsUnlisted ? "tv.detail.noListingsBody"
        : panel.ShortPrograms is not null ? isNamed ? "web.tv.block.aboutNamed" : "web.tv.block.about"
        : panel.IsOnAir && !panel.Channel.IsLive ? "web.tv.player.nothingPlaying.body"
        : "web.tv.detail.nothingScheduled");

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
    /// What follows, to the minute, or all to the second when two of them start inside one minute, or with the zone when the
    /// clocks go back between them: no time is said twice.
    /// </summary>
    public static IReadOnlyList<TvUpNext> UpNextOf(IReadOnlyList<TvPanelNext> next, TvZone zone)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(zone);
        Func<DateTimeOffset, string>[] ways =
        [
            at => zone.Time(at), at => zone.Time(at, seconds: true), at => $"{zone.Time(at)} {zone.Abbreviation(at)}",
            at => $"{zone.Time(at, seconds: true)} {zone.Abbreviation(at)}",
        ];
        var time = ways.FirstOrDefault(way => next.Select(entry => way(entry.Start)).Distinct(StringComparer.Ordinal).Count() == next.Count, ways[^1]);
        return [.. next.Select(entry => new TvUpNext(time(entry.Start), entry.Slot is { } slot ? TvText.Heading(slot) : TvText.ShortPrograms(entry.ShortPrograms ?? 0)))];
    }

    /// <summary>Each role once, in the order the guide first names it, with its names in the guide's order.</summary>
    public static IReadOnlyList<TvCreditLine> CreditsOf(IReadOnlyList<TvProgramCredit>? credits) =>
        [.. (credits ?? []).GroupBy(credit => credit.Role, StringComparer.Ordinal)
            .Select(role => (Name: TvText.RoleName(role.Key), Names: role.Select(credit => credit.Name)))
            .Where(role => role.Name is not null)
            .Select(role => new TvCreditLine(role.Name!, TextList.And([.. role.Names])))];

    private static string DetailRuntime(int minutes) => Detail.DetailText.Runtime(minutes) ?? minutes.ToString(CultureInfo.CurrentCulture);
}
