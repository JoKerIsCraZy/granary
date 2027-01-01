using Granary.Core.Api.Admin;

namespace Granary.Core.ViewModels.Admin;

// Silo's BarList uses a fixed maximum for rates and a local peak for ranked counts.
// A ShareBar, by contrast, sits alongside a percentage inside a table.
public sealed partial record InsightSection
{
    public int Series { get; init; }
    public double? FixedMaximum { get; init; }
    public string? Footer { get; init; }
    public string? WidgetId { get; init; }
    public int? ShareColumn { get; init; }
    public InsightSection[]? Groups { get; init; }
    public bool People { get; init; }
    public InsightHistoryFilter? History { get; init; }
    public bool Matrix { get; init; }

    /// <summary>The Downloads tab's table, whose heading and paging stay while its rows change.</summary>
    public bool Downloads { get; init; }

    /// <summary>The icon over the sentence of a section without rows; most have none.</summary>
    public string? EmptyIcon { get; init; }

    public double Maximum => FixedMaximum ?? Rows.Aggregate(0d, (peak, r) =>
        r.Amount is { } n && double.IsFinite(n) ? Math.Max(peak, n) : peak);

    public double Fraction(InsightRow row) => Fraction(row, Maximum);

    public static double Fraction(InsightRow row, double maximum) =>
        maximum > 0 && double.IsFinite(maximum) && row.Amount is { } value && value > 0 && double.IsFinite(value)
            ? Math.Min(value / maximum, 1)
            : 0;
}

/// <summary>A cell of more than one line, as the web's StackedCell: its main text over smaller details and maybe a badge.</summary>
public sealed record InsightCell(string Main, string[] Details)
{
    /// <summary>The main text names a file, a person or an app, so it stands out against a time or a number.</summary>
    public bool IsName { get; init; }

    public string? Badge { get; init; }
}

public sealed partial record InsightRow
{
    /// <summary>
    /// The cells that have more than one line; null for one that is only its text of <see cref="Cells"/>. The Downloads tab has
    /// all its cells here, its first column too.
    /// </summary>
    public InsightCell?[]? Stacked { get; init; }
    public string[]? Badges { get; init; }
    public double? Share { get; init; }
    public int? Span { get; init; }
    public string[]? Counts { get; init; }
    public InsightHistoryFilter?[]? CellHistory { get; init; }
    public InsightHistoryFilter? History { get; init; }
    public string[]? Tooltips { get; init; }
    public string? Detail { get; init; }
    public string? JobId { get; init; }
}

public sealed partial record InsightLink
{
    public InsightHistoryFilter? History { get; init; }
    public string? ItemId { get; init; }
    public string? Person { get; init; }
}
