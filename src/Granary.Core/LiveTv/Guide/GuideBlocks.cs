using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Guide;

/// <summary>One read's worth of the guide: a page of rows over one stretch of time.</summary>
/// <param name="Offset">Where its first row stands in the list, which has <paramref name="Total"/> rows.</param>
/// <param name="SearchRevision">The order a search found the channels in: it changes with what is on, whatever the lineup does.</param>
/// <param name="IsPartial">The server is still building its index of titles.</param>
internal sealed record GuideBlock(int Offset, int Total, IReadOnlyList<GuideRow> Rows, GuideSpan Span, string LineupRevision, string? SearchRevision, bool IsPartial);

/// <summary>The profile's channels changed between two answers of one block.</summary>
internal sealed class GuideLineupMovedException() : Exception("The lineup changed while a block was read.");

/// <summary>Reads and joins the blocks the guide is made of (the web's <c>lib/tv/guideBlocks.ts</c>).</summary>
internal static class GuideBlocks
{
    /// <summary>Rows in a block: the most one answer gives, so what is on screen is one or two reads whatever the lineup's size.</summary>
    public const int Rows = LiveTvApi.MaxGuidePage;

    // Each pass gets at least one cell further, so this only bounds a server that keeps answering less than it was asked for.
    private const int MaxPasses = 12;

    /// <summary>A page of the guide: the time, the first row or where another page goes on, and how many rows.</summary>
    public delegate Task<TvGuidePage> PageReader(GuideSpan span, int offset, string? cursor, int limit, CancellationToken cancellationToken);

    public static int BlockOf(int row) => Math.Max(0, row / Rows);

    public static int LastBlock(int total) => Math.Max(0, (total - 1) / Rows);

    /// <summary>
    /// One block. An answer with fewer channels is gone on with at its cursor, for the rows still missing and never further; rows
    /// cut short in time are read again from where they ended.
    /// </summary>
    public static async Task<GuideBlock> ReadAsync(PageReader read, int block, GuideSpan span, CancellationToken cancellationToken)
    {
        int offset = block * Rows;
        var rows = new List<GuideRowBuilder>();
        var byChannel = new Dictionary<string, GuideRowBuilder>(StringComparer.Ordinal);
        TvGuidePage? first = null;
        bool isPartial = false;
        var from = span.From;
        for (int pass = 0; pass < MaxPasses && from < span.To; pass++)
        {
            // A later pass reads the rows the first one found, no more.
            int wanted = pass == 0 ? Rows : rows.Count;
            int got = 0;
            string? cursor = null;
            var to = span.To;
            while (wanted > got)
            {
                var page = await read(new GuideSpan(from, span.To), offset, cursor, wanted - got, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                first ??= page;
                // A row read under two lineups would hold another channel's time.
                if (page.LineupRevision != first.LineupRevision || page.SearchRevision != first.SearchRevision)
                {
                    throw new GuideLineupMovedException();
                }
                isPartial |= page.SearchPartial == true;
                to = page.End < to ? page.End : to;
                foreach (var item in page.Items)
                {
                    if (!byChannel.TryGetValue(item.Channel.Id, out var row))
                    {
                        if (pass > 0)
                        {
                            continue;
                        }
                        row = new GuideRowBuilder(item.Channel);
                        byChannel.Add(item.Channel.Id, row);
                        rows.Add(row);
                    }
                    foreach (var cell in item.Cells)
                    {
                        row.Append(GuideCell.Of(item.Channel.Id, cell, page.Summaries));
                    }
                }
                got += page.Items.Count;
                cursor = page.Page is { HasMore: true } more && page.Items.Count > 0 ? more.NextCursor : null;
                if (cursor is null)
                {
                    break;
                }
            }
            if (rows.Count == 0 || to <= from)
            {
                break;
            }
            from = to;
        }
        int start = first?.Position?.Offset ?? offset;
        return new GuideBlock(start, first?.Position?.Total ?? start + rows.Count, [.. rows.Select(row => row.Build(span))], span,
            first?.LineupRevision ?? "", first?.SearchRevision, isPartial);
    }

    /// <summary>
    /// Stretches of one block that follow one another as one timeline, with the channels of <paramref name="lead"/>, the stretch the
    /// viewer looks at. A program that goes on from one to the next is one cell. A channel another stretch has not got (the lineup
    /// changed between the reads) has nothing to show there.
    /// </summary>
    public static IReadOnlyList<GuideRow> Join(IReadOnlyList<GuideBlock> parts, GuideBlock lead, IReadOnlyList<GuideRow>? before)
    {
        if (parts.Count == 1 && before is null)
        {
            return parts[0].Rows;
        }
        var held = new GuideSpan(parts[0].Span.From, parts[^1].Span.To);
        var rows = lead.Rows.Select(row => new GuideRowBuilder(row.Channel)).ToList();
        foreach (var part in parts)
        {
            var cells = part.Rows.ToDictionary(row => row.Channel.Id, row => row.Cells, StringComparer.Ordinal);
            foreach (var row in rows)
            {
                foreach (var cell in cells.GetValueOrDefault(row.Channel.Id) ?? [GuideCell.Gap(row.Channel.Id, part.Span.From, part.Span.To)])
                {
                    row.Append(cell);
                }
            }
        }
        var last = before?.ToDictionary(row => row.Channel.Id, StringComparer.Ordinal);
        return [.. rows.Select(row => row.Build(held, last?.GetValueOrDefault(row.Channel.Id)))];
    }
}
