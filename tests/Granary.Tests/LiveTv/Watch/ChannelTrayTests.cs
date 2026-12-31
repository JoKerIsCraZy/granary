using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>The player's channel list, as the web's <c>ChannelTray.test.tsx</c> has it: what it opens on, reads, finds and picks.</summary>
public sealed class ChannelTrayTests : IDisposable
{
    private readonly LiveTvHarness _tv = new();
    private readonly List<ChannelTrayViewModel> _open = [];
    private readonly List<string?> _picked = [];
    private readonly List<LiveTvGuideRouteParameter> _guides = [];
    private readonly List<ChannelListMove> _moves = [];

    public void Dispose()
    {
        _open.ForEach(tray => tray.Dispose());
        _tv.Dispose();
    }

    [Fact]
    public async Task TheList_OpensAroundTheChannelThatPlays()
    {
        _tv.Fill(300);

        var tray = await OpenAsync("c200");

        Assert.Equal(60, tray.List.Rows.Count);
        Assert.Equal((169, 300), (tray.List.First, tray.List.Total));
        Assert.Equal("c200", tray.List.Active!.Id);
        Assert.True(tray.List.Active is { IsCurrent: true, IsActive: true, Place: 199 });
        Assert.Equal("around=c200&limit=60", Assert.Single(_tv.Asked()));
        Assert.False(tray.HasMessage);
    }

    [Fact]
    public async Task ARow_SaysTheChannelAndWhatIsOnIt()
    {
        _tv.Fill(2);
        _tv.Channels[1] = new("c2", TvPayloads.Item(TvPayloads.Channel("c2", "Channel 2", "2", favorite: true)));

        var tray = await OpenAsync("c1");

        var row = tray.List.Rows[0];
        Assert.Equal("Program 1", row.Text.Heading);
        Assert.Equal("50m left", row.Text.TimeLeft);
        Assert.Equal(0.17, row.Text.Position);
        Assert.Equal("1 Channel 1 · Program 1 · 50m left", row.Label);
        var other = tray.List.Rows[1];
        Assert.True(other is { IsFavorite: true, IsCurrent: false, Text: { HasProgram: false, IsQuiet: true, Heading: "Nothing scheduled", TimeLeft: "" } });
    }

    [Fact]
    public async Task AChannelNobodyCanPlay_SaysSoInPlaceOfTheTimeLeft()
    {
        _tv.Channels.Add(new("c1", TvPayloads.Item(TvPayloads.Channel("c1", "One", "1", more: ", \"unplayable\": \"unsupported\""),
            TvPayloads.Program("p", "News", _tv.Now, _tv.Now.AddMinutes(30)))));

        var row = (await OpenAsync("c1")).List.Rows[0];

        Assert.Equal("", row.Text.TimeLeft);
        Assert.Equal("1 One · News · Can’t be played", row.Label);
    }

    [Fact]
    public async Task ComingNearAnEnd_ReadsAPageMore_AndEveryRowKeepsItsPlace()
    {
        _tv.Fill(300);
        var tray = await OpenAsync("c150");
        var middle = tray.List.Rows[30];

        tray.List.SetShown(120, 130);
        await tray.List.Reading;
        Assert.Equal((59, 120), (tray.List.First, tray.List.Rows.Count));
        tray.List.SetShown(165, 175);
        await tray.List.Reading;

        Assert.Equal((59, 180), (tray.List.First, tray.List.Rows.Count));
        Assert.Equal(Enumerable.Range(60, 180).Select(number => $"c{number}"), tray.List.Rows.Select(row => row.Id));
        Assert.Equal(Enumerable.Range(59, 180), tray.List.Rows.Select(row => row.Place));
        Assert.Same(middle, tray.List.Rows[149 - 59]);
        Assert.Equal(["around=c150&limit=60", "offset=59&limit=60", "offset=179&limit=60"], _tv.Asked());
    }

