using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.LiveTv;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.LiveTv;
using Granary.Core.ViewModels.LiveTv.Guide;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv;

/// <summary>Live TV's On Now page, as the web's <c>pages/tv/LiveTV.tsx</c>.</summary>
public sealed class LiveTvViewModelTests : IDisposable
{
    private readonly LiveTvHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task AShortLineup_OpensAsCards_WithTheTimeAndTheCount()
    {
        _harness.Fill(3);

        var page = await _harness.OpenAsync();

        Assert.Equal((LibraryLoadState.Ready, OnNowLayout.Cards, false), (page.State, page.Layout, page.IsShelved));
        Assert.Equal(["Program 1", "Program 2", "Program 3"], page.List!.Cards.Select(card => card.Text.Heading));
        Assert.Equal(" · 3 channels", page.ChannelCountText);
        Assert.Equal(page.Zone.Abbreviation(_harness.Now), page.ZoneText);
        Assert.Contains(page.Zone.Time(_harness.Now), page.DayAndTime);
        Assert.True(page is { ShowsAll: true, OffersPicker: false, ShowsControls: true });
    }

    [Fact]
    public async Task ALongLineup_OpensAsShelves_EachReadAsItComesNear()
    {
        _harness.Fill(60);
        _harness.Channels[0] = new("c1", _harness.On(1, favorite: true));
        Collect(48, ("col-1", "News", ["c1", "c2"]), ("col-2", "Movies", [.. Enumerable.Range(3, 10).Select(n => $"c{n}")]), ("col-3", "Empty", []));

        var page = await _harness.OpenAsync();

        Assert.Equal(OnNowLayout.Shelves, page.Layout);
        Assert.Equal(["Favorites", "News", "Movies"], page.Shelves.Select(shelf => shelf.Name));
        Assert.Equal((true, "48"), (page.ShowsOtherShelf, page.OtherCountText));
        // Nothing is read before it is near the screen.
        Assert.Empty(_harness.Asked());

        await page.Shelves[2].ShowAsync();
        Assert.Equal("collection_id=col-2&limit=8", Assert.Single(_harness.Asked()));
        Assert.Equal((8, true, "See all 10"), (page.Shelves[2].List.Cards.Count, page.Shelves[2].HasMoreThanShown, page.Shelves[2].SeeAllText));

        await page.Shelves[2].SeeAllCommand.ExecuteAsync(null);
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(("Movies", false, 10), (page.ChosenName, page.IsShelved, page.List!.Cards.Count));
    }

    [Fact]
    public async Task TheLayoutPicked_StaysForTheNextVisit()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();

        page.SetLayoutCommand.Execute(OnNowLayout.List);
        page.ShowFavoritesCommand.Execute(null);
        await _harness.Choices.Saving;

