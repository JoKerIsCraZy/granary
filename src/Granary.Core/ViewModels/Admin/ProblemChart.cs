using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>One bar in the web's problemTimeline.ts. The three heights share one scale across this chart.</summary>
public sealed record ProblemBucket(double First, double Second, double Third, string Hint, string Label, string Tick, double[] Values);

public sealed record ProblemSeries(ProblemList List, int Index, string Kind, string Label, string Count, string Share, bool Selected);

public sealed record ProblemChart
{
    internal static readonly string[] SessionKinds = ["failed_start", "heavy_buffering", "ended_before_picture"];
    internal static readonly string[] RefusalKinds = ["fault", "not_supported", "policy"];

    public ProblemList List { get; init; }

    public bool Available { get; init; }

    public IReadOnlyList<ProblemBucket> Buckets { get; init; } = [];

    public IReadOnlyList<ProblemSeries> Legend { get; init; } = [];

    public IReadOnlyList<string> Choices { get; init; } = [];

    public int SelectedIndex { get; init; }

    public string Start { get; init; } = "";

    public string End { get; init; } = "";

    public string Maximum { get; init; } = "";

    public string Total { get; init; } = "";

    public string Unit => List == ProblemList.Problems ? AppText.Get("web.admin.insights.devices.versions.sessionsColumn")
        : AppText.Get("web.admin.tasks.detail.columns.attempts");

    public string Filter => List == ProblemList.Problems ? AppText.Get("web.admin.insights.problems.column.problem")
        : AppText.Get("web.admin.insights.problems.column.kind");

    public bool HasData => Buckets.Count > 0;

    public string? KindAt(int index) => List == ProblemList.Problems ? index switch
    {
        1 => "problems",
        >= 2 and <= 4 => SessionKinds[index - 2],
        _ => null,
    } : index is >= 1 and <= 3 ? RefusalKinds[index - 1] : null;

    internal static ProblemChart Of(AdminProblemsReport report, ProblemList list, string? selected, TimeZoneInfo zone)
    {
        if (report.Timeline is not { } days)
        {
            return new();
        }
        bool sessions = list == ProblemList.Problems;
        string[] kinds = sessions ? SessionKinds : RefusalKinds;
        List<string> choices = [AppText.Get("web.admin.diagnostics.filters.allTypes")];
        if (sessions)
        {
            choices.Add(AppText.Get("web.admin.insights.problems.card.problems"));
        }
        choices.AddRange(kinds.Select(AdminInsightRow.Label));
        int kindIndex = selected is null ? -1 : Array.IndexOf(kinds, selected);
        int selectedIndex = selected == "problems" ? 1 : kindIndex >= 0 ? kindIndex + (sessions ? 2 : 1) : 0;
        var chart = new ProblemChart { List = list, Available = true, Choices = choices, SelectedIndex = selectedIndex, Total = AdminText.Count(0) };
        if (days.Count == 0)
        {
            return chart;
        }

        // Count calendar days, including empty ones. An exclusive midnight and a daylight saving change must not add a bar.
        DateOnly Local(DateTimeOffset value) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, zone).DateTime);
        DateOnly first = report.From is { } from ? Local(from) : days[0].Date;
        DateOnly last = report.To is { } to && to > DateTimeOffset.MinValue ? Local(to.AddTicks(-1)) : days[^1].Date;
        int span = last.DayNumber - first.DayNumber + 1;
        if (span <= 0)
        {
            return chart;
        }
        int stride = (span + 29) / 30;
        int count = (span + stride - 1) / stride;
        var sums = new long[count, 3];
        var totals = new long[3];
        foreach (var day in days)
        {
            if (day.Date < first || day.Date > last)
            {
                continue;
            }
            int index = (day.Date.DayNumber - first.DayNumber) / stride;
            sums[index, 0] += sessions ? day.FailedStarts : day.Fault;
            sums[index, 1] += sessions ? day.HeavyBuffering : day.NotSupported;
            sums[index, 2] += sessions ? day.EndedBeforePicture : day.Policy;
        }
        long peak = 0;
        for (int index = 0; index < count; index++)
        {
            for (int n = 0; n < 3; n++)
            {
                totals[n] += sums[index, n];
            }
            peak = Math.Max(peak, sums[index, 0] + sums[index, 1] + sums[index, 2]);
        }
        if (peak == 0)
        {
            return chart;
        }

        List<ProblemBucket> bars = [];
        long total = totals.Sum();
        for (int index = 0; index < count; index++)
        {
            string start = Date(first.AddDays(index * stride));
            string end = Date(first.AddDays(Math.Min(span, (index + 1) * stride) - 1));
            string label = start == end ? start : $"{start} – {end}";
            string hint = label;
            for (int n = 0; n < 3; n++)
            {
                hint += $"\n{AdminInsightRow.Label(kinds[n])}  {AdminText.Count(sums[index, n])}";
            }
            double Height(int n) => 120d * sums[index, n] / peak;
            string tick = DateText.Format(first.AddDays(index * stride).ToDateTime(TimeOnly.MinValue), DateText.MonthDay);
            bars.Add(new(Height(0), Height(1), Height(2), hint, label, tick, [sums[index, 0], sums[index, 1], sums[index, 2]]));
        }
        return chart with
        {
            Start = Date(first),
            End = first == last ? "" : Date(last),
            Maximum = AdminText.Count(peak),
            Total = AdminText.Count(total),
            Buckets = bars,
            Legend = [.. kinds.Select((kind, n) => new ProblemSeries(list, n, kind, AdminInsightRow.Label(kind), AdminText.Count(totals[n]),
                NumberText.Decimal(100d * totals[n] / total, 1, 0) + "%", selected == kind || selected == "problems" && n < 2))],
        };
    }

    private static string Date(DateOnly date) => DateText.MediumDate(date.ToDateTime(TimeOnly.MinValue));
}
