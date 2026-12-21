using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;

namespace Granary.Tests.Admin;

public sealed class InsightUsageChartTests
{
    private static InsightReport Traffic(string json) =>
        InsightPresentation.Bandwidth(JsonSerializer.Deserialize(json, AdminJsonContext.Default.InsightBandwidth)!, TimeZoneInfo.Utc);

    private static InsightReport Ai(string json) =>
        InsightPresentation.Ai(JsonSerializer.Deserialize(json, AdminJsonContext.Default.InsightAi)!);

    [Fact]
    public void BandwidthLeavesMissingSamplesBlankAndStacksOnlyAdditiveTotals()
    {
        var report = Traffic("""
            {"summary": {}, "from":"2026-01-01T00:00:00Z", "oldest_metric_at":"2026-01-05T00:00:00Z",
             "has_remote_nodes":true, "sources":[
              {"kind":"node", "name":"Edge", "key":"n4","node_type":"proxy","node_id":"4","egress_bytes":10,"share_of_total":0.1},
              {"kind":"api", "name":"Host", "key":"api","egress_bytes":30},
              {"kind":"node", "name":"Edge", "key":"n1","node_id":"1","egress_bytes":50}],
             "points":[{"date":"2026-01-05","egress_bytes":100,"download_egress_bytes":10,"peak_egress_kbps":10200,"peak_download_kbps":1500,
                        "bytes_by_source":{"api":30,"n1":50,"n4":10},"peak_kbps_by_source":{"api":4500,"n1":8200,"n4":6000}},
                       {"date":"2026-01-07","egress_bytes":0,"peak_egress_kbps":0}]}
            """);
        Assert.NotNull(report.Notice);
        var plots = report.Sections[0].Plots!;
        Assert.Equal(["Data sent", "Data sent", "Peak speed", "Peak speed"], plots.Select(p => p.Label));
        Assert.Equal(["Total", "By node", "Total", "By node"], plots.Select(p => p.Split));
        Assert.All(plots, p =>
        {
            Assert.True(p.Points[1].Missing);
            Assert.Equal(220, p.Height);
        });
        Assert.Equal([100d, 10], plots[0].Points[0].Values);
        Assert.Equal("1.2 GB", plots[0].Format(1_200_000_000));
        Assert.Equal(InsightPlotKind.Stacked, plots[1].Kind);
        Assert.Equal([100d, 10, 50, 30, 10], plots[1].Points[0].Values);
        Assert.Equal([-1, -1, 2, 0, 3], plots[1].Colors!);
        Assert.Equal([10.2, 1.5], plots[2].Points[0].Values);
        Assert.Equal("1.5", plots[2].Format(1.5, tick: true));
        Assert.Equal("1.5 Mbps", plots[2].Format(1.5));
        Assert.Equal(InsightPlotKind.Lines, plots[3].Kind);
        Assert.Equal([10.2, 8.2, 4.5, 6], plots[3].Points[0].Values);
        Assert.NotEqual(plots[3].Legend[1], plots[3].Legend[3]);
        Assert.Equal(1, report.Sections[1].ShareColumn);
        Assert.Equal(0.1, report.Sections[1].Rows[0].Share);
        Assert.Equal(["10 B", "10%", "0 Mbps"], report.Sections[1].Rows[0].Cells);
        Assert.Single(report.Sections[1].Rows[0].Badges!);
    }

    [Fact]
    public void OneServerHasNoNodeToggleOrNodeTable()
    {
        var report = Traffic("""{"summary": {}, "sources":[{"kind":"api"}], "points":[{"date":"2026-01-02","egress_bytes":100}]}""");
        Assert.Null(report.Notice);
        var plots = Assert.Single(report.Sections).Plots!;
        Assert.Equal(2, plots.Length);
        Assert.All(plots, p =>
        {
            Assert.Null(p.Split);
            Assert.Single(p.Legend);
        });
    }