    [Fact]
    public async Task ALongScroll_LetsGoOfTheRowsFurthestBehind()
    {
        _tv.Fill(1000);
        var tray = await OpenAsync("c1");

        for (int page = 1; page < 12; page++)
        {
            tray.List.SetShown((page * 60) - 10, page * 60 - 1);
            await tray.List.Reading;
        }

        Assert.Equal(ChannelListWindow.MostRows, tray.List.Rows.Count);
        Assert.Equal((240, 1000), (tray.List.First, tray.List.Total));
        Assert.Equal("c241", tray.List.Rows[0].Id);
        // The row the keys were on is among those let go of: they come back to one that was on screen.
        Assert.InRange(tray.List.Active!.Place, 240, 719);
        Assert.True(tray.List.Active.IsActive);
    }

    [Fact]
    public async Task ThePlaceTheScrollBarIsPulledTo_IsReadThere()
    {
        _tv.Fill(1000);
        var tray = await OpenAsync("c1");

        tray.List.SetShown(700, 710);
        await tray.List.Reading;

        Assert.Equal((675, 60), (tray.List.First, tray.List.Rows.Count));
        Assert.Equal("offset=675&limit=60", _tv.Asked()[^1]);
    }

    [Fact]
    public async Task HomeAndEnd_GoToTheEndsOfTheWholeList()
    {
        _tv.Fill(300);
        var tray = await OpenAsync("c150");

        tray.GoToEnd(isLast: true);
        await tray.List.Reading;
        Assert.Equal("c300", tray.List.Active!.Id);
        Assert.Equal(new ChannelListMove(299, ChannelListAlign.Center, TakesFocus: false), _moves[^1]);
        tray.GoToEnd(isLast: false);
        await tray.List.Reading;

        Assert.Equal("c1", tray.List.Active!.Id);
        // Both ends are held already: only the focus moves.
        int asked = _tv.Asked().Count;
        tray.GoToEnd(isLast: false);
        Assert.Equal(asked, _tv.Asked().Count);
        Assert.Equal(new ChannelListMove(0, ChannelListAlign.Nearest, TakesFocus: true), _moves[^1]);
    }

    [Fact]
    public async Task Moving_StopsAtTheEndsOfTheRowsHeld()
    {
        _tv.Fill(3);
        var tray = await OpenAsync("c2");

        tray.Move(1);
        tray.Move(1);
        Assert.Equal("c3", tray.List.Active!.Id);
        tray.Move(-10);

        Assert.Equal("c1", tray.List.Active!.Id);
        Assert.Single(tray.List.Rows, row => row.IsActive);
    }

    [Fact]
    public async Task ATypedNumber_GoesThereInTheWholeLineup_AfterAPause()
    {
        _tv.Fill(300);
        _tv.CollectionList = TvPayloads.Collections(0, ("news", "News", 2, false));
        _tv.Members["news"] = ["c1", "c2"];
        var tray = await OpenAsync("c1");
        tray.Choose(tray.Groups[2]);
        await tray.List.Reading;

        Assert.True(tray.Type('2'));
        Assert.True(tray.Type('0'));
        Assert.True(tray.Type('5'));
        Assert.Equal("205", tray.TypedNumber);
        Assert.DoesNotContain(_tv.Asked(), query => query.Contains("from_number"));
        _tv.Clock.Advance(ChannelTrayViewModel.TypingPause);
        await tray.List.Reading;

        Assert.Contains("from_number=205&limit=60", _tv.Asked());
        Assert.Equal("c205", tray.List.Active!.Id);
        Assert.Equal(ChannelGroupKind.All, tray.Group.Kind);
        Assert.Contains(new ChannelListMove(204, ChannelListAlign.Start, TakesFocus: false), _moves);
        _tv.Clock.Advance(ChannelTrayViewModel.NumberEntry);
        Assert.False(tray.HasTypedNumber);
    }

    [Fact]
    public async Task ANumberTypedOverASearch_TakesItsPlace_AndIsLetGoOfAfterAPause()
    {
        _tv.Fill(30);
        var tray = await OpenAsync("c1");
        tray.Search = "Channel";
        _tv.Clock.Advance(ChannelTrayViewModel.TypingPause);
        await tray.List.Reading;

        tray.Type('2');
        _tv.Clock.Advance(ChannelTrayViewModel.TypingPause);
        await tray.List.Reading;
        Assert.Equal(("", "2"), (tray.Search, tray.TypedNumber));
        _tv.Clock.Advance(ChannelTrayViewModel.NumberEntry);

        Assert.False(tray.HasTypedNumber);
    }

