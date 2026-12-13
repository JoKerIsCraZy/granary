using Granary.Core.Api.Catalog;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Detail;
using Granary.Tests.Profiles;
using Granary.Tests.Settings;
using static Granary.Tests.Browse.ItemDetailFixture;
using static Granary.Tests.Browse.ItemDetailPayloads;

namespace Granary.Tests.Browse;

/// <summary>
/// A file that holds several episodes: the server lists it as one row for its first episode, with
/// <c>episode_number_end</c> and <c>spanned_episodes</c> (silo-server docs/catalog-api.md, "Multi-episode files").
/// </summary>
public sealed class MultiEpisodeRowTests
{
    private static readonly Uri Server = ScriptedSilo.Base;

    /// <summary>Season 3 with one file for episodes 1 and 2, described differently, and episode 3.</summary>
    private const string RangeRows = """
        {
          "items": [
            { "content_id": "episode-tmdb-96677-3-1", "season_number": 3, "episode_number": 1, "title": "Chapter 1",
              "overview": "Assane returns to Paris.", "episode_number_end": 2,
              "spanned_episodes": [
                { "content_id": "episode-tmdb-96677-3-2", "episode_number": 2, "title": "Chapter 2", "overview": "He meets Claire." } ] },
            { "content_id": "episode-tmdb-96677-3-3", "season_number": 3, "episode_number": 3, "title": "Chapter 3" }
          ]
        }
        """;

    private readonly ItemDetailFixture _fixture = new();

    private static Episode Row(int number, int? end = null, string title = "T") => new()
    {
        ContentId = $"e{number}",
        SeasonNumber = 12,
        EpisodeNumber = number,
        Title = title,
        EpisodeNumberEnd = end,
        SpannedEpisodes = end is { } last
            ? [.. Enumerable.Range(number + 1, last - number).Select(n => new SpannedEpisode { ContentId = $"e{n}", EpisodeNumber = n, Title = $"T{n}" })]
            : [],
        Files = [new EpisodeFile { FileId = $"f{number}" }],
    };

    [Fact]
    public void ARowOfSeveralEpisodes_IsNamedByItsRange_AndSaysHowManyItPlays()
    {
        var card = MediaCardFactory.Episode(Row(15, 16, "Finale") with { AirDate = "2026-10-23", Runtime = 88 }, Server);

        Assert.Equal("S12E15–E16 · Finale", card.Title);
        Assert.Equal("2 episodes · Oct 23, 2026 · 1h 28m", card.Subtitle);
    }

    [Fact]
    public void ARowOfOneEpisode_IsAsBefore_AlsoWithAnEndThatIsNotPastIt()
    {
        var plain = MediaCardFactory.Episode(Row(15, title: "Finale") with { AirDate = "2026-10-23", Runtime = 44 }, Server);
        var same = MediaCardFactory.Episode(Row(15, title: "Finale") with { EpisodeNumberEnd = 15, AirDate = "2026-10-23", Runtime = 44 }, Server);

        Assert.Equal("S12E15 · Finale", plain.Title);
        Assert.Equal("Oct 23, 2026 · 44m", plain.Subtitle);
        Assert.Equal((plain.Title, plain.Subtitle), (same.Title, same.Subtitle));
    }

    [Fact]
    public void TheEpisodesARowPlays_AreNoGap_AndNoPlaceAmongTheRows()
    {
        IReadOnlyList<Episode> listed = [Row(1), Row(2, 3), Row(4), Row(7)];

        var gap = Assert.Single(SeasonGaps.Find(listed));
        Assert.Equal((5, 6), (gap.First, gap.Last));

        // A place the calendar named for episode 3 stays out: the second row plays it.
        IReadOnlyList<DetailEpisodePlaceholder> places =
            [new(3, IsMissing: true, "E3", null, "three"), new(5, IsMissing: true, "E5", null, "five")];
        var entries = SeasonGaps.Among<object>(listed, [.. listed], places, place => place);
        Assert.Equal(["e1", "e2", "e4", "five", "e7"], entries.Select(e => e is Episode row ? row.ContentId : ((DetailEpisodePlaceholder)e).AccessibleName));
    }

