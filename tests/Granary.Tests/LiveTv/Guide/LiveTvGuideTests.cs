using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.LiveTv;
using Granary.Core.ViewModels.LiveTv.Guide;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv.Guide;

/// <summary>Live TV's page with its Full Guide (the web's <c>LiveTV.guide.test.tsx</c>).</summary>
public sealed class LiveTvGuideTests : IDisposable
{
    private readonly LiveTvHarness _harness = new();

    public LiveTvGuideTests() => _harness.Choices.Remember(choice => choice with { View = null });

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task ThePageOpensOnTheGuide_AndReadsNothingElse()
    {
        _harness.Fill(60);

        var page = await OpenAsync();

        Assert.True(page is { IsFullGuide: true, State: LibraryLoadState.Ready });
        Assert.Equal((60, "18:00 on c1"), (page.Guide!.Grid.Total, page.Guide.Panel!.Text.Heading));
        Assert.Equal(["start=2026-10-02T17:00:00.000Z&end=2026-10-02T23:00:00.000Z&limit=50&include=summary"], Reads());
        Assert.Empty(_harness.Asked());
    }

    [Fact]
    public async Task OnNow_IsRemembered_AndTheGuideStandsWhereItWasLeft()
    {
        _harness.Fill(3);
        var page = await OpenAsync();
        page.Guide!.Grid.ScrollTo(page.Guide.Grid.Left + 900, 0);
        double left = page.Guide.Grid.Left;
        var guide = page.Guide;

        page.SetViewCommand.Execute(LiveTvView.OnNow);
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal((true, 3), (page.IsOnNow, page.List!.Cards.Count));
        Assert.Equal(LiveTvView.OnNow, _harness.NewChoicesOnceSaved().View);

        page.SetViewCommand.Execute(LiveTvView.FullGuide);
        await LiveTvHarness.SettleAsync(page);
        Assert.Same(guide, page.Guide);
        Assert.Equal((left, LibraryLoadState.Ready), (page.Guide!.Grid.Left, page.State));
    }

    [Fact]
    public async Task TheFilters_AreTheGuidesToo()
    {
        _harness.Fill(3);
        _harness.Channels.Add(new("c4", _harness.On(4, favorite: true)));
        var page = await OpenAsync();

        page.ShowFavoritesCommand.Execute(null);
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(1, page.Guide!.Grid.Total);
        Assert.Contains(Reads(), query => query.StartsWith("favorites_only=true", StringComparison.Ordinal));

        page.Search = "nothing of the kind";
        _harness.Clock.Advance(LiveTvViewModel.SearchDelay);
        await LiveTvHarness.SettleAsync(page);
        Assert.True(page.IsEmpty);
        Assert.NotEqual("", page.EmptyTitle);
    }

    [Fact]
    public async Task ItOpensAtTheChannelWatchedLast_OrAtTheTopWhereTheListHasNotGotIt()
    {
        _harness.Fill(120);
        _harness.Settings.Set(LastTvChannel.Key, "\"c100\"");
        var page = await OpenAsync();

        Assert.Equal((97, 101), page.Guide!.Grid.Rows);
        Assert.Equal("18:00 on c100", page.Guide.Panel!.Text.Heading);
        Assert.Contains("around=c100&limit=1", _harness.Asked(LiveTvHarness.ChannelsPath));

        _harness.Channels[0] = new("c1", _harness.On(1, favorite: true));
        page.ShowFavoritesCommand.Execute(null);
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal((LibraryLoadState.Ready, 1), (page.State, page.Guide.Grid.Total));
    }

    [Fact]
    public async Task AStar_TurnsInItsRowAtOnce_AndBackWhenItIsNotSaved()
    {
        _harness.Fill(3);
        var page = await OpenAsync();
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/favorites/c2", () => answer.Task);

        page.Guide!.Grid.ToggleFavorite(1);
        Assert.True(page.Guide.Grid.RowAt(1)!.Channel.Favorite);

        answer.SetResult(await ScriptedSilo.Problem(500, "internal_error")());
        await LiveTvHarness.SettleAsync(page);
        Assert.False(page.Guide.Grid.RowAt(1)!.Channel.Favorite);
        Assert.True(page.NoticeFailed);
    }

    [Fact]
    public async Task ASearchTheServerRefuses_IsSaidInTheGuideToo()
    {
        _harness.Fill(3);
        var page = await OpenAsync();
        _harness.InsteadOfGuide.Enqueue(ScriptedSilo.Problem(400, "validation_failed"));

        page.Search = "one two three";
        _harness.Clock.Advance(LiveTvViewModel.SearchDelay);
        await LiveTvHarness.SettleAsync(page);

        Assert.True(page is { IsSearchRefused: true, HasError: true });
    }

