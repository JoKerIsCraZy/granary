using System.Net;
using Granary.Core.Api.LiveTv;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv;

/// <summary>How a list of On Now is read and kept up to date, through the page that owns it.</summary>
public sealed class OnNowListTests : IDisposable
{
    private readonly LiveTvHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task TheList_IsReadAPageAtATime_AsFarAsTheViewerComes()
    {
        _harness.Fill(120);
        var list = (await OpenListAsync()).List!;

        Assert.Equal(50, list.Cards.Count);
        Assert.True(list.CanLoadMore);
        await list.LoadMoreCommand.ExecuteAsync(null);
        await list.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(120, list.Cards.Count);
        Assert.False(list.CanLoadMore);
        Assert.Equal(["limit=50", "offset=50&limit=50", "offset=100&limit=50"], _harness.Asked());
    }

    [Fact]
    public async Task WhenAProgramEnds_ItsPageIsReadAgainInPlace()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        var before = page.List!.Cards.ToList();
        _harness.Channels[1] = new("c2", TvPayloads.Item(TvPayloads.Channel("c2", "Channel 2", "2"),
            TvPayloads.Program("n2", "Next 2", _harness.Now.AddMinutes(50), _harness.Now.AddMinutes(80))));

        _harness.Clock.Advance(TimeSpan.FromMinutes(50) + OnNowList.Slack);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal(before, page.List.Cards);
        Assert.Equal("Next 2", page.List.Cards[1].Text.Heading);
        Assert.Equal(2, _harness.Asked().Count);
    }

    [Fact]
    public async Task APageOffScreen_IsReadAgainOnlyWhenItComesBack()
    {
        _harness.Fill(100);
        var page = await OpenListAsync();
        var list = page.List!;
        await list.LoadMoreCommand.ExecuteAsync(null);
        list.SetShown(60, 70);

        _harness.Clock.Advance(TimeSpan.FromMinutes(50) + OnNowList.Slack);
        await list.Reading;
        Assert.Equal(["limit=50", "offset=50&limit=50", "offset=50&limit=50"], _harness.Asked());

        list.SetShown(0, 10);
        await list.Reading;
        Assert.Equal("limit=50", _harness.Asked()[^1]);
    }

    [Fact]
    public async Task ClipsOfSeconds_DoNotReadThePageInATightLoop()
    {
        _harness.Channels.Add(new("c1", _harness.On(1, endsInMinutes: 0)));
        var page = await _harness.OpenAsync();

        _harness.Clock.Advance(TimeSpan.FromSeconds(19));
        await LiveTvHarness.SettleAsync(page);
        Assert.Single(_harness.Asked());

        _harness.Clock.Advance(TimeSpan.FromSeconds(1));
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(2, _harness.Asked().Count);
    }

    [Fact]
    public async Task ARefreshThatFails_KeepsTheCards_AndWaitsLongerEachTime()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        for (int failure = 0; failure < 3; failure++)
        {
            _harness.Instead.Enqueue(ScriptedSilo.NetworkError());
        }

        _harness.Clock.Advance(TimeSpan.FromMinutes(50) + OnNowList.Slack);
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal((3, LibraryLoadState.Ready, 2), (page.List!.Cards.Count, page.State, _harness.Asked().Count));

        _harness.Clock.Advance(TimeSpan.FromSeconds(20));
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(3, _harness.Asked().Count);
        _harness.Clock.Advance(TimeSpan.FromSeconds(20));
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(3, _harness.Asked().Count);
        _harness.Clock.Advance(TimeSpan.FromSeconds(20));
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(4, _harness.Asked().Count);
    }

    [Fact]
    public async Task ANextPageThatFails_WaitsForTryAgain()
    {
        _harness.Fill(80);
        var list = (await OpenListAsync()).List!;
        _harness.Instead.Enqueue(ScriptedSilo.NetworkError());

        await list.LoadMoreCommand.ExecuteAsync(null);
        Assert.True(list.HasError);
        Assert.Equal((50, LibraryLoadState.Ready, false), (list.Cards.Count, list.State, list.CanLoadMore));

        await list.RetryCommand.ExecuteAsync(null);
        Assert.Equal((80, false), (list.Cards.Count, list.HasError));
    }

    [Fact]
    public async Task ALineupThatChanged_IsReadAgainOnScreen()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        _harness.Channels.RemoveAt(0);
        _harness.Revision = "next";

        _harness.Changes.Report(new("next", IsSchedule: false));
        await LiveTvHarness.SettleAsync(page);
        _harness.Clock.Advance(OnNowList.StaleGap);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal(["c2", "c3"], page.List!.Cards.Select(card => card.Item.Channel.Id));
        Assert.Equal(2, page.ChannelCount);
    }

    [Fact]
    public async Task AChangeWhileThePageIsRead_IsReadOnceMore()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        _harness.Gate = new TaskCompletionSource();
        _harness.Clock.Advance(TimeSpan.FromMinutes(50) + OnNowList.Slack);
        _harness.Changes.Report(new(null, IsSchedule: true));
        _harness.Gate.SetResult();
        _harness.Gate = null;
        await LiveTvHarness.SettleAsync(page);
        int asked = _harness.Asked().Count;

        _harness.Clock.Advance(OnNowList.StaleGap);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal(asked + 1, _harness.Asked().Count);
    }

    [Fact]
    public async Task AShelfScrolledAway_IsReadAgainOnlyWhenItIsBack()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        var list = page.List!;

        list.SetInView(false);
        page.Deactivate();
        await page.ActivateAsync();
        _harness.Clock.Advance(TimeSpan.FromHours(1));
        await LiveTvHarness.SettleAsync(page);
        Assert.Single(_harness.Asked());

        list.SetInView(true);
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(2, _harness.Asked().Count);
    }

    [Fact]
    public async Task TheSameLineupNamedAgain_ReadsNothing()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        int asked = _harness.Library.Silo.Sent.Count;

        _harness.Changes.Report(new(_harness.Revision, IsSchedule: false));
        await LiveTvHarness.SettleAsync(page);
        _harness.Clock.Advance(OnNowList.StaleGap);

        Assert.Equal(asked, _harness.Library.Silo.Sent.Count);
    }

    [Fact]
    public async Task ASearchTheServerStillIndexes_IsAskedAgainSoon()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        _harness.More = ", \"search_partial\": true, \"search_revision\": \"s1\"";
        page.Search = "nothing has this";
        _harness.Clock.Advance(LiveTvViewModel.SearchDelay);
        await LiveTvHarness.SettleAsync(page);
        // More may be found in a moment: nothing is not the answer yet.
        Assert.Equal((LibraryLoadState.Loading, true), (page.State, page.IsSearchPartial));

        _harness.More = ", \"search_partial\": false, \"search_revision\": \"s2\"";
        _harness.Clock.Advance(OnNowList.PartialSearchRefresh);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal((LibraryLoadState.Empty, false), (page.State, page.IsSearchPartial));
        Assert.Equal("Clear search", page.EmptyAction);
    }

    [Fact]
    public async Task AListThatIsGone_TakesNoAnswer()
    {
        _harness.Fill(3);
        _harness.Gate = new TaskCompletionSource();
        var page = _harness.Create();
        var opening = page.ActivateAsync();
        await page.Reloading;
        await opening;
        var first = page.List!;
        page.ShowFavoritesCommand.Execute(null);

        _harness.Gate.SetResult();
        await first.Reading;
        await LiveTvHarness.SettleAsync(page);

        Assert.Empty(first.Cards);
        Assert.NotSame(first, page.List);
        Assert.Equal(LibraryLoadState.Empty, page.State);
    }

    private async Task<LiveTvViewModel> OpenListAsync()
    {
        _harness.Choices.Remember(choice => choice with { Layout = Granary.Core.LiveTv.OnNowLayout.List });
        return await _harness.OpenAsync();
    }
}
