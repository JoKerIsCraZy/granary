using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// What a card or a row of On Now says about one channel at one moment (the web's <c>components/tv/onNowText.ts</c>). A record,
/// so a card whose words did not change tells its view nothing.
/// </summary>
public sealed record OnNowText
{
    /// <summary>The program's title, that no guide lists it, or that nothing is on.</summary>
    public string Heading { get; private init; } = "";

    /// <summary>The episode of a series, else its genres and rating.</summary>
    public string SecondLine { get; private init; } = "";

    /// <summary>A program with a title is on.</summary>
    public bool HasProgram { get; private init; }

    /// <summary>The channel plays, and no guide says what.</summary>
    public bool IsUnlisted { get; private init; }

    /// <summary>
    /// The program ran out and the next read has not answered yet: the card stops counting it down instead of holding a full bar.
    /// </summary>
    public bool IsEnded { get; private init; }

    public TvProgramMark Mark { get; private init; }

    /// <summary>"37m left", while the program is on.</summary>
    public string TimeLeft { get; private init; } = "";

    /// <summary>How far the program is, in whole percent.</summary>
    public int Percent { get; private init; }

    /// <summary>"8:00 PM – 9:30 PM".</summary>
    public string TimeRange { get; private init; } = "";

    /// <summary>When the next program starts and what it is called; empty when nothing follows.</summary>
    public string NextTime { get; private init; } = "";

    public string NextHeading { get; private init; } = "";

    /// <summary>"The Late Show, Tomorrow 1:00 AM": the later program a search found the channel by; empty otherwise.</summary>
    public string Match { get; private init; } = "";

    /// <summary>What picking it does: "Show The Glass Horizon, Fri 8:00 PM, in the guide".</summary>
    public string MatchLabel { get; private init; } = "";

    public DateTimeOffset? MatchStart { get; private init; }

    /// <summary>The channel shows something, listed or not.</summary>
    public bool Plays => HasProgram || IsUnlisted;

    public bool ShowsProgress => HasProgram && !IsEnded;

    public bool HasSecondLine => SecondLine.Length > 0;

    public bool HasTimeLeft => TimeLeft.Length > 0;

    public bool HasMatch => Match.Length > 0;

    /// <summary>The next program is named, in place of the search's.</summary>
    public bool ShowsNext => !HasMatch && NextHeading.Length > 0;

    /// <summary>"Nothing after this": never of a channel whose programs nobody lists.</summary>
    public bool ShowsNothingNext => !HasMatch && !IsUnlisted && NextHeading.Length == 0;

    /// <summary>Nothing is on, and that is all there is to say of the channel's time.</summary>
    public bool IsOffAir => !Plays;

    public static OnNowText Of(TvOnNowItem item, DateTimeOffset now, TvZone zone)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(zone);
        bool unlisted = item.Now?.Program.IsUnlisted == true;
        var slot = unlisted ? null : item.Now;
        var next = unlisted || item.Next?.Program.IsUnlisted == true ? null : item.Next;
        var text = new OnNowText
        {
            IsUnlisted = unlisted,
            NextTime = next is null ? "" : zone.Time(next.Program.StartAt),
            NextHeading = next is null ? "" : TvText.Heading(next),
        };
        text = WithMatch(text, item.Channel, now, zone);
        if (slot is null)
        {
            return text with { Heading = AppText.Get(unlisted ? "tv.guide.noListings" : "web.tv.onNow.reason.noProgram") };
        }
        var (start, end) = (slot.Program.StartAt, slot.Program.EndAt);
        bool ended = now >= end;
        return text with
        {
            HasProgram = true,
            Heading = TvText.Heading(slot),
            SecondLine = TvText.SecondLine(slot),
            IsEnded = ended,
            Mark = MarkOf(slot.Program, isOn: !ended),
            TimeLeft = ended ? "" : TvText.LeftLabel(TvText.TimeLeft(end, now)),
            Percent = (int)Math.Round(TvProgramTimes.Progress(start, end, now) * 100, MidpointRounding.AwayFromZero),
            TimeRange = TvText.TimeRange(start, end, zone),
        };
    }

    public static TvProgramMark MarkOf(TvProgram program, bool isOn)
    {
        ArgumentNullException.ThrowIfNull(program);
        return isOn && program.IsLive ? TvProgramMark.Live
            : program.IsPremiere == true ? TvProgramMark.Premiere
            : program.IsNew ? TvProgramMark.New : TvProgramMark.None;
    }

    // Only a program that has not begun: what is on now does not say why the search lists the channel.
    private static OnNowText WithMatch(OnNowText text, TvChannel channel, DateTimeOffset now, TvZone zone)
    {
        if (channel.Matched is not { By: "upcoming", ProgramTitle: { Length: > 0 } title, ProgramStartAt: { } start } || start <= now)
        {
            return text;
        }
        string time = TvText.UpcomingTime(start, now, zone);
        return text with
        {
            Match = AppText.Get("tv.search.upcoming", ("title", title), ("time", time)),
            MatchLabel = AppText.Get("web.tv.search.showInGuide", ("title", title), ("time", time)),
            MatchStart = start,
        };
    }
}
