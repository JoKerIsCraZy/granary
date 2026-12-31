using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>What follows on the channel: a program, or a run of short ones the guide shows as one entry.</summary>
/// <param name="ShortPrograms">How many programs the run holds; null for a program.</param>
public sealed record TvPanelNext(DateTimeOffset Start, TvSlot? Slot, int? ShortPrograms = null);

/// <summary>
/// What the details of a program are drawn from: a stretch of one channel's time, and what is on in it (the web's
/// <c>components/tv/panelData.ts</c>).
/// </summary>
/// <param name="Slot">The program in that time; null when nothing is scheduled, and for a run of short programs.</param>
/// <param name="Start">The program's own start and <paramref name="End"/>, or the run's.</param>
/// <param name="IsOnAir">The channel shows this now, as the page saw it last.</param>
/// <param name="ShortPrograms">How many programs the time holds when it is a run of short ones, which has no title of its own.</param>
/// <param name="Playing">What plays inside a run that is on air, once the page has asked: the guide does not say.</param>
/// <param name="IsUnlisted">A live channel's time that no guide covers.</param>
public sealed record TvPanel(TvChannel Channel, TvSlot? Slot, DateTimeOffset Start, DateTimeOffset End, bool IsOnAir, IReadOnlyList<TvPanelNext> UpNext,
    int? ShortPrograms = null, TvSlot? Playing = null, bool IsUnlisted = false)
{
    /// <summary>How many programs that follow are listed.</summary>
    public const int MostUpNext = 3;

    /// <summary>A program, or a run of short ones, has this time.</summary>
    public bool IsScheduled => Slot is not null || ShortPrograms is not null;

    /// <summary>What a channel shows, from its On Now item. Unlisted time is no program to name.</summary>
    internal static TvPanel Of(TvChannel channel, TvSlot slot, IReadOnlyList<TvSlot> upcoming) => new(channel, slot, slot.Program.StartAt, slot.Program.EndAt, IsOnAir: true,
        [.. upcoming.Where(next => !next.Program.IsUnlisted).Take(MostUpNext).Select(next => new TvPanelNext(next.Program.StartAt, next))]);

    /// <summary>A cell of the guide, with the programs after it on its row.</summary>
    internal static TvPanel Of(GuideRow row, GuideCell cell, DateTimeOffset now)
    {
        var next = cell.Kind == GuideCellKind.Unlisted ? [] : row.Cells.Where(after => after.Start >= cell.End && after.Kind is GuideCellKind.Program or GuideCellKind.Block)
            .Take(MostUpNext).Select(after => new TvPanelNext(after.Start, SlotOf(after), after.Block?.ProgramCount)).ToList();
        return new TvPanel(row.Channel, SlotOf(cell), cell.Times.From, cell.Times.To, cell.Times.Holds(now), next, cell.Block?.ProgramCount, IsUnlisted: cell.Kind == GuideCellKind.Unlisted);
    }

    /// <summary>
    /// What a channel's own read says is playing, when it belongs to the run in <paramref name="cell"/> while that is on air. The read
    /// follows its own clock, and in the moments after a run ends it already names what comes after.
    /// </summary>
    internal static TvSlot? PlayingIn(GuideCell cell, TvSlot? playing, DateTimeOffset now) =>
        cell.Kind == GuideCellKind.Block && playing is { Program.IsUnlisted: false } && cell.Times is var run && run.Holds(now) && run.Holds(playing.Program.StartAt)
            ? playing : null;

    private static TvSlot? SlotOf(GuideCell cell) => cell.Kind == GuideCellKind.Program ? new TvSlot(cell.Program!, cell.Summary) : null;
}
