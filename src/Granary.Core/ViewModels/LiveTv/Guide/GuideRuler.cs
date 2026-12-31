using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>A half hour on the ruler, or the start of a day.</summary>
/// <param name="X">Where it is on the lanes.</param>
public sealed record GuideTick(DateTimeOffset At, double X, string Text, bool IsDay = false);

/// <summary>The part of the ruler the pill of now covers.</summary>
public readonly record struct GuidePill(double Left, double Width)
{
    public double Right => Left + Width;
}

/// <summary>The guide's hours and days (the web's <c>components/tv/GuideRuler.tsx</c>).</summary>
public static class GuideRuler
{
    // Kept between the pill and the edges, and between it and a label.
    private const double Gap = 4;

    // What a time and a day need to be read whole: a cut hour looks like another one.
    private const double TimeRoom = 68;
    private const double DayRoom = 96;

    // A label's text starts this far in; it goes once that is off the edge.
    private const double Inset = 8;

    /// <summary>
    /// The half hours and the days that begin from <paramref name="from"/> to <paramref name="to"/>. A new day stands for its midnight,
    /// and the schedule's start for the first half hour of all.
    /// </summary>
    public static IReadOnlyList<GuideTick> Ticks(GuideGridViewModel grid, double from, double to)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var (start, end) = (Later(grid.At(from), grid.Span.From), Earlier(grid.At(to), grid.Span.To));
        var ticks = new List<GuideTick>();
        for (var at = start; at < end && grid.Zone.NextDay(at - TimeSpan.FromTicks(1), end) is { } day; at = day + GuideTimes.Step)
        {
            ticks.Add(new GuideTick(day, grid.X(day), grid.Zone.Day(day, isShort: true), IsDay: true));
        }
        var days = ticks.Select(tick => tick.At).ToHashSet();
        var first = GuideTimes.StepStart(start);
        for (var at = first < start ? first + GuideTimes.Step : first; at < end; at += GuideTimes.Step)
        {
            if (at != grid.Span.From && !days.Contains(at))
            {
                ticks.Add(new GuideTick(at, grid.X(at), grid.Zone.Time(at)));
            }
        }
        return ticks;
    }

    /// <summary>
    /// Where the pill of now stands: centred on its line and kept inside the lanes on screen; null while now is not there.
    /// </summary>
    /// <param name="width">What its text takes, its ends included.</param>
    public static GuidePill? Pill(GuideGridViewModel grid, double width)
    {
        ArgumentNullException.ThrowIfNull(grid);
        double now = grid.X(grid.Now);
        var (left, right) = (grid.Left, grid.Left + grid.LanesWidth);
        if (now < left || now >= Math.Min(grid.LanesSpanWidth, right))
        {
            return null;
        }
        double shown = Math.Max(0, Math.Min(width, right - left - (2 * Gap)));
        return new GuidePill(Math.Max(left + Gap, Math.Min(now - (shown / 2), right - shown - Gap)), shown);
    }

    /// <summary>Whether a tick has room for its label: not at an edge that cuts it, nor under the pill.</summary>
    public static bool ShowsLabel(GuideTick tick, GuideGridViewModel grid, GuidePill? pill)
    {
        ArgumentNullException.ThrowIfNull(tick);
        ArgumentNullException.ThrowIfNull(grid);
        double end = pill is { } ahead && tick.X < ahead.Left ? ahead.Left - Gap : grid.Left + grid.LanesWidth;
        double room = Math.Min(GuideTimes.Step.TotalMinutes * GuideGridViewModel.PerMinute, end - tick.X);
        bool isUnder = pill is { } over && tick.X < over.Right + Gap && tick.X + TimeRoom > over.Left - Gap;
        return !isUnder && tick.X + Inset >= grid.Left && room > (tick.IsDay ? DayRoom : TimeRoom);
    }

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