    [Fact]
    public async Task AFailedGuide_IsReadAgainByRetry()
    {
        _harness.Fill(3);
        _harness.InsteadOfGuide.Enqueue(ScriptedSilo.NetworkError());
        var page = await OpenAsync();
        Assert.Equal(LibraryLoadState.Error, page.State);
        Assert.NotEqual("", page.Message);

        await page.RetryCommand.ExecuteAsync(null);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal(LibraryLoadState.Ready, page.State);
    }

    [Fact]
    public async Task BehindOnNow_AFailedGuide_DoesNotTakeItsRetry()
    {
        _harness.Fill(3);
        _harness.InsteadOfGuide.Enqueue(ScriptedSilo.NetworkError());
        var page = await OpenAsync();
        _harness.Instead.Enqueue(ScriptedSilo.NetworkError());
        page.SetViewCommand.Execute(LiveTvView.OnNow);
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(LibraryLoadState.Error, page.State);

        await page.RetryCommand.ExecuteAsync(null);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal((LibraryLoadState.Ready, 3), (page.State, page.List!.Cards.Count));
    }

    [Fact]
    public async Task AProgramFoundBySearching_OpensInTheGuide_WithoutTheSearch()
    {
        _harness.OpenOnNow();
        _harness.Fill(60);
        var page = await OpenAsync();
        page.Search = "Channel 40";
        _harness.Clock.Advance(LiveTvViewModel.SearchDelay);
        await LiveTvHarness.SettleAsync(page);

        page.OpenGuideAt("c40", new DateTimeOffset(2026, 10, 3, 9, 0, 0, TimeSpan.Zero));
        Size(page);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal((true, "", 60), (page.IsFullGuide, page.Search, page.Guide!.Grid.Total));
        Assert.Equal("09:00 on c40", page.Guide.Panel!.Text.Heading);
        // The way there is no choice of a view.
        Assert.Equal(LiveTvView.OnNow, _harness.NewChoicesOnceSaved().View);
    }

    [Fact]
    public async Task AProgramFoundInThePlayer_OpensAmongAllChannels_AsThePageDoes()
    {
        _harness.OpenOnNow();
        _harness.Choices.Remember(choice => choice with { FavoritesOnly = true });
        _harness.Fill(60);
        var page = _harness.Create();

        page.OpenGuide(new LiveTvGuideRouteParameter("c40", new DateTimeOffset(2026, 10, 3, 9, 0, 0, TimeSpan.Zero)));
        await page.ActivateAsync();
        Size(page);
        await LiveTvHarness.SettleAsync(page);

        Assert.True(page is { IsFullGuide: true, ShowsAll: true });
        Assert.Equal("09:00 on c40", page.Guide!.Panel!.Text.Heading);
        Assert.True(_harness.NewChoicesOnceSaved().FavoritesOnly);
    }

    [Fact]
    public async Task TheGuideOpenedFromThePlayer_KeepsWhatThePageIsNarrowedTo()
    {
        _harness.OpenOnNow();
        _harness.Choices.Remember(choice => choice with { FavoritesOnly = true });
        _harness.Fill(3);
        var page = _harness.Create();

        page.OpenGuide(new LiveTvGuideRouteParameter());
        await page.ActivateAsync();
        Size(page);
        await LiveTvHarness.SettleAsync(page);

        Assert.True(page is { IsFullGuide: true, FavoritesOnly: true });
        Assert.True(page.Guide!.FollowsNow);
    }

    [Fact]
    public async Task ACardsLaterProgram_OpensInTheGuide()
    {
        _harness.OpenOnNow();
        _harness.Fill(60);
        var start = new DateTimeOffset(2026, 10, 3, 9, 0, 0, TimeSpan.Zero);
        _harness.Channels[39] = new("c40", TvPayloads.Item(TvPayloads.Channel("c40", "Channel 40", "40",
            more: $$""", "matched": {"by": "upcoming", "program_id": "x", "program_title": "Match", "program_start_at": "{{start.UtcDateTime:O}}"}""")));
        var page = await OpenAsync();
        page.Search = "Channel 40";
        _harness.Clock.Advance(LiveTvViewModel.SearchDelay);
        await LiveTvHarness.SettleAsync(page);
        var card = page.List!.Cards[0];
        Assert.Equal(start, card.Text.MatchStart);

        card.ShowMatchCommand.Execute(null);
        Size(page);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal((true, ""), (page.IsFullGuide, page.Search));
        Assert.Equal("09:00 on c40", page.Guide!.Panel!.Text.Heading);
    }

