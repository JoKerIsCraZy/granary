using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.LiveTv;
using Granary.Core.Playback;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv;

/// <summary>The way back to the last channel (the web's <c>ContinueWatching.tsx</c>), and watching a channel from the page.</summary>
public sealed class ContinueChannelTests : IDisposable
{
    private const string OwnRead = "channel_id=c2&upcoming=5&limit=1";

    private readonly LiveTvHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task TheLastChannel_StandsAboveTheOthers_WithWhatItShows()
    {
        var page = await OpenAsync();

        Assert.True(page.ShowsContinue);
        Assert.Equal(("Program 2", "Resume 2 Channel 2"), (page.Continue.Card!.Text.Heading, page.Continue.ResumeLabel));
        Assert.Equal(1, Reads());
    }

    [Fact]
    public async Task WithoutALastChannel_ThereIsNothingToContinue()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        await page.Continue.Following;

        Assert.False(page.ShowsContinue);
        Assert.Null(page.Continue.Card);
    }

    [Fact]
    public async Task AChannelThatIsGone_IsNotOffered()
    {
        _harness.Settings.Set(LastTvChannel.Key, "\"gone\"");
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        await page.Continue.Following;

        Assert.False(page.ShowsContinue);
    }

    [Fact]
    public async Task ItGoesOnWithTheChannel_ByTheClock()
    {
        var page = await OpenAsync(_harness.On(2, endsInMinutes: 3));

        _harness.Clock.Advance(TimeSpan.FromMinutes(3));

        Assert.Equal("Next 2", page.Continue.Card!.Text.Heading);
    }

    [Fact]
    public async Task WhenItsListRunsOut_ItIsReadAgain()
    {
        var page = await OpenAsync(_harness.On(2, endsInMinutes: 3));
        _harness.Channels[1] = new("c2", _harness.On(2).Replace("Program 2", "Something else"));

        _harness.Clock.Advance(TimeSpan.FromMinutes(3) + OnNowList.Slack);

        Assert.Equal(2, Reads());
        Assert.Equal("Something else", page.Continue.Card!.Text.Heading);
    }

    [Fact]
    public async Task AReadThatFails_IsTriedAgain_AndTheCardStays()
    {
        var page = await OpenAsync(_harness.On(2, endsInMinutes: 3));
        _harness.Instead.Enqueue(ScriptedSilo.Json(HttpStatusCode.InternalServerError, "{}"));
        _harness.Clock.Advance(TimeSpan.FromMinutes(3) + OnNowList.Slack);
        Assert.NotNull(page.Continue.Card);
        int before = Reads();

        _harness.Clock.Advance(TimeSpan.FromSeconds(6));

        Assert.True(Reads() > before);
    }

    [Fact]
    public async Task WhileTheViewerSearches_ItMakesWay()
    {
        var page = await OpenAsync();

        page.Search = "news";
        Assert.False(page.ShowsContinue);
        page.Search = "";
        Assert.True(page.ShowsContinue);
        page.ChooseKindCommand.Execute("movie");
        Assert.False(page.ShowsContinue);
    }

    [Fact]
    public async Task BackFromAnotherChannel_ItIsThatOne()
    {
        var page = await OpenAsync();
        page.Deactivate();
        await _harness.LastChannel.SaveAsync("c3", TestContext.Current.CancellationToken);

        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal("Resume 3 Channel 3", page.Continue.ResumeLabel);
    }

    [Fact]
    public async Task OffScreen_ItReadsNothing()
    {
        var page = await OpenAsync(_harness.On(2, endsInMinutes: 3));
        page.Deactivate();
        int before = Reads();

        _harness.Clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(before, Reads());
    }

    [Fact]
    public async Task ACard_WatchesItsChannel()
    {
        var page = await OpenAsync();
        var card = page.List!.Cards[0];

        Assert.Equal(("Watch 1 Channel 1", true), (card.WatchLabel, card.ShowsPlay));
        card.WatchCommand.Execute(null);

        Assert.Equal("c1", Watched());
    }

    [Fact]
    public async Task TheDetails_WatchTheirChannel_AndClose()
    {
        var page = await OpenAsync();
        page.List!.Cards[2].ShowDetailsCommand.Execute(null);
        var details = page.Details!;

        Assert.Equal(("Watch", "Watch 3 Channel 3"), (details.WatchText, details.WatchLabel));
        details.WatchCommand.Execute(null);

        Assert.Equal("c3", Watched());
        Assert.Null(page.Details);
    }

    [Fact]
    public async Task AScheduledChannelWithNothingOn_SaysThatItStartsByItself()
    {
        _harness.Channels.Add(new("c1", """
            {"channel": {"id": "c1", "name": "Movies", "mode": "scheduled", "favorite": false, "listed": true}, "reason": "no_program"}
            """));
        var page = await _harness.OpenAsync();
        var card = page.List!.Cards[0];

        Assert.Equal((false, true), (card.ShowsPlay, card.IsWaiting));
        Assert.Equal("This channel has nothing scheduled. It starts by itself when something comes on.", card.WatchHint);
    }

    private async Task<LiveTvViewModel> OpenAsync(string? second = null)
    {
        _harness.Settings.Set(LastTvChannel.Key, "\"c2\"");
        _harness.Fill(3);
        if (second is not null)
        {
            _harness.Channels[1] = new("c2", second);
        }
        return await _harness.OpenAsync();
    }

    private int Reads() => _harness.Asked().Count(query => query == OwnRead);

    private string? Watched()
    {
        var (route, parameter) = _harness.Library.Navigation.Navigations[^1];
        Assert.Equal(AppRoute.Player, route);
        return Assert.IsType<PlayRequest>(parameter).ChannelId;
    }
}
