using Granary.Core.Api;
using Granary.Tests.Profiles;
using static Granary.Tests.Browse.ItemDetailFixture;
using static Granary.Tests.Browse.ItemDetailPayloads;

namespace Granary.Tests.Browse;

/// <summary>The entries of ⋮ on a title page that the web's ActionBar.tsx has in its overflow menu.</summary>
public sealed class ItemDetailMenuTests
{
    private readonly ItemDetailFixture _fixture = new();

    private static string NotInterested(string id) => "api/v2/not-interested/" + id;

    private static string Watched(string id) => "api/v2/watched/" + id;

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task ATitleStoppedPartWay_CanBeMarkedWatchedOrUnwatched(string playedBefore)
    {
        string movie = Movie.Replace("\"played\": false", $"\"played\": {playedBefore}", StringComparison.Ordinal);
        _fixture.Get(ItemPath(MovieId), Ok(movie)).Get(SimilarPath(MovieId), Ok(MovieSimilar))
            .Silo.On(HttpMethod.Delete, Watched(MovieId), ScriptedSilo.NoContent());
        var detail = await _fixture.LoadAsync(MovieId);
        Assert.Equal("Mark Watched", detail.WatchedLabel);
        Assert.True(detail.CanMarkUnwatched);

        await detail.MarkUnwatchedCommand.ExecuteAsync(null);

        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Delete, Watched(MovieId)));
        Assert.Equal(("Mark Watched", "Play", false), (detail.WatchedLabel, detail.PlayLabel, detail.CanMarkUnwatched));
    }

    [Fact]
    public async Task MarkUnwatched_Refused_KeepsTheSavedPoint()
    {
        _fixture.Movie().Silo.On(HttpMethod.Delete, Watched(MovieId), ScriptedSilo.Problem(500, "internal"));
        var detail = await _fixture.LoadAsync(MovieId);

        await detail.MarkUnwatchedCommand.ExecuteAsync(null);

        Assert.Equal(("Resume", true), (detail.PlayLabel, detail.CanMarkUnwatched));
        Assert.Equal("Could not mark this as unwatched (error 500). Try again.", detail.ActionError);
    }

    [Fact]
    public async Task ASeriesOnItsWay_HasNoMarkUnwatchedOfItsOwn()
    {
        _fixture.Series();

        Assert.False((await _fixture.LoadAsync(SeriesId)).CanMarkUnwatched);
    }

    [Fact]
    public async Task NotInterested_TakesTheTitleOut_AndPutsItBack()
    {
        _fixture.Movie().Silo.On(HttpMethod.Put, NotInterested(MovieId), ScriptedSilo.NoContent());
        _fixture.Silo.On(HttpMethod.Delete, NotInterested(MovieId), ScriptedSilo.NoContent());
        var detail = await _fixture.LoadAsync(MovieId);
        Assert.True(detail.CanMarkNotInterested);
        Assert.Equal("Not Interested", detail.NotInterestedLabel);

        await detail.ToggleNotInterestedCommand.ExecuteAsync(null);

        Assert.Equal("Show in Recommendations", detail.NotInterestedLabel);
        Assert.Equal("We won't recommend this", detail.ActionNotice);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Put, NotInterested(MovieId)));

        await detail.ToggleNotInterestedCommand.ExecuteAsync(null);

        Assert.Equal("Not Interested", detail.NotInterestedLabel);
        Assert.Equal("Back in your recommendations", detail.ActionNotice);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Delete, NotInterested(MovieId)));
        detail.DismissActionNotice();
        Assert.False(detail.HasActionNotice);
    }

    [Fact]
    public async Task NotInterested_Refused_GoesBackAndSaysSo()
    {
        _fixture.Series().Silo.On(HttpMethod.Put, NotInterested(SeriesId), ScriptedSilo.Problem(500, "internal"));
        var detail = await _fixture.LoadAsync(SeriesId);

        await detail.ToggleNotInterestedCommand.ExecuteAsync(null);

        Assert.False(detail.IsNotInterested);
        Assert.Equal("Failed to update Not interested", detail.ActionError);
        Assert.False(detail.HasActionNotice);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Put, NotInterested(SeriesId)));
    }

    [Fact]
    public async Task ASecondClickWhileMarking_IsIgnored()
    {
        var (held, gate) = Held();
        _fixture.Movie().Silo.On(HttpMethod.Put, NotInterested(MovieId), held);
        var detail = await _fixture.LoadAsync(MovieId);

        var first = detail.ToggleNotInterestedCommand.ExecuteAsync(null);
        await detail.ToggleNotInterestedCommand.ExecuteAsync(null);

        Assert.True(detail.IsNotInterested);
        gate.SetResult(NoContentResponse());
        await first;
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Put, NotInterested(MovieId)));
    }

    [Fact]
    public async Task ASeasonAndAnEpisode_TakeNoMark()
    {
        _fixture.Season().Episode();

        Assert.False((await _fixture.LoadAsync(Season3Id)).CanMarkNotInterested);
        Assert.False((await _fixture.LoadAsync(EpisodeId)).CanMarkNotInterested);
    }
}