    [Fact]
    public async Task AHalfTypedNumber_WaitsForTheRest_AndCanBeTakenBack()
    {
        _tv.Fill(3);
        var tray = await OpenAsync("c1");

        tray.Type('1');
        tray.Type('.');
        _tv.Clock.Advance(ChannelTrayViewModel.TypingPause);
        Assert.Single(_tv.Asked());
        Assert.True(tray.TakeBack());
        Assert.Equal("1", tray.TypedNumber);
        Assert.True(tray.TakeBack());

        Assert.False(tray.TakeBack());
    }

    [Fact]
    public async Task ALetter_StartsASearchWithTheDigitsBeforeIt()
    {
        _tv.Fill(3);
        var tray = await OpenAsync("c1");
        int started = 0;
        tray.SearchStarted += (_, _) => started++;

        tray.Type('3');
        Assert.True(tray.Type('s'));

        Assert.Equal("3s", tray.Search);
        Assert.False(tray.HasTypedNumber);
        Assert.Equal(1, started);
        Assert.False(tray.Type(' '));

        tray.Search = new string('a', LiveTvApi.MaxSearch);
        tray.Type('b');
        Assert.Equal(LiveTvApi.MaxSearch, tray.Search.Length);
    }

    [Fact]
    public async Task AGroupPickedWithOnlySpacesInTheBox_IsShown()
    {
        _tv.Fill(3);
        var tray = await OpenAsync("c1");
        tray.Search = " ";

        tray.Choose(tray.Groups[1]);
        await tray.List.Reading;

        Assert.Equal("favorites_only=true&limit=60", _tv.Asked()[^1]);
    }

    [Fact]
    public async Task ASearch_LooksInEveryChannel_AndEnterPicksItsBestMatchOnceItAnswered()
    {
        _tv.Fill(30);
        var tray = await OpenAsync("c1");
        tray.Choose(tray.Groups[1]);
        await tray.List.Reading;

        tray.Search = "Channel 2";
        Assert.DoesNotContain(tray.Groups, group => group.IsChosen);
        tray.PickFirst();
        Assert.Empty(_picked);
        _tv.Clock.Advance(ChannelTrayViewModel.TypingPause);
        await tray.List.Reading;

        Assert.Equal("q=Channel%202&limit=60", _tv.Asked()[^1]);
        Assert.Equal(11, tray.List.Total);
        tray.PickFirst();
        Assert.Equal(["c2"], _picked);
    }

    [Fact]
    public async Task ClearingTheSearch_ShowsTheChosenGroupAgain()
    {
        _tv.Fill(3);
        var tray = await OpenAsync("c2");
        tray.Search = "nothing like it";
        _tv.Clock.Advance(ChannelTrayViewModel.TypingPause);
        await tray.List.Reading;
        Assert.Equal("No channels match your search", tray.Message);
        Assert.True(tray is { OffersClearSearch: true, OffersRetry: false });

        tray.ClearSearchCommand.Execute(null);
        _tv.Clock.Advance(ChannelTrayViewModel.TypingPause);
        await tray.List.Reading;

        Assert.Equal("around=c2&limit=60", _tv.Asked()[^1]);
        Assert.False(tray.HasMessage);
        Assert.True(tray.Groups[0].IsChosen);
    }

    [Fact]
    public async Task ALaterProgramASearchFound_SaysWhenItBegins_AndIsShownInTheGuide()
    {
        var start = _tv.Now.AddHours(3);
        _tv.Channels.Add(new("c1", TvPayloads.Item(TvPayloads.Channel("c1", "One", "1",
            more: $$""", "matched": {"by": "upcoming", "program_id": "x", "program_title": "Match", "program_start_at": "{{start.UtcDateTime:O}}"}"""),
            TvPayloads.Program("p", "News", _tv.Now, _tv.Now.AddMinutes(30)))));
        await _tv.TimeZone.RefreshAsync(TestContext.Current.CancellationToken);
        var tray = await OpenAsync("c1");

        var row = tray.List.Rows[0];

        Assert.True(row.Text is { IsLater: true, LaterTitle: "Match", IsQuiet: false });
        Assert.Equal(TvText.UpcomingTime(start, _tv.Now, _tv.TimeZone.Zone), row.Text.LaterTime);

        // It is in the guide: the channel shows something else now.
        row.PickCommand.Execute(null);
        Assert.Empty(_picked);
        var guide = Assert.Single(_guides);
        Assert.Equal(("c1", start), (guide.ChannelId, guide.At));
    }