        Assert.Equal(new LiveTvChoice(OnNowLayout.List, FavoritesOnly: true) { View = LiveTvView.OnNow }, _harness.NewChoices().Current);
        var again = await _harness.OpenAsync();
        Assert.True(again is { IsList: true, FavoritesOnly: true });
    }

    [Fact]
    public async Task ASearch_WaitsForAPauseInTyping_AndGoesOnTopOfTheFilters()
    {
        _harness.Fill(12);
        var page = await _harness.OpenAsync();

        page.Search = "Channel";
        _harness.Clock.Advance(TimeSpan.FromMilliseconds(200));
        page.Search = "Channel 1";
        _harness.Clock.Advance(LiveTvViewModel.SearchDelay);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal(["c1", "c10", "c11", "c12"], page.List!.Cards.Select(card => card.Item.Channel.Id));
        Assert.Equal(["limit=50", "q=Channel%201&limit=50"], _harness.Asked());

        page.ClearSearchCommand.Execute(null);
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(12, page.List!.Cards.Count);
    }

    [Fact]
    public async Task ASearchTheServerRefuses_SaysSo()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        _harness.Instead.Enqueue(ScriptedSilo.Problem(400, "validation_failed"));

        page.Search = "\u200b";
        _harness.Clock.Advance(LiveTvViewModel.SearchDelay);
        await LiveTvHarness.SettleAsync(page);

        Assert.True(page is { HasError: true, IsSearchRefused: true });
    }

    [Fact]
    public async Task ThePicker_ListsCollectionsThenGroups_AndNarrowsThePage()
    {
        _harness.Fill(3);
        Collect(1, ("col-1", "World News", ["c1", "c2"]));
        _harness.GroupList = TvPayloads.Groups;
        var page = await _harness.OpenAsync();
        Assert.Equal((true, "Collections and groups"), (page.OffersPicker, page.PickerTitle));

        var picker = page.NewPicker();
        Assert.Equal(["All channels", "Collections", "World News", "Groups", "News", "Sports"], picker.Entries.Select(entry => entry.Name));
        Assert.False(picker.Choose(picker.Entries[1]));

        picker.Typed = "sport";
        Assert.Equal(["All channels", "Sports"], picker.Entries.Select(entry => entry.Name));
        picker.Typed = "zzz";
        // Enter must not pick every channel for a name nothing has.
        Assert.Equal((true, null), (picker.HasNoMatch, picker.First));

        picker.Typed = "news";
        Assert.Equal("World News", picker.First!.Name);
        Assert.True(picker.Choose(picker.First));
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(("World News", "col-1", null), (page.ChosenName, page.CollectionId, page.Group));
        Assert.Equal(["c1", "c2"], page.List!.Cards.Select(card => card.Item.Channel.Id));

        page.NewPicker().Choose(page.NewPicker().Entries.Single(entry => entry.Group == "Sports"));
        Assert.Equal((null, "Sports", "Stop showing only Sports"), (page.CollectionId, page.Group, page.RemoveLabel));
        page.RemoveChosenCommand.Execute(null);
        Assert.True(page.ShowsAll);
    }

    [Fact]
    public async Task ACollectionThatIsGone_NarrowsNothingAnyMore()
    {
        _harness.Fill(3);
        _harness.Choices.Remember(choice => choice with { CollectionId = "gone" });

        var page = await _harness.OpenAsync();

        Assert.True(page.ShowsAll);
        Assert.Null(_harness.Choices.Current.CollectionId);
        Assert.Equal(3, page.List!.Cards.Count);
    }

    [Fact]
    public async Task AStar_TurnsAtOnceOnEveryCard_AndTheCountFollows()
    {
        _harness.Fill(60);
        Collect(58, ("col-1", "News", ["c1", "c2"]), ("col-2", "Again", ["c1"]));
        var page = await _harness.OpenAsync();
        await page.Shelves[0].ShowAsync();
        await page.Shelves[1].ShowAsync();
        var sent = new TaskCompletionSource();
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/favorites/c1", async () =>
        {
            await sent.Task;
            _harness.Channels[0] = new("c1", _harness.On(1, favorite: true));
            _harness.Revision = "next";
            return await ScriptedSilo.NoContent()();
        });

        var saving = page.Shelves[0].List.Cards[0].ToggleFavoriteCommand.ExecuteAsync(null);
        Assert.True(page.Shelves[0].List.Cards[0].IsFavorite && page.Shelves[1].List.Cards[0].IsFavorite);
        sent.SetResult();
        await saving;
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal((1, "Favorites"), (page.FavoriteCount, page.Shelves[0].Name));
        Assert.False(page.HasNotice);
    }

    [Fact]
    public async Task AnAnswerAskedForBeforeAStarWasSaved_LeavesTheStarBe()
    {
        _harness.Fill(3);
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/favorites/c2", ScriptedSilo.NoContent());
        var page = await _harness.OpenAsync();
        string before = TvPayloads.OnNowPage(_harness.Channels.Select(entry => entry.Json), _harness.Now, 0, 3, _harness.Revision);
        var late = new TaskCompletionSource();
        _harness.Instead.Enqueue(async () =>
        {
            await late.Task;
            return await ScriptedSilo.Json(HttpStatusCode.OK, before)();
        });
        _harness.Changes.Report(new(null, IsSchedule: true));
        _harness.Clock.Advance(OnNowList.MinGap);

        var saving = page.List!.Cards[1].ToggleFavoriteCommand.ExecuteAsync(null);
        await saving;
        late.SetResult();
        await LiveTvHarness.SettleAsync(page);

        Assert.Empty(_harness.Instead);
        Assert.Equal([false, true, false], page.List.Cards.Select(card => card.IsFavorite));
    }

    [Fact]
    public async Task AStarTheServerRefuses_TurnsBack_AndSaysSo()
    {
        _harness.Fill(3);
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/favorites/c2", ScriptedSilo.NetworkError());
        var page = await _harness.OpenAsync();

        await page.List!.Cards[1].ToggleFavoriteCommand.ExecuteAsync(null);

        Assert.False(page.List.Cards[1].IsFavorite);
        Assert.True(page is { HasNotice: true, NoticeFailed: true, CanUndo: false });
        page.DismissNoticeCommand.Execute(null);
        Assert.False(page.HasNotice);
    }

    [Fact]
    public async Task HidingACollection_ShowsEveryChannel_AndCanBeUndone()
    {
        _harness.Fill(3);
        Collect(1, ("col-1", "News", ["c1", "c2"]));
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/hidden-collections/col-1", ScriptedSilo.NoContent())
            .On(HttpMethod.Delete, "api/v2/tv/hidden-collections/col-1", ScriptedSilo.NoContent());
        var page = await _harness.OpenAsync();
        Assert.False(page.HideCollectionCommand.CanExecute(null));
        page.NewPicker().Choose(page.NewPicker().Entries.Single(entry => entry.CollectionId == "col-1"));
        Assert.True(page.HideCollectionCommand.CanExecute(null));

        _harness.CollectionList = TvPayloads.Collections(3);
        await page.HideCollectionCommand.ExecuteAsync(null);

        Assert.True(page is { ShowsAll: true, CanUndo: true, NoticeFailed: false, OffersPicker: false });
        Assert.Equal("News is hidden from your guide.", page.Notice);

        await page.UndoCommand.ExecuteAsync(null);
        Assert.False(page.HasNotice);
        Assert.Single(_harness.Library.Silo.SentTo(HttpMethod.Delete, "api/v2/tv/hidden-collections/col-1"));
    }

    [Fact]
    public async Task ACollectionThatCannotBeHidden_StaysTheFilter()
    {
        _harness.Fill(3);
        Collect(1, ("col-1", "News", ["c1", "c2"]));
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/hidden-collections/col-1", ScriptedSilo.Problem(500, "internal_error"));
        var page = await _harness.OpenAsync();
        page.NewPicker().Choose(page.NewPicker().Entries.Single(entry => entry.CollectionId == "col-1"));

        await page.HideCollectionCommand.ExecuteAsync(null);

        Assert.True(page is { CollectionId: "col-1", NoticeFailed: true });
    }

    [Fact]
    public async Task TheCollectionsDialog_ShowsHiddenOnes_AndTurnsASwitchBackThatFails()
    {
        _harness.Fill(3);
        Collect(1, ("col-1", "News", ["c1", "c2"]));
        var page = await _harness.OpenAsync();
        _harness.CollectionList = TvPayloads.Collections(1, ("col-1", "News", 2, false), ("col-2", "Kids", 1, true));
        var dialog = page.NewCollections();

        await dialog.LoadCommand.ExecuteAsync(null);
        Assert.Equal([("News", "2 channels", true), ("Kids", "Hidden", false)], dialog.Rows.Select(row => (row.Name, row.Detail, row.IsShown)));
        Assert.Equal("?include_hidden=true", _harness.Library.Silo.SentTo(HttpMethod.Get, LiveTvHarness.Collections)[^1].Uri.Query);

        _harness.Library.Silo.On(HttpMethod.Delete, "api/v2/tv/hidden-collections/col-2", ScriptedSilo.NetworkError());
        dialog.Rows[1].IsShown = true;
        await dialog.Rows[1].Setting;
        Assert.True(dialog is { HasError: true } && !dialog.Rows[1].IsShown && dialog.Rows[1].CanChange);
    }

    [Fact]
    public async Task ACollectionHiddenForOneProfile_StaysTheNextOnesFilter()
    {
        _harness.Fill(3);
        Collect(1, ("col-1", "News", ["c1", "c2"]));
        var saved = new TaskCompletionSource();
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/hidden-collections/col-1", async () =>
        {
            await saved.Task;
            return await ScriptedSilo.NoContent()();
        });
        var page = await _harness.OpenAsync();
        _harness.CollectionList = TvPayloads.Collections(1, ("col-1", "News", 2, false));
        var dialog = page.NewCollections();
        await dialog.LoadCommand.ExecuteAsync(null);
        dialog.Rows[0].IsShown = false;
        page.Deactivate();

        _harness.SwitchProfile("8");
        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);
        page.NewPicker().Choose(page.NewPicker().Entries.Single(entry => entry.CollectionId == "col-1"));
        saved.SetResult();
        await dialog.Rows[0].Setting;

        Assert.Equal("col-1", page.CollectionId);
    }

    [Fact]
    public async Task ACollectionsDialogClosedWhileItReads_JustStops()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        _harness.Library.Silo.OnUrl(HttpMethod.Get, LiveTvHarness.Collections, async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage();
        });
        var dialog = page.NewCollections();

        var loading = dialog.LoadCommand.ExecuteAsync(null);
        dialog.LoadCommand.Cancel();
        await loading;

        Assert.True(dialog is { IsLoading: true, HasMessage: false });
    }

    [Fact]
    public async Task AServerWhoseTvIsOff_SaysSo_AndThePageComesBackWithIt()
    {
        _harness.Fill(3);
        _harness.Library.Answer(LiveTvHarness.Capabilities, TvPayloads.Off, TvPayloads.Available);

        var page = await _harness.OpenAsync();
        Assert.True(page is { IsUnavailable: true, ShowsControls: false });

        _harness.Changes.Report(new(null, IsSchedule: true));
        await _harness.Feature.Rereading;
        await page.Loading;
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal((LibraryLoadState.Ready, 3), (page.State, page.List!.Cards.Count));
    }

    [Fact]
    public async Task TvSwitchedOffWhileThePageIsOpen_IsNoticedByTheNextRead()
    {
        _harness.Fill(3);
        _harness.Library.Answer(LiveTvHarness.Capabilities, TvPayloads.Available, TvPayloads.Off);
        var page = await _harness.OpenAsync();
        _harness.Instead.Enqueue(ScriptedSilo.Problem(409, "capability_disabled"));

        _harness.Clock.Advance(TimeSpan.FromMinutes(50) + OnNowList.Slack);
        await LiveTvHarness.SettleAsync(page);
        await _harness.Feature.RefreshAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(page.IsUnavailable);
        Assert.Null(page.List);
    }

    [Fact]
    public async Task AChangeWhileThePageFirstReads_IsNotCoveredByTheAnswersFromBeforeIt()
    {
        _harness.Fill(3);
        var before = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Gate = before;
        // What is asked before the change is answered long after it, as it was; what is asked since, at once.
        _harness.Library.Silo.OnUrl(HttpMethod.Get, LiveTvHarness.ChannelsPath, (_, _) => AnswerAsync(revision => TvPayloads.Count(revision == "next" ? 4 : 3, revision)));
        _harness.Library.Silo.OnUrl(HttpMethod.Get, LiveTvHarness.Collections, (_, _) =>
        {
            var answer = AnswerAsync(revision => _harness.CollectionList.Replace(TvPayloads.Revision, revision));
            asked.TrySetResult();
            return answer;
        });
        var page = _harness.Create();
        var opening = page.ActivateAsync();
        await asked.Task;

        _harness.Revision = "next";
        _harness.Changes.Report(new("next", IsSchedule: false));
        await page.Reloading;
        int? shown = page.ChannelCount;
        before.SetResult();
        await opening;
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal(4, shown);
        Assert.Equal(4, page.ChannelCount);

        async Task<HttpResponseMessage> AnswerAsync(Func<string, string> answer)
        {
            string revision = _harness.Revision;
            if (revision != "next")
            {
                await before.Task;
            }
            return await ScriptedSilo.Json(HttpStatusCode.OK, answer(revision))();
        }
    }

    [Fact]
    public async Task AServerThatNamesTwoLineupsAtOnce_IsNotAskedInATightLoop()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        _harness.Library.Answer(LiveTvHarness.Groups, TvPayloads.NoGroups.Replace(TvPayloads.Revision, "other"));
        int before = _harness.Library.Count(LiveTvHarness.Collections);
        _harness.Revision = "next";

        _harness.Changes.Report(new("next", IsSchedule: false));
        _harness.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.InRange(_harness.Library.Count(LiveTvHarness.Collections) - before, 1, 6);
        Assert.Equal(3, page.List!.Cards.Count);
    }

    [Fact]
    public async Task AFirstReadThatFails_CanBeTriedAgain()
    {
        _harness.Fill(3);
        _harness.Instead.Enqueue(ScriptedSilo.NetworkError());
        var page = await _harness.OpenAsync();
        Assert.True(page.HasError);
        Assert.NotEqual("", page.Message);

        await page.RetryCommand.ExecuteAsync(null);
        Assert.Equal((LibraryLoadState.Ready, 3), (page.State, page.List!.Cards.Count));
    }

    [Fact]
    public async Task APageOffScreen_ReadsNothing_AndCatchesUpWhenItIsBack()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        page.Deactivate();
        int sent = _harness.Library.Silo.Sent.Count;

        _harness.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(sent, _harness.Library.Silo.Sent.Count);

        var cards = page.List!.Cards.ToList();
        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);
        Assert.Equal(2, _harness.Asked().Count);
        Assert.Equal(cards, page.List.Cards);
    }

    [Theory]
    [InlineData(LiveTvView.OnNow)]
    [InlineData(LiveTvView.FullGuide)]
    public async Task ARowOfHome_OpensOnAPageVisitedBefore_WithoutWaitingForTheCounts(LiveTvView left)
    {
        _harness.Fill(3);
        _harness.Channels[1] = new("c2", _harness.On(2, favorite: true));
        var page = await _harness.OpenAsync();
        page.SetViewCommand.Execute(left);
        page.Guide?.Grid.Resize(GuideGridViewModel.UsualColumn + 600, 5 * 76);
        await LiveTvHarness.SettleAsync(page);
        page.Deactivate();
        var counts = new TaskCompletionSource<HttpResponseMessage>();
        _harness.Library.Silo.OnUrl(HttpMethod.Get, LiveTvHarness.Collections, (_, _) => counts.Task);

        page.OpenOnNow(new LiveTvOnNowRouteParameter(FavoritesOnly: true, CollectionId: null, Group: null));
        var opening = page.ActivateAsync();
        await page.List!.Reading;

        Assert.Equal((LiveTvView.OnNow, true, LibraryLoadState.Ready), (page.View, page.FavoritesOnly, page.State));
        Assert.Equal(["c2"], page.List.Cards.Select(card => card.Channel.Id));
        counts.SetResult(await ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.Collections(0))());
        await opening;
        Assert.Equal(["c2"], page.List.Cards.Select(card => card.Channel.Id));
    }

    [Fact]
    public async Task AChangeWhileThePageWasAway_IsReadOnTheWayBack_AndOnlyThen()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        _harness.Clock.Advance(OnNowList.StaleGap);

        page.Deactivate();
        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);
        Assert.Single(_harness.Asked());

        page.Deactivate();
        _harness.Channels[0] = new("c1", _harness.On(1, favorite: true));
        _harness.Changes.Report(new(_harness.Revision, IsSchedule: true));
        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal(2, _harness.Asked().Count);
        Assert.True(page.List!.Cards[0].IsFavorite);
    }

    [Fact]
    public async Task TvSwitchedOffWhileThePageIsAway_IsSaidWhenItIsBack()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        page.Deactivate();
        _harness.Library.Answer(LiveTvHarness.Capabilities, ScriptedSilo.Problem(404, "not_found"));
        _harness.Changes.Report(new("x", IsSchedule: true));
        await _harness.Feature.Rereading;

        await page.ActivateAsync();

        Assert.Equal(LibraryLoadState.Unavailable, page.State);
        Assert.Single(_harness.Asked());
    }

    [Fact]
    public async Task TheServersClock_SaysWhatIsOn()
    {
        // This PC is two hours behind the server.
        var server = _harness.Now.AddHours(2);
        _harness.Channels.Add(new("c1", TvPayloads.Item(TvPayloads.Channel("c1"), TvPayloads.Program("p1", "Late", server.AddMinutes(-30), server.AddMinutes(30)))));
        _harness.Instead.Enqueue(ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.OnNowPage(_harness.Channels.Select(entry => entry.Json), server)));

        var page = await _harness.OpenAsync();

        Assert.Equal(("30m left", 50), (page.List!.Cards[0].Text.TimeLeft, page.List.Cards[0].Text.Percent));
    }

    [Fact]
    public async Task TheTimesOnThePage_MoveOnByThemselves()
    {
        _harness.Fill(1);
        var page = await _harness.OpenAsync();
        Assert.Equal("50m left", page.List!.Cards[0].Text.TimeLeft);

        _harness.Clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal("48m left", page.List.Cards[0].Text.TimeLeft);
        Assert.Contains(page.Zone.Time(_harness.Now), page.DayAndTime);
    }

    [Fact]
    public async Task AnotherProfile_StartsFromHowItLeftThePage()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        page.ShowFavoritesCommand.Execute(null);
        page.Deactivate();

        _harness.SwitchProfile("8");
        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);

        Assert.True(page is { ShowsAll: true, State: LibraryLoadState.Ready });
    }

    [Fact]
    public async Task AStarOneProfileIsStillSaving_DoesNotKeepAnotherFromTurningItsOwn()
    {
        _harness.Fill(3);
        var answers = new Queue<TaskCompletionSource<HttpResponseMessage>>([new(), new()]);
        var (first, second) = (answers.First(), answers.Last());
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/favorites/c1", () => answers.Dequeue().Task);
        var page = await _harness.OpenAsync();
        var saving = page.List!.Cards[0].ToggleFavoriteCommand.ExecuteAsync(null);
        page.Deactivate();

        _harness.SwitchProfile("8");
        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);
        var other = page.List!.Cards[0].ToggleFavoriteCommand.ExecuteAsync(null);
        first.SetResult(await ScriptedSilo.NoContent()());
        await saving;

        // The first one's answer ends its own saving only.
        Assert.Empty(answers);
        Assert.True(((IOnNowHost)page).IsSavingFavorite("c1") && page.List.Cards[0].IsFavorite);
        second.SetResult(await ScriptedSilo.NoContent()());
        await other;
        Assert.False(((IOnNowHost)page).IsSavingFavorite("c1"));
    }

    [Fact]
    public async Task ASearchNotYetMade_StaysWithTheProfileThatTypedIt()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        page.Search = "Channel 2";
        page.Deactivate();

        _harness.SwitchProfile("8");
        await page.ActivateAsync();
        _harness.Clock.Advance(LiveTvViewModel.SearchDelay);
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal(("", 3), (page.Search, page.List!.Cards.Count));
    }

    [Fact]
    public async Task WhatOneProfileHid_AnotherCannotUndo()
    {
        _harness.Fill(3);
        Collect(1, ("col-1", "News", ["c1", "c2"]));
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/hidden-collections/col-1", ScriptedSilo.NoContent());
        var page = await _harness.OpenAsync();
        page.NewPicker().Choose(page.NewPicker().Entries.Single(entry => entry.CollectionId == "col-1"));
        await page.HideCollectionCommand.ExecuteAsync(null);
        Assert.True(page.CanUndo);
        page.Deactivate();

        _harness.SwitchProfile("8");
        await page.ActivateAsync();
        await page.UndoCommand.ExecuteAsync(null);

        Assert.True(page is { CanUndo: false, HasNotice: false });
        Assert.Empty(_harness.Library.Silo.SentTo(HttpMethod.Delete, "api/v2/tv/hidden-collections/col-1"));
    }

    [Fact]
    public async Task ACollectionThatCannotBeHidden_DoesNotUndoALaterChoice()
    {
        _harness.Fill(3);
        Collect(1, ("col-1", "News", ["c1", "c2"]));
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        _harness.Library.Silo.On(HttpMethod.Put, "api/v2/tv/hidden-collections/col-1", () => answer.Task);
        var page = await _harness.OpenAsync();
        page.NewPicker().Choose(page.NewPicker().Entries.Single(entry => entry.CollectionId == "col-1"));

        var hiding = page.HideCollectionCommand.ExecuteAsync(null);
        page.ShowFavoritesCommand.Execute(null);
        page.ShowAllCommand.Execute(null);
        answer.SetResult(await ScriptedSilo.Problem(500, "internal_error")());
        await hiding;

        Assert.True(page is { ShowsAll: true, NoticeFailed: true });
    }

    [Fact]
    public async Task APageLeftWhileItOpens_ListsNothingUntilItIsBack()
    {
        _harness.Fill(3);
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        _harness.Library.Silo.On(HttpMethod.Get, LiveTvHarness.Capabilities, () => answer.Task);
        var page = _harness.Create();
        var opening = page.ActivateAsync();
        page.Deactivate();
        answer.SetResult(await ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.Available)());
        await opening;
        Assert.Empty(_harness.Asked());

        await page.ActivateAsync();
        await LiveTvHarness.SettleAsync(page);

        Assert.Equal(3, page.List!.Cards.Count);
    }

    [Fact]
    public async Task CountsThatComeLate_DoNotReplaceNewerOnes()
    {
        _harness.Fill(3);
        var page = await _harness.OpenAsync();
        var late = new TaskCompletionSource<HttpResponseMessage>();
        int asked = 0;
        var newer = ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.Collections(1, ("col-1", "News", 2, false)));
        _harness.Library.Silo.OnUrl(HttpMethod.Get, LiveTvHarness.Collections, (_, _) => asked++ == 0 ? late.Task : newer());
        page.Deactivate();
        var older = page.ActivateAsync();
        page.Deactivate();
        await page.ActivateAsync();
        Assert.True(page.OffersPicker);

        late.SetResult(await ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.Collections(3))());
        await older;

        Assert.True(page.OffersPicker);
    }

    private void Collect(int uncollected, params (string Id, string Name, string[] Channels)[] collections)
    {
        foreach (var (id, _, channels) in collections)
        {
            _harness.Members[id] = channels;
        }
        _harness.CollectionList = TvPayloads.Collections(uncollected, [.. collections.Select(c => (c.Id, c.Name, c.Channels.Length, false))]);
    }
}