    [Fact]
    public void TheEpisodeBeforeOneARowPlays_IsTheRowBeforeThatRow()
    {
        IReadOnlyList<Episode> listed = [Row(1), Row(2, 3), Row(4)];

        // Episode 3 plays the second row's video: stepping back from it leaves that video.
        Assert.Equal("e1", NextEpisode.Before(listed, 12, 3)?.ContentId);
        Assert.Equal("e2", NextEpisode.Before(listed, 12, 4)?.ContentId);
        Assert.Equal("e4", NextEpisode.After(listed, 12, 3)?.ContentId);
        Assert.Equal("e4", NextEpisode.After(listed, 12, 2)?.ContentId);
    }

    [Fact]
    public async Task TheFirstEpisodesPage_NamesTheWholeRange_AndHasATabForEachDescription()
    {
        _fixture.Episode().Get(SeriesEpisodesPath(SeriesId, 3), Ok(RangeRows));

        var detail = await _fixture.LoadAsync(EpisodeId);

        Assert.Equal("Episodes 1–2", detail.Breadcrumbs[^1].Label);
        Assert.Equal("S3 E1–E2 · 2 episodes · 52m · Oct 23, 2026", detail.MetaLine);
        Assert.Null(detail.PartOf);
        Assert.Equal(["S03E01–E02 · Chapter 1", "S03E03 · Chapter 3"], detail.MoreEpisodes.Select(c => c.Title));
        Assert.Equal("2 episodes", detail.MoreEpisodes[0].Subtitle);
        Assert.Equal(2, detail.MoreEpisodesRow.Count);

        Assert.True(detail.HasOverviewParts);
        Assert.Equal(["E01 · Chapter 1", "E02 · Chapter 2"], detail.OverviewParts.Select(p => p.Label));
        Assert.Equal(EpisodeId, detail.SelectedOverviewPart?.Value);
        Assert.Equal("Assane returns to Paris.", detail.Overview);

        detail.SelectedOverviewPart = detail.OverviewParts[1];
        Assert.Equal("He meets Claire.", detail.Overview);

        detail.SelectedOverviewPart = detail.OverviewParts[0];
        Assert.Equal("Assane returns to Paris.", detail.Overview);
    }

    [Fact]
    public async Task EpisodesDescribedAlike_ShareOneDescription()
    {
        _fixture.Episode().Get(SeriesEpisodesPath(SeriesId, 3), Ok(RangeRows.Replace("He meets Claire.", " Assane returns to Paris. ", StringComparison.Ordinal)));

        var detail = await _fixture.LoadAsync(EpisodeId);

        Assert.Equal("Episodes 1–2", detail.Breadcrumbs[^1].Label);
        Assert.False(detail.HasOverviewParts);
        Assert.Empty(detail.OverviewParts);
        Assert.Equal("Assane returns to Paris.", detail.Overview);
    }

    [Fact]
    public async Task ALaterEpisodesPage_PointsToTheRowThatPlaysIt()
    {
        string second = ItemDetailPayloads.Episode.Replace(EpisodeId, Episode2Id, StringComparison.Ordinal)
            .Replace("\"episode_number\": 1", "\"episode_number\": 2", StringComparison.Ordinal)
            .Replace("\"title\": \"Chapter 1\"", "\"title\": \"Chapter 2\"", StringComparison.Ordinal);
        _fixture.Episode().Get(ItemPath(Episode2Id), Ok(second)).Get(SeriesEpisodesPath(SeriesId, 3), Ok(RangeRows));

        var detail = await _fixture.LoadAsync(Episode2Id);

        Assert.Equal(new DetailCrumb("Part of S03E01–E02 · Chapter 1", EpisodeId, IsFirst: true), detail.PartOf);
        Assert.True(detail.HasPartOf);
        Assert.Equal("Episode 2", detail.Breadcrumbs[^1].Label);
        Assert.Equal("S3 E2 · 52m · Oct 23, 2026", detail.MetaLine);
        Assert.False(detail.HasOverviewParts);
        // The row whose video plays this episode is the one marked in More Episodes, and no other.
        Assert.Equal(EpisodeId, Assert.Single(detail.MoreEpisodes, c => c.IsCurrent).Id);

        detail.OpenCrumbCommand.Execute(detail.PartOf);
        Assert.Equal(EpisodeId, _fixture.Navigation.Navigations[^1].Parameter as string);
    }