    [Fact]
    public async Task AChangedLineup_IsReadAgain_AndTheChannelsStayInPlace()
    {
        _harness.Fill(120);
        var page = await OpenAsync();
        page.Guide!.Grid.ScrollTo(page.Guide.Grid.Left, 60 * page.Guide.Grid.RowHeight);
        _harness.Clock.Advance(GuideSheet.Rest);
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal("c61", page.Guide.Grid.RowAt(60)!.Channel.Id);

        _harness.Channels.Insert(0, new("c999", _harness.On(999)));
        _harness.Revision = "another";
        _harness.Changes.Report(new("another", IsSchedule: false));
        await LiveTvHarness.SettleAsync(page);
        _harness.Clock.Advance(GuideSheet.StaleGap);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal((61, "c61"), (page.Guide.Grid.Rows.First, page.Guide.Grid.RowAt(61)!.Channel.Id));
    }

    [Fact]
    public async Task ThePageLeft_NothingIsRead()
    {
        _harness.Fill(3);
        var page = await OpenAsync();
        int before = Reads().Count;

        page.Deactivate();
        _harness.Clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(before, Reads().Count);
    }

    [Fact]
    public async Task BehindOnNow_TheGuideReadsNothing_AlsoAfterAnotherPage()
    {
        _harness.Fill(3);
        var page = await OpenAsync();
        page.SetViewCommand.Execute(LiveTvView.OnNow);
        await LiveTvHarness.SettleAsync(page);
        int before = Reads().Count;

        _harness.Clock.Advance(TimeSpan.FromHours(1));
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(before, Reads().Count);

        page.Deactivate();
        await page.ActivateAsync();
        _harness.Clock.Advance(TimeSpan.FromHours(1));
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(before, Reads().Count);

        page.SetViewCommand.Execute(LiveTvView.FullGuide);
        await LiveTvHarness.SettleAsync(page);
        Assert.True(Reads().Count > before);
        Assert.Equal("20:00 on c1", page.Guide!.Panel!.Text.Heading);
    }

    [Fact]
    public async Task ItsDetailsOverThePage_DoNotStayOverOnNow()
    {
        _harness.Fill(3);
        var page = await OpenAsync();
        page.Guide!.SetRoomy(false);
        page.Guide.ShowDetailsCommand.Execute(null);
        Assert.NotNull(page.Guide.Sheet);

        page.SetViewCommand.Execute(LiveTvView.OnNow);

        Assert.Null(page.Guide.Sheet);
    }

    [Fact]
    public async Task WhatChangedWhileThePageWasAway_IsReadOnTheWayBack_AlsoLaterPrograms()
    {
        _harness.Fill(3);
        var page = await OpenAsync();
        // Tomorrow morning: nothing there is on now.
        for (int step = 0; step < 4; step++)
        {
            page.Guide!.LaterCommand.Execute(null);
        }
        _harness.Clock.Advance(TimeSpan.FromSeconds(5));
        await LiveTvHarness.SettleAsync(page);
        int before = Reads().Count;

        page.Deactivate();
        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(before, Reads().Count);

        page.Deactivate();
        _harness.Changes.Report(new(_harness.Revision, IsSchedule: true));
        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(before + 1, Reads().Count);
        Assert.StartsWith("start=2026-10-03T", Reads()[^1]);
    }

    [Fact]
    public async Task WatchOnTheCardAtTheMouse_PutsItAway()
    {
        _harness.Fill(3);
        var page = await OpenAsync();
        var hover = page.Guide!.Hover;
        hover.Over(new GuideSelection("c2", page.Guide.Grid.RowAt(1)!.CellAt(_harness.Now)!.Key));
        _harness.Clock.Advance(GuideHoverViewModel.OpenAfter);
        hover.Over(null);
        hover.Hold();

        await hover.Card!.WatchCommand.ExecuteAsync(null);

        Assert.Null(hover.Card);
        Assert.Equal(AppRoute.Player, _harness.Library.Navigation.Navigations[^1].Route);
    }

    // Friday, 18:04, in a window with two hours of lanes and five rows.
    private async Task<LiveTvViewModel> OpenAsync()
    {
        var evening = new DateTimeOffset(2026, 10, 2, 18, 4, 5, TimeSpan.Zero);
        _harness.Clock.Advance(evening - _harness.Now);
        var page = _harness.Create();
        await page.ActivateAsync();
        Size(page);
        await LiveTvHarness.SettleAsync(page);
        return page;
    }

    private static void Size(LiveTvViewModel page) => page.Guide?.Grid.Resize(GuideGridViewModel.UsualColumn + 600, 5 * 76);

    private List<string> Reads() => [.. _harness.Asked(LiveTvHarness.Guide).Select(Uri.UnescapeDataString)];
}
