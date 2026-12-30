using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

// Silo's AiUsageTab.tsx. Speech-only models count requests and audio, and have no token share.
internal static partial class InsightPresentation
{
    private static string Feature(string? feature) => Text("ai.feature." + (feature switch
    {
        "subtitle_translation" => "subtitleTranslation",
        "metadata_translation" => "metadataTranslation",
        "transcription" => "transcription",
        "embeddings" => "embeddings",
        _ => "unattributed",
    }));

    private static string Provider(InsightUsage row) =>
        string.IsNullOrEmpty(row.ProviderName) ? Text("ai.models.removedProvider") : row.ProviderName;

    private static string AudioTime(double seconds) => Time(Math.Max(1, (long)seconds));

    private static InsightPlot[] TokenCharts(InsightAi data, Sample<InsightTokens>[] days)
    {
        string total = Text("ai.chart.total");
        static double Sum(InsightTokens point) => (double)point.InputTokens + point.OutputTokens;
        bool empty = days.Length == 0 || data.Summary.TotalTokens == 0;

        InsightPlot Split(bool model)
        {
            var rows = ((model ? data.Models : data.Features) ?? []).Where(r => r.TotalTokens > 0).ToArray();
            var series = new List<Band<InsightTokens>>();
            foreach (var row in rows.Take(NamedBands))
            {
                string key = (model ? row.Key : row.Feature) ?? "";
                series.Add(new(model ? row.Model ?? AdminText.None : Feature(row.Feature), series.Count,
                    p => (model ? p.TokensByModel : p.TokensByFeature)?.GetValueOrDefault(key) ?? 0));
            }
            if (rows.Length > NamedBands)
            {
                var kept = series.ToArray();
                series.Insert(0, Other<InsightTokens>(p => Math.Max(0, Sum(p) - kept.Sum(b => b.Read(p)))));
            }
            return UsageChart(days, total, Text(model ? "ai.chart.byModel" : "ai.chart.byFeature"), InsightUnit.Tokens,
                new(total, 0, Sum), series, true) with { IsEmpty = empty };
        }

        InsightPlot Direction(string key, Func<InsightTokens, double> read)
        {
            string label = Text(key);
            return UsageChart(days, label, null, InsightUnit.Tokens, new(label, 0, read), [], false) with { IsEmpty = empty };
        }

        return [Split(true), Split(false), Direction("ai.chart.input", p => p.InputTokens), Direction("ai.chart.output", p => p.OutputTokens)];
    }

    internal static InsightReport Ai(InsightAi data)
    {
        DateOnly? from = data.From is { } start ? DateOnly.FromDateTime(start.UtcDateTime) : null;
        DateOnly? to = data.To is { } end && end > DateTimeOffset.MinValue ? DateOnly.FromDateTime(end.UtcDateTime.AddTicks(-1)) : null;
        string? notice = null;
        if (ParseDay(data.TrackingSince) is { } since && since > from)
        {
            from = since;
            notice = Text("ai.trackingSince", ("since", DateText.Format(since.ToDateTime(TimeOnly.MinValue), DateText.MediumDay)));
        }
        var s = data.Summary;
        if (s.Requests == 0)
        {
            return new([], [new("", [], Wide: true, Empty: Text("ai.empty"))], notice);
        }

        var days = DailyGrid(data.Points ?? [], p => p.Date, from, to);
        long average = (long)Math.Round(s.Requests / (double)Math.Max(1, days.Length), MidpointRounding.AwayFromZero);
        var models = data.Models ?? [];
        var top = models.FirstOrDefault(m => m.TotalTokens > 0);
        static bool Audio(InsightUsage row) => row.TotalTokens == 0 && row.AudioSeconds > 0;
        double Fraction(InsightUsage row) => s.TotalTokens > 0 ? (double)row.TotalTokens / s.TotalTokens : 0;
        static string Tokens(long count) => IcuNumbers.Compact(count);

        InsightRow ModelRow(InsightUsage row)
        {
            bool audio = Audio(row);
            string[] cells = audio
                ? [Number(row.Requests), Text("ai.models.audio", ("duration", AudioTime(row.AudioSeconds))), AdminText.None]
                : [Number(row.Requests), Tokens(row.InputTokens), row.CachedInputTokens > 0 ? Tokens(row.CachedInputTokens) : AdminText.None,
                    row.OutputTokens > 0 ? Tokens(row.OutputTokens) : AdminText.None, Tokens(row.TotalTokens), Percent(Fraction(row))];
            return new(row.Model ?? AdminText.None, cells)
            {
                Badges = row.ProviderType is "ollama" or "whisper" ? [Provider(row), Text("ai.models.local")] : [Provider(row)],
                Span = audio ? 4 : null,
                Share = audio ? null : Fraction(row),
            };
        }

        InsightRow FeatureRow(InsightUsage row) => new(Feature(row.Feature),
            [string.Join(", ", row.Models ?? []), Number(row.Requests),
                Audio(row) ? Text("ai.features.audio", ("duration", AudioTime(row.AudioSeconds)))
                    : Text("ai.tokens", ("value", Tokens(row.TotalTokens))),
                Audio(row) ? AdminText.None : Percent(Fraction(row))]) { Share = Audio(row) ? null : Fraction(row) };

        return new(
        [
            new(Text("ai.kpi.totalTokens"), Tokens(s.TotalTokens), Text("ai.kpi.tokenSplit", ("input", Tokens(s.InputTokens)), ("output", Tokens(s.OutputTokens)))),
            new(Text("ai.kpi.requests"), Number(s.Requests), Text("ai.kpi.requestsPerDay", ("count", Number(average))), "Info"),
            new(Text("ai.kpi.audio"), s.AudioSeconds > 0 ? AudioTime(s.AudioSeconds) : AdminText.None, Text("ai.kpi.audioDetail")),
            new(Text("ai.kpi.topModel"), top?.Model ?? AdminText.None, top is null ? AdminText.None
                : Text("ai.kpi.topModelDetail", ("share", Percent(Fraction(top))), ("provider", Provider(top)))),
        ],
        [
            Graph("ai.chart.title", "ai.chart.subtitle", TokenCharts(data, days)),
            new(Text("ai.models.title"), [.. models.Select(ModelRow)],
                Headers: [Text("ai.column.model"), Text("ai.column.requests"), Text("ai.column.input"), Text("ai.column.cached"),
                    Text("ai.column.output"), Text("ai.column.total"), Text("ai.column.share")], Wide: true)
            {
                ShareColumn = 5, Footer = Text("ai.models.note"),
            },
            new(Text("ai.features.title"), [.. (data.Features ?? []).Select(FeatureRow)],
                Headers: [Text("ai.column.feature"), Text("ai.column.models"), Text("ai.column.requests"), Text("ai.column.usage"),
                    Text("ai.column.share")], Wide: true) { ShareColumn = 3 },
        ], notice);
    }
}