    // The page of the row's first episode, not watched, for a profile that hides unwatched episodes' descriptions.
    private async Task<ItemDetailViewModel> UnwatchedRowPageAsync(string rows)
    {
        _fixture.Spoilers = await SpoilerSwitches.StartedAsync(images: true, overviews: true);
        _fixture.Get(ItemPath(EpisodeId), Ok(ItemDetailPayloads.Episode.Replace("\"played\": true", "\"played\": false", StringComparison.Ordinal)))
            .Get(SeasonsPath(SeriesId), Ok(SeriesSeasons))
            .Get(SeriesEpisodesPath(SeriesId, 3), Ok(rows));
        return await _fixture.LoadAsync(EpisodeId);
    }

    private static bool InfoHasOverview(ItemDetailViewModel detail) =>
        detail.InfoSections.SelectMany(s => s.Rows).Any(row => row.Label == "Overview");

    [Fact]
    public async Task AnUnwatchedRow_HidesEveryTabsDescription_UntilTheViewerAsksOnce()
    {
        var detail = await UnwatchedRowPageAsync(RangeRows);

        // The page's episode decides for every description of its video, as the web's partsHidden.
        Assert.True(detail.IsOverviewHidden);
        detail.SelectedOverviewPart = detail.OverviewParts[1];
        Assert.True(detail.IsOverviewHidden);
        Assert.False(detail.ShowsOverview);
        Assert.False(InfoHasOverview(detail));

        detail.RevealOverviewCommand.Execute(null);

        Assert.True(detail.ShowsOverview);
        Assert.Equal("He meets Claire.", detail.Overview);
        detail.SelectedOverviewPart = detail.OverviewParts[0];
        Assert.True(detail.ShowsOverview);
        Assert.Equal("Assane returns to Paris.", detail.Overview);
        Assert.True(InfoHasOverview(detail));
    }

    [Fact]
    public async Task ATabWithoutADescription_KeepsTheFirstEpisodesOutOfTheInfoDialog()
    {
        var detail = await UnwatchedRowPageAsync(RangeRows.Replace(", \"overview\": \"He meets Claire.\"", "", StringComparison.Ordinal));
        Assert.True(detail.HasOverviewParts);
        Assert.True(detail.IsOverviewHidden);
        Assert.False(InfoHasOverview(detail));

        // The second episode has nothing to hide; the dialog still lists the first one's description, which stays out.
        detail.SelectedOverviewPart = detail.OverviewParts[1];

        Assert.Equal("", detail.Overview);
        Assert.False(detail.IsOverviewHidden);
        Assert.False(InfoHasOverview(detail));

        detail.SelectedOverviewPart = detail.OverviewParts[0];
        Assert.True(detail.IsOverviewHidden);
        Assert.False(InfoHasOverview(detail));

        detail.RevealOverviewCommand.Execute(null);
        Assert.True(InfoHasOverview(detail));
    }

    [Fact]
    public async Task ASeasonListedWithoutRanges_ShowsItsEpisodePageAsBefore()
    {
        var detail = await _fixture.Episode().LoadAsync(EpisodeId);

        Assert.Equal("Episode 1", detail.Breadcrumbs[^1].Label);
        Assert.Equal("S3 E1 · 52m · Oct 23, 2026", detail.MetaLine);
        Assert.Null(detail.PartOf);
        Assert.False(detail.HasPartOf);
        Assert.False(detail.HasOverviewParts);
    }
}