    [Fact]
    public async Task ASearchWithTitlesStillBeingRead_SaysSo_AndLooksAgainSoon()
    {
        _tv.Fill(3);
        var tray = await OpenAsync("c1");
        _tv.More = ", \"search_partial\": true";
        tray.Search = "Late Show";
        _tv.Clock.Advance(ChannelTrayViewModel.TypingPause);
        await tray.List.Reading;
        Assert.True(tray is { IsCheckingPrograms: true, HasMessage: false });

        _tv.More = "";
        _tv.Channels[0] = new("c1", TvPayloads.Item(TvPayloads.Channel("c1", "Late Show", "1")));
        _tv.Clock.Advance(OnNowList.PartialSearchRefresh);
        await tray.List.Reading;

        Assert.False(tray.IsCheckingPrograms);
        Assert.Equal("c1", Assert.Single(tray.List.Rows).Id);
    }

    [Fact]
    public async Task WordsTheServerRefuses_AreNotAskedAgain()
    {
        _tv.Fill(3);
        var tray = await OpenAsync("c1");
        _tv.Instead.Enqueue(ScriptedSilo.Problem(422, "validation_failed"));

        tray.Search = "x";
        _tv.Clock.Advance(ChannelTrayViewModel.TypingPause);
        await tray.List.Reading;

        Assert.Equal("Silo can’t search for that", tray.Message);
        Assert.True(tray is { OffersClearSearch: true, OffersRetry: false });
    }

    [Fact]
    public async Task AListThatCouldNotBeRead_IsReadAgainWhenTheViewerSaysSo()
    {
        _tv.Fill(3);
        _tv.Instead.Enqueue(ScriptedSilo.Problem(500, "internal_error"));
        var tray = await OpenAsync("c2");
        Assert.Equal("Couldn’t load what’s on.", tray.Message);
        Assert.True(tray.OffersRetry);

        tray.RetryCommand.Execute(null);
        await tray.List.Reading;

        Assert.False(tray.HasMessage);
        Assert.Equal("c2", tray.List.Active!.Id);
        Assert.True(_moves[^1].TakesFocus);
    }

    [Fact]
    public async Task APageThatCouldNotBeRead_KeepsTheRows_AndWaitsForTheViewer()
    {
        _tv.Fill(300);
        var tray = await OpenAsync("c150");
        _tv.Instead.Enqueue(ScriptedSilo.Problem(500, "internal_error"));

        tray.List.SetShown(165, 175);
        await tray.List.Reading;
        Assert.True(tray.List is { HasNextFailed: true, HasPreviousFailed: false, Rows.Count: 60 });
        tray.List.SetShown(166, 176);
        Assert.Equal(2, _tv.Asked().Count);
        tray.List.RetryPage(isNext: true);
        await tray.List.Reading;

        Assert.False(tray.List.HasNextFailed);
        Assert.Equal(120, tray.List.Rows.Count);
    }

    [Fact]
    public async Task APageOfAnotherLineup_IsNotAskedForAgain_BeforeTheRowsHeldAre()
    {
        _tv.Fill(300);
        var tray = await OpenAsync("c150");
        _tv.Revision = "another";

        tray.List.SetShown(165, 175);
        await tray.List.Reading;
        Assert.Equal((2, 60), (_tv.Asked().Count, tray.List.Rows.Count));

        _tv.Clock.Advance(OnNowList.StaleGap);
        await tray.List.Reading;
        Assert.Equal("around=c171&limit=60", _tv.Asked()[2]);
    }

