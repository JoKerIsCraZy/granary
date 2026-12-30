using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;

namespace Granary.Tests.Admin;

public sealed class InsightCatalogTests
{
    // One library has a single play out of six. In this example it leads the list, but is still only 16.7% full.
    private const string LibraryJson = """
        {
          "summary":{"titles":6056,"played_titles":1,"played_share":0.000165,"never_started":5992,"added_titles":157},
          "oldest_history_at":"2026-10-21T02:11:00Z",
          "libraries":[
            {"library_id":"1","name":"Small","titles":6,"played_titles":1,"played_share":0.16666667,"never_started":1},
            {"library_id":"2","name":"Large","titles":610,"played_titles":0,"played_share":0,"never_started":585}
          ],
          "genres":[{"key":"Comedy","plays":2,"titles":1},{"key":"unknown","plays":1,"titles":1}],
          "content_ratings":[{"key":"R","plays":2,"titles":1}],
          "decades":[{"key":"2010","plays":2,"titles":1},{"key":"unknown","plays":1,"titles":1}],
          "time_to_first_play":[{"key":"day","sessions":0},{"key":"not_yet","sessions":157}],
          "recently_added_unplayed":[{"content_id":"99","title":"Example","year":2024,
            "library_name":"Large","added_at":"2026-11-18T02:30:00Z"}]
        }
        """;

    private static InsightReport Library() => InsightPresentation.Library(
        JsonSerializer.Deserialize(LibraryJson, AdminJsonContext.Default.InsightLibrary)!, TimeZoneInfo.Utc);

    [Fact]
    public void LibraryShareHasAnAbsoluteScaleAndCarriesBothCounts()
    {
        var report = Library();
        var coverage = report.Sections[0];
        Assert.Equal("0.0%", report.Cards[0].Value);
        Assert.Equal("Info", report.Cards[2].Accent);
        Assert.DoesNotContain(":", report.Cards[1].Hint!, StringComparison.Ordinal);
        Assert.Equal(2, coverage.Series);
        Assert.Equal("insights-library-coverage", coverage.WidgetId);
        Assert.Equal(0.167, coverage.Fraction(coverage.Rows[0]), 5);
        Assert.Equal(0, coverage.Fraction(coverage.Rows[1]));
        Assert.Equal(["16.7% played", "1 of 6 titles · 1 never started"], coverage.Rows[0].Cells);
        Assert.Equal("1", coverage.Rows[0].Link!.LibraryId);
    }

    [Fact]
    public void LibraryRankingsUseTheirOwnPeakAndShowTitlesAlongsidePlays()
    {
        var sections = Library().Sections;
        var genre = sections[1];
        Assert.Equal(0, genre.Series);
        Assert.Equal(1, sections[2].Series);
        Assert.Equal(1, genre.Fraction(genre.Rows[0]));
        Assert.Equal(0.5, genre.Fraction(genre.Rows[1]));
        Assert.Equal(["2 plays", "1 title"], genre.Rows[0].Cells);
        Assert.Equal(AppText.Get("web.admin.insights.library.unknown"), genre.Rows[1].Label);
        Assert.Equal(3, sections[4].Series);
        Assert.Equal("0 titles", sections[4].Rows[0].Cells.Single());
        Assert.Equal("157 titles", sections[4].Rows[1].Cells.Single());
        Assert.Equal("99", Assert.Single(sections[5].Rows).Link!.ItemId);
    }

    [Fact]
    public void ReleaseDecadesUseColumnsWithLocalizedTicks()
    {
        var plot = Assert.Single(Library().Sections[3].Plots!);
        Assert.False(plot.Lines);
        Assert.Equal("2010s", plot.Points[0].Label);
        Assert.Equal(AppText.Get("web.admin.insights.library.unknown"), plot.Points[1].Label);
        Assert.Equal([2d, 1d], plot.Points.Select(p => Assert.Single(p.Values)));
    }

    [Fact]
    public void EmptyAndUnusableCountsDoNotFillAList()
    {
        var s = new InsightSection("Test", [new("Zero", [], 0), new("Missing", []), new("Invalid", [], double.NaN)]);
        Assert.All(s.Rows, row => Assert.Equal(0, s.Fraction(row)));
        var fixedScale = s with { FixedMaximum = 1 };
        Assert.Equal(1, fixedScale.Fraction(new("Over", [], 1.5)));
        Assert.Equal(0, fixedScale.Fraction(new("Under", [], -1)));
    }
    [Fact]
    public void TitleRankingsUseReturnedSortAndShowTheOtherMetrics()
    {
        const string json = """
            {
              "sort":"viewers",
              "movies":[{"content_id":"7","title":" Film ","year":2024,"plays":9,"viewers":3,"watch_seconds":4200}],
              "libraries":[{"library_id":"8","name":"Library","plays":11,"viewers":4,"watch_seconds":1800}],
              "least_finished":[{"content_id":"9","title":"Again","plays":6,"completed_plays":1}]
            }
            """;
        var report = InsightPresentation.Titles(JsonSerializer.Deserialize(json, AdminJsonContext.Default.InsightTitles)!, "plays");
        var movie = Assert.Single(report.Sections[0].Rows);
        Assert.Equal("Film (2024)", movie.Label);
        Assert.Equal("3 viewers", movie.Cells[0]);
        Assert.Contains("9 plays", movie.Cells[1], StringComparison.Ordinal);
        Assert.DoesNotContain("viewers", movie.Cells[1], StringComparison.Ordinal);
        Assert.Contains("11 plays", Assert.Single(report.Sections[2].Rows).Cells[1], StringComparison.Ordinal);
        var unfinished = Assert.Single(report.Sections[3].Rows);
        Assert.Equal(83d, unfinished.Amount);
        Assert.Contains("83%", unfinished.Cells[0], StringComparison.Ordinal);
        Assert.Equal([0, 1, 2, 3], report.Sections.Select(s => s.Series));
    }
}
