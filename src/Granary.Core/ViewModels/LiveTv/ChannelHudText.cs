using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>What the player says of the program on the channel, over the picture (the web's <c>ChannelHud.tsx</c>).</summary>
public sealed record ChannelHudText
{
    public static ChannelHudText Empty { get; } = new();

    /// <summary>The guide has something on; without, the header says that there are no listings.</summary>
    public bool HasProgram { get; private init; }

    public string Heading { get; private init; } = "";

    public TvProgramMark Mark { get; private init; }

    /// <summary>"8:00 PM – 9:30 PM".</summary>
    public string Times { get; private init; } = "";

    public string EpisodeLine { get; private init; } = "";

    /// <summary>"37m left"; empty once it is over.</summary>
    public string TimeLeft { get; private init; } = "";

    public string NextTime { get; private init; } = "";

    /// <summary>What follows, with its episode after it.</summary>
    public string NextHeading { get; private init; } = "";

    public bool HasEpisodeLine => EpisodeLine.Length > 0;

    public bool HasTimeLeft => TimeLeft.Length > 0;

    public bool HasNext => NextHeading.Length > 0;

    public static ChannelHudText Of(TvSlot? slot, TvSlot? next, DateTimeOffset now, TvZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (slot is null)
        {
            return Empty;
        }
        var (start, end) = (slot.Program.StartAt, slot.Program.EndAt);
        bool isOver = now >= end;
        string episode = next is null ? "" : TvText.EpisodeLine(next);
        return new ChannelHudText
        {
            HasProgram = true,
            Heading = TvText.Heading(slot),
            Mark = OnNowText.MarkOf(slot.Program, isOn: !isOver),
            Times = TvText.TimeRange(start, end, zone),
            EpisodeLine = TvText.EpisodeLine(slot),
            TimeLeft = isOver ? "" : TvText.LeftLabel(TvText.TimeLeft(end, now)),
            NextTime = next is null ? "" : zone.Time(next.Program.StartAt),
            NextHeading = next is null ? "" : TvText.Heading(next) + (episode.Length > 0 ? TvText.Separator + episode : ""),
        };
    }
}