    [Fact]
    public async Task AViewerWhoWentElsewhereMeanwhile_KeepsTheFocusThere()
    {
        _tv.Fill(300);
        _tv.Instead.Enqueue(ScriptedSilo.Problem(500, "internal_error"));
        var tray = await OpenAsync("c150");

        tray.List.LeaveFocus();
        tray.RetryCommand.Execute(null);
        await tray.List.Reading;

        Assert.False(_moves[^1].TakesFocus);
    }

    [Fact]
    public async Task AfterAPageThatCouldNotBeRead_TheRowsHeldAreStillKeptTrue()
    {
        _tv.Fill(300);
        var tray = await OpenAsync("c150");
        _tv.Instead.Enqueue(ScriptedSilo.Problem(500, "internal_error"));
        tray.List.SetShown(165, 175);
        await tray.List.Reading;
        Assert.Equal(2, _tv.Asked().Count);

        // Their programs end within the hour.
        _tv.Clock.Advance(TimeSpan.FromHours(1));
        await tray.List.Reading;

        Assert.True(_tv.Asked().Count > 2);
    }

    [Fact]
    public async Task WhenAProgramOnScreenEnds_TheRowsAroundAreReadAgainWhereTheyStand()
    {
        _tv.Fill(300);
        var tray = await OpenAsync("c150");
        tray.List.SetShown(144, 154);
        var row = tray.List.Active!;
        int moved = _moves.Count;

        _tv.Clock.Advance(TimeSpan.FromMinutes(50) + OnNowList.Slack);
        await tray.List.Reading;

        Assert.Same(row, tray.List.Active);
        Assert.Equal("Next 150", row.Text.Heading);
        Assert.Equal("around=c150&limit=60", _tv.Asked()[^1]);
        Assert.Equal(moved, _moves.Count);
    }

    [Fact]
    public async Task ChannelsPutBeforeTheRowsOnScreen_MoveTheViewWithThem()
    {
        _tv.Fill(300);
        var tray = await OpenAsync("c150");
        tray.List.SetShown(144, 154);
        var shifts = new List<int>();
        tray.List.Shifted += (_, by) => shifts.Add(by);
        _tv.Channels.RemoveRange(0, 3);
        _tv.Revision = "another";

        _tv.Changes.Report(new LiveTvChange("another", IsSchedule: false));
        _tv.Clock.Advance(OnNowList.StaleGap);
        await tray.List.Reading;

        Assert.Equal([-3], shifts);
        Assert.Equal(146, tray.List.Active!.Place);
        Assert.Equal(297, tray.List.Total);
        await tray.ReadingGroups;
        Assert.Equal(297, tray.Groups[0].Count);
    }

    [Fact]
    public async Task TheGroups_AreAllFavoritesAndTheCollections_WithTheirCounts()
    {
        _tv.Fill(4);
        _tv.Channels[1] = new("c2", _tv.On(2, favorite: true));
        _tv.CollectionList = TvPayloads.Collections(2, ("news", "News", 2, false));
        _tv.Members["news"] = ["c1", "c3"];

        var tray = await OpenAsync("c1");

        Assert.Equal([("All", "4"), ("Favorites", "1"), ("News", "2")], tray.Groups.Select(group => (group.Name, group.CountText)));
        Assert.False(tray.HasSourceGroups);
        tray.Choose(tray.Groups[2]);
        await tray.List.Reading;
        Assert.Equal(["c1", "c3"], tray.List.Rows.Select(row => row.Id));
        Assert.Equal("collection_id=news&around=c1&limit=60", _tv.Asked()[^1]);
    }

    [Fact]
    public async Task AGroupWithoutTheChannelThatPlays_OpensAtItsStart()
    {
        _tv.Fill(4);
        _tv.Channels[1] = new("c2", _tv.On(2, favorite: true));
        var tray = await OpenAsync("c4");

        tray.Choose(tray.Groups[1]);
        await tray.List.Reading;

        Assert.Equal("c2", tray.List.Active!.Id);
        Assert.Equal(["favorites_only=true&around=c4&limit=60", "favorites_only=true&limit=60"], _tv.Asked().TakeLast(2));
    }

