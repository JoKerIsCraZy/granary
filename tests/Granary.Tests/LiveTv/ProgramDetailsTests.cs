using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv;

/// <summary>The details beside the page, as the web's <c>ProgramSheet.tsx</c>.</summary>
public sealed class ProgramDetailsTests : IDisposable
{
    private readonly LiveTvHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task Details_OpenWithTheCard_AndListWhatFollows()
    {
        var details = await OpenAsync(Item(endsIn: 50, upcoming: 4));

        Assert.Equal("Program 1", details.Text.Heading);
        Assert.Equal((true, "50m left"), (details.Text.IsOn, details.Text.TimeLeft));
        Assert.Equal("Up next on 1 Channel 1", details.Text.UpNextTitle);
        Assert.Equal(["Next 1", "Next 2", "Next 3"], details.UpNext.Select(next => next.Heading));
        Assert.Equal("channel_id=c1&upcoming=5&limit=1", _harness.Asked()[^1]);
    }

    [Fact]
    public async Task AProgramTheLibraryDoesNotKnow_IsDescribedByItsGuide()
    {
        _harness.Library.Answer("api/v2/tv/programs/p1", """
            {"id": "p1", "channel_id": "c1", "start_at": "2026-10-01T11:50:00.000Z", "end_at": "2026-10-01T12:50:00.000Z", "title": "Program 1",
             "is_live": false, "is_new": false, "description": " What the guide says. ", "credits": [{"role": "director", "name": "A. Mora"}]}
            """);

        var details = await OpenAsync(Item(endsIn: 50));

        Assert.Equal("What the guide says.", details.About);
        Assert.Equal(new TvCreditLine("Director", "A. Mora"), Assert.Single(details.Credits));
        Assert.False(details.IsInLibrary);
    }

    [Fact]
    public async Task ATitleOfTheLibrary_OpensItsPage_AndNeedsNoSecondRead()
    {
        var details = await OpenAsync("""
            {"channel": {"id": "c1", "name": "Movies", "mode": "scheduled", "favorite": false, "listed": true},
             "now": {"program": {"id": "p1", "channel_id": "c1", "start_at": "2026-10-01T11:50:00.000Z", "end_at": "2026-10-01T12:50:00.000Z",
                                 "title": "Film", "is_live": false, "is_new": false, "media_item_id": "movie:film"},
                     "summary": {"media_item_id": "movie:film", "type": "movie", "title": "Film", "overview": "Two sentences."}}}
            """);

        Assert.Equal("Two sentences.", details.About);
        Assert.Empty(_harness.Library.Silo.SentTo(HttpMethod.Get, "api/v2/tv/programs/p1"));
        details.OpenInLibraryCommand.Execute(null);
        Assert.Equal((AppRoute.Item, (object?)"movie:film"), _harness.Library.Navigation.Navigations[^1]);
    }

    [Fact]
    public async Task WhenTheProgramEnds_TheDetailsGoOnWithTheChannel()
    {
        var details = await OpenAsync(Item(endsIn: 2, upcoming: 3));
        int asked = _harness.Asked().Count;

        _harness.Clock.Advance(TimeSpan.FromSeconds(75));
        // The last minute counts by the second.
        Assert.Equal("45s left", details.Text.TimeLeft);
        _harness.Clock.Advance(TimeSpan.FromSeconds(50));

        Assert.Equal("Next 1", details.Text.Heading);
        Assert.Equal(["Next 2", "Next 3"], details.UpNext.Select(next => next.Heading));
        Assert.DoesNotContain(_harness.Asked().Skip(asked), query => query.StartsWith("channel_id", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AChannelWhoseListRanOut_KeepsTheLastProgram_WithoutSayingItIsOn()
    {
        var details = await OpenAsync(Item(endsIn: 1));

        _harness.Clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(("Program 1", false, ""), (details.Text.Heading, details.Text.IsOn, details.Text.TimeLeft));
        Assert.Equal("After this on 1 Channel 1", details.Text.UpNextTitle);
    }

    [Fact]
    public async Task AScheduleReadBetweenTwoPrograms_IsTakenAsItIs()
    {
        var details = await OpenAsync(Item(endsIn: 1, upcoming: 2));
        _harness.Channels[0] = new("c1", TvPayloads.Item(TvPayloads.Channel("c1", "Harbour", "1"), now: null,
            TvPayloads.Program("later", "Later", _harness.Now.AddMinutes(40), _harness.Now.AddMinutes(60))));

        _harness.Clock.Advance(TimeSpan.FromSeconds(30));
        details.Refresh();
        _harness.Clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal("Program 1", details.Text.Heading);
        Assert.Equal(["Later"], details.UpNext.Select(next => next.Heading));
        Assert.Equal("Add 1 Harbour to favorites", details.FavoriteLabel);
    }

    [Fact]
    public async Task ClosedDetails_ReadNothingMore()
    {
        _harness.Channels.Add(new("c1", Item(endsIn: 1)));
        var page = await _harness.OpenAsync();
        page.List!.Cards[0].ShowDetailsCommand.Execute(null);
        var details = page.Details!;
        Assert.False(details.Following.IsCompleted);

        page.CloseDetailsCommand.Execute(null);
        await details.Following;

        Assert.Null(page.Details);
    }

    [Fact]
    public async Task TheStarOfTheDetails_IsTheCards()
    {
        _harness.Channels.Add(new("c1", Item(endsIn: 50)));
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/favorites/c1", ScriptedSilo.NetworkError());
        var page = await _harness.OpenAsync();
        page.List!.Cards[0].ShowDetailsCommand.Execute(null);
        Assert.Equal("Add 1 Channel 1 to favorites", page.Details!.FavoriteLabel);

        var turning = new List<bool>();
        // The details turn after the cards.
        page.Details.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProgramDetailsViewModel.IsFavorite))
            {
                turning.Add(page.List.Cards[0].IsFavorite && page.Details.IsFavorite);
            }
        };
        await page.Details.ToggleFavoriteCommand.ExecuteAsync(null);

        Assert.Equal([true, false], turning);
        Assert.False(page.Details.IsFavorite || page.List.Cards[0].IsFavorite);
    }

    [Fact]
    public async Task DetailsOpenedWhileAStarIsSaved_ShowItAsTheCardDoes()
    {
        _harness.Channels.Add(new("c1", Item(endsIn: 50)));
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/favorites/c1", () => answer.Task);
        var page = await _harness.OpenAsync();

        var saving = page.List!.Cards[0].ToggleFavoriteCommand.ExecuteAsync(null);
        page.List.Cards[0].ShowDetailsCommand.Execute(null);

        Assert.True(page.Details!.IsFavorite);
        answer.SetResult(await ScriptedSilo.NoContent()());
        await saving;
        Assert.True(page.Details.IsFavorite);
    }

    private string Item(int endsIn, int upcoming = 0)
    {
        var end = _harness.Now.AddMinutes(endsIn);
        return TvPayloads.Item(TvPayloads.Channel("c1", "Channel 1", "1"), TvPayloads.Program("p1", "Program 1", _harness.Now.AddMinutes(-10), end),
            upcoming: Enumerable.Range(1, upcoming).Select(n => TvPayloads.Program($"n{n}", $"Next {n}", end.AddMinutes((n - 1) * 30), end.AddMinutes(n * 30))));
    }

    private async Task<ProgramDetailsViewModel> OpenAsync(string item)
    {
        _harness.Channels.Add(new("c1", item));
        var page = await _harness.OpenAsync();
        page.List!.Cards[0].ShowDetailsCommand.Execute(null);
        return page.Details!;
    }
}
