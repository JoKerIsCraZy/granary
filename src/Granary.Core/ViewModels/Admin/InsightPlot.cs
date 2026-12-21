using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public enum InsightPlotKind { Columns, Lines, Stacked, Histogram }

public enum InsightUnit { Count, WatchTime, Bytes, Mbps, Tokens }

public readonly record struct InsightReadout(string Label, string Value, int? Series);

public readonly record struct InsightSegment(int Series, double Top, double Height);

/// <summary>Label keeps the server's date key. Caption is its localised reading. An absent sample leaves a gap.</summary>
public sealed record InsightPoint(string Label, double[] Values, string? Caption = null, DateOnly? Date = null, string? Tick = null)
{
    public string Title => Caption ?? Label;
    public bool Missing => Values.Length == 0;
    public double Total => Values.Sum(v => double.IsFinite(v) ? Math.Max(0, v) : 0);
}

/// <summary>
/// One choice of metric and optional split. For lines the first series is primary. A stacked area keeps that
/// series as the total for the scale and readout, and draws the remaining series from the bottom up.
/// </summary>
public sealed record InsightPlot(string Label, string[] Legend, InsightPoint[] Points, InsightPlotKind Kind = InsightPlotKind.Columns)
{
    public string? Split { get; init; }
    public string? ToggleName { get; init; }
    public string? Name { get; init; }
    public string? Notice { get; init; }
    public string? Empty { get; init; }
    public string? TotalLabel { get; init; }
    public int Height { get; init; } = 180;
    public InsightUnit Unit { get; init; }
    public int[]? Colors { get; init; }
    public bool[]? Highlighted { get; init; }
    public bool IsEmpty { get; init; } = Points.Length == 0;
    public bool Lines => Kind is InsightPlotKind.Lines or InsightPlotKind.Stacked;

    public string Format(double value, bool tick = false) => Unit switch
    {
        InsightUnit.WatchTime => AdminText.WatchTime((long)value),
        InsightUnit.Bytes => AdminText.DataTotal((long)value),
        InsightUnit.Mbps => tick ? AdminText.MbpsValue(value) : AdminText.Mbps(value),
        InsightUnit.Tokens => tick ? IcuNumbers.Compact(value) : AppText.Get("web.admin.insights.ai.tokens", ("value", IcuNumbers.Compact(value))),
        _ => NumberText.Grouped(value),
    };

    // As the web's StackedColumnChart and chartMath.niceTicks, with three target ticks for a line chart.
    public double Maximum => Points.Aggregate(0d, (max, point) => point.Missing ? max : Math.Max(max, Kind switch
    {
        InsightPlotKind.Lines => point.Values.Max(),
        InsightPlotKind.Stacked => point.Values[0],
        _ => point.Total,
    }));

    public double[] Ticks
    {
        get
        {
            double peak = Maximum;
            if (Kind == InsightPlotKind.Histogram)
            {
                double top = Math.Max(4, Math.Ceiling(peak / 4) * 4);
                return [0, top / 2, top];
            }
            if (!Lines)
            {
                return [];
            }
            if (Unit is InsightUnit.Count or InsightUnit.Tokens && peak <= 1)
            {
                return [0, 1];
            }
            return [.. AdminCharts.NiceTicks(peak)];
        }
    }

    public int[] TickIndexes(double width)
    {
        int n = Points.Length;
        if (n <= 1)
        {
            return n == 1 ? [0] : [];
        }
        if (Lines)
        {
            return [0, n - 1];
        }
        if (Kind == InsightPlotKind.Histogram)
        {
            int count = Math.Min(7, n);
            return [.. Enumerable.Range(0, count).Where(i => width >= 460 || i % 2 == 0 || i == count - 1)
                .Select(i => (int)Math.Round((double)i * (n - 1) / (count - 1), MidpointRounding.AwayFromZero))];
        }
        int stride = (n + 3) / 4;
        return [.. Enumerable.Range(0, (n + stride - 1) / stride).Select(i => i * stride)];
    }

    // The top edge of each stacked area is the sum of its band and all the bands below.
    public double Level(int sample, int series)
    {
        var values = Points[sample].Values;
        double result = values[series];
        if (Kind == InsightPlotKind.Stacked)
        {
            for (int i = 1; i < series; i++)
            {
                result += values[i];
            }
        }
        return result;
    }

    // StackedColumnChart leaves 2px for a small nonzero count. The tallest stack shrinks to fit its gaps.
    public InsightSegment[] Column(int index, double height, double peak)
    {
        const double minimum = 2;
        double gap = Kind == InsightPlotKind.Histogram ? 1 : 2;
        var values = Points[index].Values;
        var segments = new List<InsightSegment>(values.Length);
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] > 0 && double.IsFinite(values[i]) && peak > 0)
            {
                segments.Add(new(i, 0, Math.Max(minimum, values[i] / peak * height)));
            }
        }
        double flexible = segments.Sum(s => s.Height - minimum);
        double available = height - minimum * segments.Count - gap * (segments.Count - 1);
        double factor = flexible > available && flexible > 0 ? Math.Max(0, available) / flexible : 1;
        double bottom = height;
        for (int i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            double size = minimum + (segment.Height - minimum) * factor;
            segments[i] = segment with { Top = Math.Max(0, bottom - size), Height = size };
            bottom -= size + gap;
        }
        return [.. segments];
    }

    public InsightReadout[] Readout(int index)
    {
        var point = Points[index];
        if (point.Missing)
        {
            return [];
        }
        bool stacked = Kind == InsightPlotKind.Stacked;
        var order = Enumerable.Range(0, Legend.Length);
        if (stacked)
        {
            order = order.Skip(1).OrderByDescending(i => point.Values[i]);
        }
        var rows = order.Select(i => new InsightReadout(Legend[i], Format(point.Values[i]), i)).ToList();
        if (!Lines || stacked)
        {
            rows.Add(new(TotalLabel ?? AppText.Get("web.admin.dashboard.chart.total"),
                Format(stacked ? point.Values[0] : point.Total), null));
        }
        return [.. rows];
    }

    public double Ratio(int index)
    {
        if (!Lines)
        {
            return (index + 0.5) / Points.Length;
        }
        if (Points[0].Date is { } first && Points[^1].Date is { } last && last > first && Points[index].Date is { } date)
        {
            return (double)(date.DayNumber - first.DayNumber) / (last.DayNumber - first.DayNumber);
        }
        return Points.Length <= 1 ? 0.5 : (double)index / (Points.Length - 1);
    }

    public int? Nearest(double ratio)
    {
        int? best = null;
        double distance = double.PositiveInfinity;
        for (int i = 0; i < Points.Length; i++)
        {
            double difference = Math.Abs(Ratio(i) - ratio);
            if (!Points[i].Missing && difference < distance)
            {
                best = i;
                distance = difference;
            }
        }
        return best;
    }

    public int? Step(int? current, int direction)
    {
        int by = direction < 0 ? -1 : 1;
        int start = current ?? (by < 0 ? Points.Length : -1);
        for (int i = start + by; i >= 0 && i < Points.Length; i += by)
        {
            if (!Points[i].Missing)
            {
                return i;
            }
        }
        return current;
    }
}
