using System.Globalization;
using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Guide;

/// <summary>What a cell of the guide holds.</summary>
public enum GuideCellKind
{
    Program,

    /// <summary>A run of short programs shown as one entry, with a count and no title.</summary>
    Block,

    /// <summary>A live channel's time its guide says nothing of: the channel plays as always.</summary>
    Unlisted,

    /// <summary>Nothing to show, and whatever this build does not know.</summary>
    Unavailable,
}

/// <summary>A part of a channel's time in the guide.</summary>
/// <param name="Key">
/// What it is known by from read to read: a program by its id and own start, never by the cell's, which the server cuts to the
/// time asked for. Time with no program has only its start.
/// </param>
/// <param name="Start">The cell's own start and <paramref name="End"/>: a program can begin before it and go on after it.</param>
public sealed record GuideCell(string Key, GuideCellKind Kind, DateTimeOffset Start, DateTimeOffset End, TvProgram? Program = null, TvGuideBlock? Block = null,
    TvProgramSummary? Summary = null)
{
    /// <summary>The program's or the run's own times, whatever part of them the cell is.</summary>
    public GuideSpan Times => Kind switch
    {
        GuideCellKind.Program => new GuideSpan(Program!.StartAt, Program.EndAt),
        GuideCellKind.Block => new GuideSpan(Block!.StartAt, Block.EndAt),
        _ => new GuideSpan(Start, End),
    };

    public bool Holds(DateTimeOffset at) => Start <= at && at < End;

    /// <summary>The instant inside it that moves up and down keep to: now, when it holds that.</summary>
    public DateTimeOffset AnchorAt(DateTimeOffset now) => now < Start ? Start : now < End ? now : End - TimeSpan.FromTicks(1);

    internal static GuideCell Of(string channelId, TvGuideCell cell, IReadOnlyDictionary<string, TvProgramSummary>? summaries) => cell switch
    {
        { Status: "program", Program: { } program } => new GuideCell($"{channelId}:program:{program.Id}@{Instant(program.StartAt)}",
            program.IsUnlisted ? GuideCellKind.Unlisted : GuideCellKind.Program, cell.StartAt, cell.EndAt, program,
            Summary: program.MediaItemId is { } item ? summaries?.GetValueOrDefault(item) : null),
        { Status: "block", Block: { } block } => new GuideCell($"{channelId}:block:{Instant(block.StartAt)}", GuideCellKind.Block, cell.StartAt, cell.EndAt, Block: block),
        _ => Gap(channelId, cell.StartAt, cell.EndAt),
    };

    internal static GuideCell Gap(string channelId, DateTimeOffset start, DateTimeOffset end) =>
        new($"{channelId}:{Instant(start)}", GuideCellKind.Unavailable, start, end);

    // Whether two cells are parts of one thing. Two different runs side by side are two cells.
    internal bool IsOneWith(GuideCell other) => Kind == other.Kind && Kind switch
    {
        GuideCellKind.Program or GuideCellKind.Unlisted => Program!.Id == other.Program!.Id,
        GuideCellKind.Block => Block!.StartAt == other.Block!.StartAt,
        _ => true,
    };

    private static string Instant(DateTimeOffset at) => at.UtcTicks.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A channel with its cells, which tile the time held for it.</summary>
public sealed record GuideRow(TvChannel Channel, IReadOnlyList<GuideCell> Cells, GuideSpan Held)
{
    /// <summary>The cell that holds <paramref name="at"/>, or the nearest one outside the time held; -1 without cells.</summary>
    public int IndexAt(DateTimeOffset at)
    {
        int low = 0;
        int high = Cells.Count - 1;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (Cells[middle].End <= at)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }
        return high < 0 ? -1 : low;
    }

    public GuideCell? CellAt(DateTimeOffset at) => IndexAt(at) is var index and >= 0 ? Cells[index] : null;

    public int IndexOf(string cellKey)
    {
        for (int index = 0; index < Cells.Count; index++)
        {
            if (Cells[index].Key == cellKey)
            {
                return index;
            }
        }
        return -1;
    }

    public GuideCell? Find(string cellKey) => IndexOf(cellKey) is var index and >= 0 ? Cells[index] : null;
}

/// <summary>A row being put together from several answers.</summary>
internal sealed class GuideRowBuilder(TvChannel channel)
{
    private readonly List<GuideCell> _cells = [];

    public TvChannel Channel { get; } = channel;

    public DateTimeOffset? End => _cells.Count > 0 ? _cells[^1].End : null;

    /// <summary>
    /// Joins what <paramref name="next"/> has past the row's end: it extends the last cell when both are of one thing, the usual case
    /// of a program cut in two, and otherwise starts where the row ends. The row never has an overlap.
    /// </summary>
    public void Append(GuideCell next)
    {
        if (_cells.Count == 0)
        {
            _cells.Add(next);
            return;
        }
        var last = _cells[^1];
        if (next.End <= last.End)
        {
            return;
        }
        if (next.Start <= last.End && last.IsOneWith(next))
        {
            _cells[^1] = last with { End = next.End };
            return;
        }
        if (next.Start < last.End)
        {
            next = next.Kind == GuideCellKind.Unavailable ? GuideCell.Gap(Channel.Id, last.End, next.End) : next with { Start = last.End };
        }
        // A schedule that changed between two answers can name a program twice; two cells are never known by one key.
        _cells.Add(_cells.Exists(cell => cell.Key == next.Key) ? next with { Key = $"{next.Key}@{next.Start.UtcTicks}" } : next);
    }

    /// <summary>
    /// The row over <paramref name="held"/>. Time with nothing to show keeps the key it had in <paramref name="before"/>: its start is
    /// wherever the time held begins, and the viewer's pick and focus would be lost each time that moves.
    /// </summary>
    public GuideRow Build(GuideSpan held, GuideRow? before = null)
    {
        if ((End ?? held.From) is var covered && covered < held.To)
        {
            Append(GuideCell.Gap(Channel.Id, covered, held.To));
        }
        if (before is not null)
        {
            KeepGapKeys(before);
        }
        return new GuideRow(Channel, _cells, held);
    }

    private void KeepGapKeys(GuideRow before)
    {
        var gaps = before.Cells.Where(cell => cell.Kind == GuideCellKind.Unavailable).ToList();
        if (gaps.Count == 0)
        {
            return;
        }
        var taken = _cells.Select(cell => cell.Key).ToHashSet(StringComparer.Ordinal);
        int next = 0;
        for (int index = 0; index < _cells.Count; index++)
        {
            var cell = _cells[index];
            if (cell.Kind != GuideCellKind.Unavailable)
            {
                continue;
            }
            while (next < gaps.Count && gaps[next].End <= cell.Start)
            {
                next++;
            }
            if (next == gaps.Count || gaps[next].Start >= cell.End)
            {
                continue;
            }
            string key = gaps[next++].Key;
            if (key != cell.Key && taken.Add(key))
            {
                taken.Remove(cell.Key);
                _cells[index] = cell with { Key = key };
            }
        }
    }
}