    [Fact]
    public async Task NoFavorites_SaySo()
    {
        _tv.Fill(4);
        var tray = await OpenAsync("c4");

        tray.Choose(tray.Groups[1]);
        await tray.List.Reading;

        Assert.Equal("No favorite channels", tray.Message);
        Assert.False(tray.OffersClearSearch);
    }

    [Fact]
    public async Task ASourcesGroup_IsPickedBehindOneEntry_AndTheListOpensOnTheChannelsGroupNextTime()
    {
        FillGroups();
        var tray = await OpenAsync("c1");
        Assert.True(tray.HasSourceGroups);
        Assert.Equal("2", tray.SourceCountText);
        ChannelGroupViewModel? focused = null;
        tray.GroupPicked += (_, group) => focused = group;

        tray.TogglePickerCommand.Execute(null);
        Assert.True(tray.IsPicking);
        Assert.Equal("Find a group", tray.Picker!.FindText);
        Assert.True(tray.Picker.Choose(tray.Picker.Entries.Single(entry => entry.Name == "Sports")));
        await tray.List.Reading;

        Assert.False(tray.IsPicking);
        Assert.Same(tray.Group, focused);
        Assert.True(tray.Group is { Kind: ChannelGroupKind.Source, Name: "Sports", CountText: "1" });
        Assert.Equal(["All", "Favorites", "Sports"], tray.Groups.Select(group => group.Name));
        Assert.Equal(["c2"], tray.List.Rows.Select(row => row.Id));
        tray.Dispose();
        var next = await OpenAsync("c1", group: "News");
        Assert.Equal("News", next.Group.Name);
        next.Choose(next.Groups[0]);
        Assert.Equal(["All", "Favorites"], next.Groups.Select(group => group.Name));
        Assert.False(_tv.Choices.Current.ListsByGroup);
    }

    [Fact]
    public async Task AGroupThatWentAway_FallsBackToAll()
    {
        FillGroups();
        _tv.Choices.Remember(choice => choice with { ListsByGroup = true });
        var tray = await OpenAsync("c1", group: "News");
        Assert.Equal("News", tray.Group.Name);

        _tv.GroupList = TvPayloads.NoGroups;
        _tv.Changes.Report(new LiveTvChange("another", IsSchedule: false));
        await tray.ReadingGroups;
        await tray.List.Reading;

        Assert.Equal(ChannelGroupKind.All, tray.Group.Kind);
        Assert.Equal(["All", "Favorites"], tray.Groups.Select(group => group.Name));
        Assert.Equal(2, tray.List.Rows.Count);
    }

    [Fact]
    public async Task Typing_ClosesTheGroups()
    {
        FillGroups();
        var tray = await OpenAsync("c1");
        tray.TogglePickerCommand.Execute(null);

        tray.Search = "a";

        Assert.False(tray.IsPicking);
        Assert.False(tray.ClosePicker());
    }

    private void FillGroups()
    {
        _tv.Channels.Add(new("c1", TvPayloads.Item(TvPayloads.Channel("c1", "One", "1", more: ", \"group\": \"News\""))));
        _tv.Channels.Add(new("c2", TvPayloads.Item(TvPayloads.Channel("c2", "Two", "2", more: ", \"group\": \"Sports\""))));
        _tv.GroupList = $$"""
            {"items": [{"name": "News", "channel_count": 1}, {"name": "Sports", "channel_count": 1}], "page": {"has_more": false}, "lineup_revision": "{{TvPayloads.Revision}}"}
            """;
    }

    private async Task<ChannelTrayViewModel> OpenAsync(string current, string digit = "", string? group = null)
    {
        var parts = new ChannelTrayParts(_tv.Api, _tv.Library.Session.ActiveServer!.BaseUri, _tv.ServerClock, _tv.TimeZone, _tv.Changes, _tv.Choices,
            new ImmediateDispatcher(), _tv.Clock, _tv.Library.Logs.For<ChannelTrayTests>());
        var channel = new TvChannel(current, current, "live", Favorite: false, Group: group);
        var tray = new ChannelTrayViewModel(parts, current, channel, digit, _picked.Add, _guides.Add);
        _open.Add(tray);
        tray.List.Moved += (_, move) => _moves.Add(move);
        await tray.List.Reading;
        await tray.ReadingGroups;
        return tray;
    }
}
