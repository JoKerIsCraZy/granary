using Granary.Core.Api.Catalog;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Guide;

/// <summary>
/// A server's guide in memory: <see cref="Count"/> channels c0, c1, … each with a program every hour on the hour, answered as the
/// server does it, cut to the time and the rows asked for.
/// </summary>
internal sealed class FakeGuide(ManualTimeProvider clock) : IGuideSource
{
    public int Count { get; set; } = 200;

    public string Revision { get; set; } = "r1";

    public string? SearchRevision { get; set; }

    public bool IsPartial { get; set; }

    /// <summary>Channels put before the others: the rest move down.</summary>
    public int Added { get; set; }

    /// <summary>Why a search lists these channels.</summary>
    public Dictionary<string, TvSearchMatch> Matches { get; } = [];

    /// <summary>The channels whose hours are runs of ten short programs.</summary>
    public HashSet<string> Runs { get; } = [];

    public DateTimeOffset Now => clock.GetUtcNow();

    public string? LineupRevision { get; set; }

    /// <summary>What was asked for: "18:00+6h 0/50", with the day before it when it is not today.</summary>
    public List<string> Asked { get; } = [];

    public List<string> Sought { get; } = [];

    /// <summary>While set, answers wait for it.</summary>
    public TaskCompletionSource? Gate { get; set; }

    /// <summary>What the next reads end with, one after the other.</summary>
    public Queue<Exception> Failures { get; } = [];

    /// <summary>What reads answer instead, one after the other.</summary>
    public Queue<Func<TvGuidePage>> Instead { get; } = [];

    public async Task<TvGuidePage> ReadGuideAsync(TvFilter filter, GuideSpan span, int offset, string? cursor, int limit, CancellationToken cancellationToken)
    {
        string day = span.From.Date == Now.Date ? "" : $"{(span.From.Date - Now.Date).Days:+0;-0} ";
        Asked.Add($"{day}{span.From:HH:mm}+{span.Length.TotalHours}h {cursor ?? $"{offset}"}/{limit}");
        if (Gate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }
        if (Failures.TryDequeue(out var failure))
        {
            throw failure;
        }
        LineupRevision = Revision;
        return Instead.TryDequeue(out var answer) ? answer() : Page(span, offset, limit);
    }

    public Task<TvListPosition?> FindRowAsync(TvFilter filter, string channelId, CancellationToken cancellationToken)
    {
        Sought.Add(channelId);
        return Task.FromResult<TvListPosition?>(new TvListPosition(int.Parse(channelId.AsSpan(1)) + Added, Count + Added));
    }

    public TvGuidePage Page(GuideSpan span, int offset, int limit, DateTimeOffset? end = null)
    {
        int total = Count + Added;
        var rows = Enumerable.Range(offset, Math.Max(0, Math.Min(limit, total - offset)))
            .Select(row => row < Added ? $"new{row}" : $"c{row - Added}")
            .Select(id => new TvGuideRow(Channel(id) with { Matched = Matches.GetValueOrDefault(id) }, [.. Programs(id, new GuideSpan(span.From, end ?? span.To)).Select(Cell)]));
        return new TvGuidePage([.. rows], span.From, end ?? span.To, Now, new PageInfo(false, null), Revision, new TvListPosition(offset, total), SearchRevision, IsPartial);
    }

    public static TvChannel Channel(string id) => new(id, $"Channel {id}", "scheduled", false);

    public static TvGuideCell Program(string channelId, DateTimeOffset start, DateTimeOffset end, string id) =>
        new(start, end, "program", new TvProgram(id, channelId, start, end, $"Program {id}"));

    private TvGuideCell Cell(TvGuideCell cell) => cell.Program is { } program && Runs.Contains(program.ChannelId)
        ? cell with { Status = "block", Program = null, Block = new TvGuideBlock(program.StartAt, program.EndAt, 10) }
        : cell;

    private static IEnumerable<TvGuideCell> Programs(string channelId, GuideSpan span)
    {
        for (var hour = new DateTimeOffset(span.From.Date.AddHours(span.From.Hour), TimeSpan.Zero); hour < span.To; hour = hour.AddHours(1))
        {
            var program = new TvProgram($"{channelId}-{hour:ddHH}", channelId, hour, hour.AddHours(1), $"{hour:HH:mm} on {channelId}");
            yield return new TvGuideCell(hour < span.From ? span.From : hour, hour.AddHours(1) > span.To ? span.To : hour.AddHours(1), "program", program);
        }
    }
}