    [Fact]
    public void TokenTotalsSplitByModelOrFeatureAndInputAndOutputStayIndependent()
    {
        var report = Ai("""
            {"from":"2026-01-01T00:00:00Z", "to":"2026-01-05T00:00:00Z","tracking_since":"2026-01-02",
             "summary":{"requests":12,"input_tokens":1400000,"output_tokens":250000,"total_tokens":1650000},
             "models":[{"model":"speech","provider_type":"whisper","audio_seconds":3600,"requests":1},
                       {"key":"p/A","model":"A","provider_name":"Local server","provider_type":"ollama","total_tokens":1650000,"input_tokens":1400000}],
             "features":[{"feature":"transcription","models":["speech"],"audio_seconds":3600,"requests":1},
                         {"feature":"subtitle_translation","models":["A","B"],"total_tokens":1650000,"requests":11}],
             "points":[{"date":"2026-01-03","input_tokens":1400000,"output_tokens":250000,
                        "tokens_by_model":{"p/A":1650000},"tokens_by_feature":{"subtitle_translation":1650000}}]}
            """);
        Assert.NotNull(report.Notice);
        Assert.Equal("1.7M", report.Cards[0].Value);
        Assert.Equal("A", report.Cards[3].Value);
        var plots = report.Sections[0].Plots!;
        Assert.Equal(["Total", "Total", "Input", "Output"], plots.Select(p => p.Label));
        Assert.Equal(["By model", "By feature", null, null], plots.Select(p => p.Split));
        Assert.Equal(InsightPlotKind.Stacked, plots[0].Kind);
        Assert.Equal(["Total", "A"], plots[0].Legend);
        Assert.Equal([1650000d, 1650000], plots[0].Points[1].Values);
        Assert.Equal(["Total", "Subtitle translation"], plots[1].Legend);
        Assert.Equal([1400000d], plots[2].Points[1].Values);
        Assert.Equal([250000d], plots[3].Points[1].Values);
        Assert.Equal("1.4M tokens", plots[2].Format(1400000));
        Assert.Equal("1.4M", plots[2].Format(1400000, tick: true));
        var models = report.Sections[1];
        Assert.Equal(4, models.Rows[0].Span);
        Assert.Equal(["1", "1h of audio", "—"], models.Rows[0].Cells);
        Assert.Null(models.Rows[0].Share);
        Assert.Equal(["Local server", "Local"], models.Rows[1].Badges!);
        Assert.Equal(1, models.Rows[1].Share);
        Assert.NotNull(models.Footer);
        var features = report.Sections[2];
        Assert.Equal(5, features.Headers!.Length);
        Assert.Equal(["A, B", "11", "1.7M tokens", "100%"], features.Rows[1].Cells);
    }

    [Fact]
    public void ExtraModelsShareOneRemainderAtTheBottom()
    {
        var report = Ai("""
            {"summary":{"requests":10,"total_tokens":200},
             "models":[{"key":"a","model":"A","total_tokens":60},{"key":"b","model":"B","total_tokens":40},
                       {"key":"c","model":"C","total_tokens":30},{"key":"d","model":"D","total_tokens":25},
                       {"key":"e","model":"E","total_tokens":25},{"key":"f","model":"F","total_tokens":20}],
             "points":[{"date":"2026-01-03","input_tokens":200,"tokens_by_model":{"a":60,"b":40,"c":30,"d":25,"e":25,"f":20}}]}
            """);
        Assert.Equal([200d, 45, 60, 40, 30, 25], report.Sections[0].Plots![0].Points[0].Values);
    }

    [Fact]
    public void OnlyThePortionBeforeTrackingShowsANoticeAndNoRequestsGiveOneEmptyState()
    {
        var report = Ai("""
            {"from":"2026-01-01T00:00:00Z", "to":"2026-01-05T00:00:00Z","tracking_since":"2025-12-01",
             "summary":{"requests":0}}
            """);
        Assert.Null(report.Notice);
        Assert.Empty(report.Cards);
        Assert.Equal("No AI usage in this period.", Assert.Single(report.Sections).Empty);
    }
}
