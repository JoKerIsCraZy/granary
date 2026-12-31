using Granary.Core.LiveTv.Guide;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>Lanes on screen with nothing to draw yet: their time is on its way, or could not be read.</summary>
public sealed record GuideBand(double Left, double Top, double Width, double Height, bool HasFailed);

// What the lanes say about time on screen that has no cells (the web's components/tv/GuideBands.tsx). Each block of rows holds its own
// time, so it is said for each run of rows: a part that failed says so where it is, and the rest of the guide stays.
public sealed partial class GuideGridViewModel
{
    /// <summary>The bands over the rows <paramref name="first"/> to <paramref name="last"/>.</summary>
    public IReadOnlyList<GuideBand> Bands(int first, int last)
    {
        if (Total == 0 || !IsMeasured)
        {
            return [];
        }
        var bands = new List<GuideBand>();
        var failures = Failures();
        for (int from = first; from <= last;)
        {
            var held = RowAt(from)?.Held;
            var failed = FailedIn(from);
            int to = from + 1;
            // Each block of rows has its own read, which can fail alone: rows not read are split where their blocks are, others where
            // one failed and the next did not.
            while (to <= last && RowAt(to)?.Held == held && (!IsBlockStart(to) || (held is not null && FailedIn(to).SequenceEqual(failed))))
            {
                to++;
            }
            AddBands(bands, from, to, held, failed);
            from = to;
        }
        return bands;

        List<GuideSpan> FailedIn(int row) => [.. failures.Where(part => part.FromRow <= row && row < part.ToRow).Select(part => part.Span).OrderBy(span => span.From)];
    }

    private static bool IsBlockStart(int row) => row % GuideBlocks.Rows == 0;

    private void AddBands(List<GuideBand> bands, int from, int to, GuideSpan? held, List<GuideSpan> failed)
    {
        // Time on its way is what is not held, less what has failed.
        GuideSpan[] open = held is { } known ? [new(Span.From, known.From), new(known.To, Span.To)] : [Span];
        foreach (var part in open)
        {
            var at = part.From;
            foreach (var span in failed.Append(new GuideSpan(part.To, part.To)).Where(span => span.To > part.From && span.From <= part.To))
            {
                Add(new GuideSpan(at, span.From), hasFailed: false);
                at = span.To > at ? span.To : at;
            }
        }
        foreach (var span in failed)
        {
            Add(span, hasFailed: true);
        }

        void Add(GuideSpan span, bool hasFailed)
        {
            var view = View;
            var (start, end) = (span.From > view.From ? span.From : view.From, span.To < view.To ? span.To : view.To);
            if (end > start)
            {
                bands.Add(new GuideBand(X(start), from * RowHeight, X(end) - X(start), (to - from) * RowHeight, hasFailed));
            }
        }
    }
}
