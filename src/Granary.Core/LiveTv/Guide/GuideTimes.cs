using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Guide;

/// <summary>A span of time, without its end.</summary>
public readonly record struct GuideSpan(DateTimeOffset From, DateTimeOffset To)
{
    public TimeSpan Length => To - From;

    public bool Holds(DateTimeOffset at) => From <= at && at < To;

    public bool Overlaps(GuideSpan other) => From < other.To && other.From < To;
}

/// <summary>A run of numbers, both ends in it.</summary>
internal readonly record struct GuideRun(int From, int To)
{
    public bool Holds(int number) => From <= number && number <= To;
}

/// <summary>
/// The guide's time (the web's <c>lib/tv/guide.ts</c> and <c>guideTimeline.ts</c>): the server keeps each channel's from 48 hours
/// back to 14 days ahead, and the guide reads it in stretches of the longest span one read may have.
/// </summary>
public static class GuideTimes
{
    /// <summary>The ruler's step; the guide starts and ends on one.</summary>
    public static readonly TimeSpan Step = TimeSpan.FromMinutes(30);

    /// <summary>How far Earlier and Later move the guide.</summary>
    public static readonly TimeSpan Shift = TimeSpan.FromHours(3);

    internal static readonly TimeSpan Past = TimeSpan.FromHours(48);
    internal static readonly TimeSpan Future = TimeSpan.FromDays(14);

    /// <summary>The half hour that holds <paramref name="at"/>.</summary>
    public static DateTimeOffset StepStart(DateTimeOffset at) => new(at.UtcTicks - (at.UtcTicks % Step.Ticks), TimeSpan.Zero);

    /// <summary>Where the guide begins to show <paramref name="now"/>: a half hour before its own, so that now is never at the edge.</summary>
    public static DateTimeOffset WindowStart(DateTimeOffset now) => StepStart(now) - Step;

    /// <summary>Keeps a start inside what the server keeps around <paramref name="now"/>.</summary>
    public static DateTimeOffset Clamp(DateTimeOffset start, DateTimeOffset now)
    {
        var earliest = WindowStart(now - Past) + Step;
        var latest = WindowStart(now + Future - LiveTvApi.MaxGuideSpan);
        return start < earliest ? earliest : start > latest ? latest : start;
    }
}

/// <summary>
/// Where the stretches of an open guide stand: number <c>n</c> starts <c>n</c> stretches after <paramref name="Anchor"/>. It stays
/// as it was when the guide opened, so nothing moves under the viewer.
/// </summary>
/// <param name="Min">The first instant the server keeps, and <paramref name="Max"/> the end of the last, both on a half hour.</param>
public sealed record GuideFrame(DateTimeOffset Anchor, DateTimeOffset Min, DateTimeOffset Max)
{
    // A stretch is read once the view comes this close to it: sooner ahead, where a guide is mostly scrolled.
    private static readonly TimeSpan NeedAhead = TimeSpan.FromHours(1);
    private static readonly TimeSpan NeedBehind = TimeSpan.FromMinutes(30);

    // Stretches this close to the view are drawn with it.
    private static readonly TimeSpan Keep = TimeSpan.FromHours(3);

    public GuideSpan Span => new(Min, Max);

    /// <summary>
    /// The frame of a guide opened at <paramref name="now"/>. Its first stretch starts far enough before where the guide opens that
    /// the one before it is not needed yet.
    /// </summary>
    public static GuideFrame At(DateTimeOffset now) => new(
        GuideTimes.Clamp(GuideTimes.WindowStart(now) - GuideTimes.Step, now),
        GuideTimes.Clamp(DateTimeOffset.MinValue, now),
        GuideTimes.Clamp(DateTimeOffset.MaxValue, now) + LiveTvApi.MaxGuideSpan);

    /// <summary>The stretch that holds <paramref name="at"/>, the first or last for a time outside.</summary>
    internal int StretchAt(DateTimeOffset at)
    {
        var inside = at < Min ? Min : at >= Max ? Max - TimeSpan.FromTicks(1) : at;
        return (int)Math.Floor((inside - Anchor) / LiveTvApi.MaxGuideSpan);
    }

    /// <summary>The time a stretch covers; the ones at the two ends are cut there.</summary>
    internal GuideSpan SpanOf(int stretch)
    {
        var from = Anchor + (stretch * LiveTvApi.MaxGuideSpan);
        var to = from + LiveTvApi.MaxGuideSpan;
        return new GuideSpan(from < Min ? Min : from, to > Max ? Max : to);
    }

    internal bool Has(int stretch) => SpanOf(stretch).Length > TimeSpan.Zero;

    internal GuideRun Shown(GuideSpan view) => Run(view.From, view.To);

    internal GuideRun Near(GuideSpan view) => Run(view.From - NeedBehind, view.To + NeedAhead);

    internal GuideRun Kept(GuideSpan view) => Run(view.From - Keep, view.To + Keep);

    private GuideRun Run(DateTimeOffset from, DateTimeOffset to)
    {
        int first = StretchAt(from);
        return new GuideRun(first, Math.Max(first, StretchAt(to - TimeSpan.FromTicks(1))));
    }
}
