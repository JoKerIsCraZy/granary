using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;

namespace Granary.Tests.Admin;

public sealed class InsightPlotTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(1050, "1.1K")]
    [InlineData(999960, "1M")]
    [InlineData(2_500_000_000, "2.5B")]
    public void TokenCountsUseTheCompactNumberFormatter(double value, string expected) =>
        Assert.Equal(expected, IcuNumbers.Compact(value));

    [Fact]
    public void MonthlyTicksAlsoUseTheShortMonthWithoutIcu() =>
        Assert.Equal("Feb 2026", DateText.Fallback(new DateTime(2026, 2, 1), DateText.ShortMonthYear, FormatLocale.For("en-US")));

    private static InsightReport Playback(string json, InsightFilters? filters = null) =>
        InsightPresentation.Playback(JsonSerializer.Deserialize(json, AdminJsonContext.Default.InsightPlayback)!, TimeZoneInfo.Utc, filters);

    [Fact]
    public void LocalizedUnitsAndClockAgreeOnCardsAndReadouts()
    {
        using var french = AppText.Use(TextLanguage.Load("fr", formats: FormatLocale.For("fr-FR")));
        using var clock = DateText.Use(DateTimePreferences.Parse(null, DateTimePreferences.TwentyFourHours));
        var playback = Playback("""
            {"summary":{"watch_seconds":5400,"peak_concurrent_at":"2026-03-26T14:37:42Z"},
             "buckets":[{"label_date":"2026-03-26","watch_seconds":5400}]}
            """);
        Assert.Equal("1,5 h", playback.Cards[1].Value);
        Assert.Contains("14:37:42", playback.Cards[3].Hint!, StringComparison.Ordinal);
        var watch = playback.Sections[0].Plots![2];
        Assert.Equal("15 min", watch.Format(900));
        Assert.Equal(playback.Cards[1].Value, watch.Readout(0)[0].Value);
        var bytes = watch with { Unit = InsightUnit.Bytes };
        Assert.Equal("12 o", bytes.Format(12));
        Assert.Equal("1,2 Go", bytes.Format(1_200_000_000));
        Assert.Equal("1,2 To", bytes.Format(1_200_000_000_000));
        var speed = watch with { Unit = InsightUnit.Mbps };
        Assert.Equal("1,2 Mbit/s", speed.Format(1.2));
        Assert.Equal("1,2", speed.Format(1.2, tick: true));
    }

    [Theory]
    [InlineData(-1, "0%")]
    [InlineData(0, "0%")]
    [InlineData(0.0001, "0.0%")]
    [InlineData(0.058, "5.8%")]
    [InlineData(0.09, "9.0%")]
    [InlineData(0.1, "10%")]
    [InlineData(0.125, "13%")]
    [InlineData(1.05, "100%")]
    public void RatesKeepOneDecimalOnlyForSmallNonzeroShares(double rate, string expected)
    {
        var activity = JsonSerializer.Deserialize("""{"summary": {}}""", AdminJsonContext.Default.InsightPlayback)!;
        activity = activity with { Summary = activity.Summary with { CompletionRate = rate } };
        Assert.Equal(expected, InsightPresentation.Playback(activity, TimeZoneInfo.Utc).Cards[2].Value);
    }

    [Fact]
    public void ThePlaybackWindowStartsOnTheLocalMondayAndKeepsQuietWeeksAcrossDaylightSaving()
    {
        var report = Playback("""
            {"summary": {}, "tz": "Europe/Berlin", "bucket_unit": "week",
             "from": "2026-03-26T23:00:00Z", "to": "2026-04-12T22:00:00Z",
             "buckets": [{"label_date":"2026-03-30","plays":5,"watch_seconds":5400,"direct":2,"remux":1,"transcode":2,
                          "movies":4,"episodes":1,"active_accounts":2,"active_profiles":3}]}
            """);
        var volume = report.Sections[0];
        Assert.Equal("insights-plays", volume.WidgetId);
        var plots = volume.Plots!;
        Assert.Equal(["Plays", "Plays", "Watch time"], plots.Select(p => p.Label));
        Assert.Equal(["Play method", "Media type", null], plots.Select(p => p.Split));
        Assert.All(plots, p =>
        {
            Assert.False(p.Lines);
            Assert.Equal(210, p.Height);
            Assert.Equal(["2026-03-23", "2026-03-30", "2026-04-06"], p.Points.Select(pt => pt.Label));
        });
        Assert.Equal([2d, 1, 2], plots[0].Points[1].Values);
        Assert.Equal([4d, 1, 0], plots[1].Points[1].Values);
        Assert.Equal([0d, 5400, 0], plots[2].Points.Select(p => p.Values[0]));
        Assert.Equal("1.5h", plots[2].Format(5400));
        var active = Assert.Single(report.Sections[5].Plots!);
        Assert.True(active.Lines);
        Assert.Equal([3d, 2], active.Points[1].Values);
        Assert.Equal([0d, 0], active.Points[2].Values);
    }

    [Fact]
    public void TheProtocolAndDetailChartsUseTheSameReturnedMonthGrid()
    {
        var data = JsonSerializer.Deserialize("""
            {"summary": {}, "tz": "UTC", "bucket_unit": "month",
             "from": "2026-01-21T00:00:00Z", "to": "2026-04-01T00:00:00Z",
             "protocol_buckets": [{"label_date":"2026-02-01","native_sessions":5,"jellyfin_sessions":3,"plays":4}]}
            """, AdminJsonContext.Default.InsightDevices)!;
        var section = InsightPresentation.Protocol(data);
        Assert.False(section.Wide);
        var protocol = Assert.Single(section.Plots!);
        Assert.Equal(["2026-01-01", "2026-02-01", "2026-03-01"], protocol.Points.Select(pt => pt.Label));
        Assert.Equal([5d, 3], protocol.Points[1].Values);
        var detail = Assert.Single(InsightPresentation.DetailPlays(data.ProtocolBuckets, data.From, data.To, data.Tz, data.BucketUnit, "empty").Plots!);
        Assert.Equal(150, detail.Height);
        Assert.Equal([0d, 4, 0], detail.Points.Select(pt => pt.Values[0]));
        Assert.Equal(protocol.Points[1].Title, detail.Points[1].Title);
        Assert.Contains("2026", detail.Points[1].Title, StringComparison.Ordinal);
    }

    [Fact]
    public void PeakLinesShowIndependentMaximaWhileStackedAreasShowThePeakMinute()
    {
        var report = Playback("""
            {"summary": {}, "peak_streams": [
              {"date":"2026-04-01","peak_streams":5,"peak_direct":4,"peak_remux":3,"peak_transcode":1,
               "peak_streams_direct":3,"peak_streams_remux":2,"peak_streams_transcode":0},
              {"date":"2026-04-03","peak_streams":2}]}
            """, new InsightFilters("30d", "UTC", null, null, "2", null));
        var plots = report.Sections[2].Plots!;
        Assert.Equal([InsightPlotKind.Lines, InsightPlotKind.Stacked, InsightPlotKind.Lines], plots.Select(p => p.Kind));
        Assert.Equal([5d, 4, 3, 1], plots[0].Points[0].Values);
        Assert.Equal([5d, 3, 2, 0], plots[1].Points[0].Values);
        Assert.Equal([5d], plots[2].Points[0].Values);
        Assert.All(plots, plot =>
        {
            Assert.True(plot.Points[1].Missing);
            Assert.NotNull(plot.Notice);
            Assert.Equal(2, plot.Nearest(0.51));
            Assert.Equal(0, plot.Step(2, -1));
            Assert.Equal(2, plot.Step(null, -1));
            Assert.Equal(0, plot.Step(null, 1));
            Assert.Equal(2, plot.Step(0, 1));
            Assert.Equal(2, plot.Step(2, 1));
            Assert.Equal(0, plot.Step(0, -1));
            var missingFirst = plot with { Points = plot.Points[1..] };
            Assert.Equal(1, missingFirst.Step(null, 1));
            Assert.Null((plot with { Points = [] }).Step(null, 1));
        });
    }

    [Fact]
    public void HeatmapAndTimeChartsCarryWatchTimeAlongsidePlayStarts()
    {
        var report = Playback("""
            {"summary": {}, "tz":"Europe/London", "coverage": {"total_sessions":8,"measured_sessions":7},
             "heatmap": [{"day_of_week":0,"hour":9,"plays":1,"watch_seconds":900},
                         {"day_of_week":0,"hour":10,"plays":2,"watch_seconds":1800},
                         {"day_of_week":6,"hour":9,"plays":4,"watch_seconds":3600}],
             "end_reasons":[{"key":"stopped","sessions":2},{"key":"unexpected","sessions":6}]}
            """);
        Assert.NotNull(report.Notice);
        Assert.Contains("7", report.Cards[1].Hint!, StringComparison.Ordinal);
        var heatmap = report.Sections[1];
        Assert.Contains("Europe/London", heatmap.Hint!, StringComparison.Ordinal);
        var monday = heatmap.Rows[0].Hours!;
        Assert.Equal(24, monday.Length);
        Assert.Equal(0, monday[0].Level);
        Assert.Equal(1, monday[9].Level);
        Assert.Equal(2, monday[10].Level);
        Assert.Equal(4, heatmap.Rows[6].Hours![9].Level);
        Assert.Contains("15m", monday[9].Description, StringComparison.Ordinal);
        Assert.Contains("1 play", monday[9].Description, StringComparison.Ordinal);
        Assert.Equal([2700d], report.Sections[3].Plots![1].Points[0].Values);
        Assert.Equal([4500d], report.Sections[4].Plots![1].Points[9].Values);
        var reasons = report.Sections[6];
        Assert.Equal(3, reasons.Series);
        Assert.Equal(["2 sessions", "25%"], reasons.Rows[0].Cells);
        Assert.Equal("Not recorded", reasons.Rows[1].Label);
    }

    [Fact]
    public void QuietSessionsDoNotProduceAnEmptyAxis()
    {
        var report = Playback("""
            {"summary": {}, "buckets": [{"label_date":"2026-03-01","plays":0,"watch_seconds":47}]}
            """);
        var volume = report.Sections[0].Plots!;
        Assert.True(volume[0].IsEmpty);
        Assert.False(volume[2].IsEmpty);
        Assert.True(report.Sections[3].Plots![0].IsEmpty);
        Assert.True(report.Sections[5].Plots![0].IsEmpty);
        Assert.Null(report.Sections[2].Plots![0].Notice);
    }

    [Fact]
    public void AxisTicksRespectTheUnitAndTheAvailableWidth()
    {
        var points = Enumerable.Range(0, 30).Select(i => new InsightPoint(NumberText.Digits(i), [i])).ToArray();
        var column = new InsightPlot("", ["Plays"], points);
        Assert.Equal([0, 8, 16, 24], column.TickIndexes(900));
        Assert.Equal(29, column.Maximum);
        var histogram = column with { Kind = InsightPlotKind.Histogram };
        Assert.Equal([0d, 16, 32], histogram.Ticks);
        Assert.Equal([0, 5, 10, 15, 19, 24, 29], histogram.TickIndexes(900));
        Assert.Equal([0, 10, 19, 29], histogram.TickIndexes(420));
        var line = column with { Kind = InsightPlotKind.Lines, Points = [new("One", [0.8])] };
        Assert.Equal([0d, 1], line.Ticks);
        Assert.Equal([0d, 0.5, 1], (line with { Unit = InsightUnit.Mbps }).Ticks);
        Assert.Equal(0.5, line.Ratio(0));
    }

    [Fact]
    public void TheTallestColumnFitsItsGapsAndKeepsTinySegmentsVisible()
    {
        var plot = new InsightPlot("", ["A", "B", "C"], [new("One", [999, 0, 1])]);
        var bars = plot.Column(0, 180, plot.Maximum);
        Assert.Equal([0, 2], bars.Select(b => b.Series));
        Assert.Equal(2, bars[^1].Height);
        Assert.Equal(0, bars[^1].Top, 5);
        Assert.Equal(4, bars[0].Top, 5);
        Assert.Equal("1,000", plot.Readout(0)[^1].Value);
    }

    [Fact]
    public void StackedLinesHaveCumulativeHeightsAndShowTheLargestContributionFirst()
    {
        var plot = new InsightPlot("", ["Total", "A", "B", "C"], [new("One", [8, 2, 5, 1])], InsightPlotKind.Stacked);
        Assert.Equal(2, plot.Level(0, 1));
        Assert.Equal(7, plot.Level(0, 2));
        Assert.Equal(8, plot.Level(0, 3));
        var rows = plot.Readout(0);
        Assert.Equal([2, 1, 3, null], rows.Select(r => r.Series));
        Assert.Equal(["5", "2", "1", "8"], rows.Select(r => r.Value));
    }
}
