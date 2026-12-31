using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.LiveTv;
using Granary.Core.ViewModels.LiveTv.Guide;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv.Guide;

/// <summary>The Full Guide around its grid: its times, the picked program and the lists (the web's <c>LiveTV.guide.test.tsx</c>).</summary>
public sealed class GuideViewModelTests : IDisposable, IOnNowHost
{
    private const double Width = GuideGridViewModel.UsualColumn + 600;
    private const double Height = 5 * 76;

    private readonly LiveTvHarness _harness = new();
    private readonly FakeGuide _source;
    private readonly List<string> _done = [];
    private readonly TvZone _zone = TvZone.Find("UTC")!;
    private GuideViewModel? _guide;

    // Friday, 18:04.
    public GuideViewModelTests()
    {
        _source = new FakeGuide(_harness.Clock);
        GoTo(new DateTimeOffset(2026, 10, 2, 18, 4, 5, TimeSpan.Zero));
    }

    private GuideViewModel Guide => _guide!;

    private DateTimeOffset Now => _harness.Now;

    Uri IOnNowHost.Server => new("https://silo.example/");

    DateTimeOffset IOnNowHost.Now => Now;

    TvZone IOnNowHost.Zone => _zone;

    string? IOnNowHost.LineupRevision => null;

    public void Dispose()
    {
        _guide?.Dispose();
        _harness.Dispose();
    }

    DateTimeOffset IOnNowHost.ToLocal(DateTimeOffset serverTime) => serverTime;

    bool IOnNowHost.IsSavingFavorite(string channelId) => false;

    Task IOnNowHost.SetFavoriteAsync(string channelId, bool favorite)
    {
        _done.Add($"star {channelId} {favorite}");
        return Task.CompletedTask;
    }

    bool IOnNowHost.HasDetails => true;

    void IOnNowHost.ShowDetails(OnNowCardViewModel card) => throw new NotSupportedException();

    void IOnNowHost.ShowInGuide(string channelId, DateTimeOffset at)
    {
    }

    Task IOnNowHost.WatchAsync(string channelId)
    {
        _done.Add($"watch {channelId}");
        return Task.CompletedTask;
    }

    Task<TvOnNowPage> IOnNowHost.ReadAsync(TvFilter filter, int offset, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<TvOnNowPage> IOnNowHost.ReadChannelAsync(string channelId, bool isWide, CancellationToken cancellationToken)
    {
        _done.Add($"ask {channelId}");
        var clip = new TvProgram("clip", channelId, Now.AddMinutes(-1), Now.AddMinutes(1), "The clip on now");
        return Task.FromResult(new TvOnNowPage([new TvOnNowItem(FakeGuide.Channel(channelId), new TvSlot(clip))], Now));
    }

    [Fact]
    public async Task ItOpensOnNow_WithTheProgramOnTheFirstChannel()
    {
        await OpenAsync();

        Assert.Equal(LibraryLoadState.Ready, Guide.State);
        Assert.True(Guide.FollowsNow);
        Assert.Equal("18:00 on c0", Guide.Panel!.Text.Heading);
        Assert.Equal(("Friday, October 2", _zone.Day(Now, isShort: true)), (Guide.DayText, Guide.ShortDayText));
        Assert.Equal(["7:00 PM", "9:00 PM", "Tomorrow"], Guide.Jumps.Select(jump => jump.Text.Replace('\u202f', ' ')));
    }

    [Fact]
    public async Task ItOpensAtTheChannelWatchedLast()
    {
        _harness.Settings.Set(LastTvChannel.Key, "\"c120\"");

        await OpenAsync();

        Assert.Equal(["c120"], _source.Sought);
        Assert.Equal((118, 122), Guide.Grid.Rows);
        Assert.Equal("18:00 on c120", Guide.Panel!.Text.Heading);
    }

    [Fact]
    public async Task NothingIsRead_BeforeItIsKnownHowMuchTimeIsShown()
    {
        _guide = NewGuide();

        Guide.Show(TvFilter.All);
        await SettleAsync();
        Assert.Empty(_source.Asked);
        Assert.Equal((LibraryLoadState.Loading, "Loading the guide…"), (Guide.State, Guide.DayText));

        Guide.Grid.Resize(Width, Height);
        await SettleAsync();
        Assert.Equal(["17:00+6h 0/50"], _source.Asked);
    }

    [Fact]
    public async Task AJump_PicksWhatIsOnThen_AndNowGoesBack()
    {
        await OpenAsync();
        await RestAsync();

        Guide.JumpCommand.Execute(Guide.Jumps[1]);
        await SettleAsync();
        Assert.Equal("21:00", $"{Guide.Grid.View.From:HH:mm}");
        Assert.True(Guide.Jumps[1].IsActive);
        Assert.False(Guide.FollowsNow);
        Assert.Equal("21:00 on c0", Guide.Panel!.Text.Heading);

        Guide.GoToNowCommand.Execute(null);
        await SettleAsync();
        Assert.True(Guide.FollowsNow);
        Assert.Equal("18:00 on c0", Guide.Panel!.Text.Heading);
        Assert.DoesNotContain(Guide.Jumps, jump => jump.IsActive);
    }

    [Fact]
    public async Task WhileATimeIsRead_TheDetailsWaitForIt_ButNotForGood()
    {
        await OpenAsync();
        await RestAsync();
        _source.Gate = new TaskCompletionSource();

        Guide.JumpCommand.Execute(Guide.Jumps[2]);
        Assert.Equal("Tomorrow", Guide.Jumps.Single(jump => jump.IsActive).Text);
        Assert.Null(Guide.Panel);
        Assert.Equal("Saturday, October 3", Guide.DayText);

        _harness.Clock.Advance(GuideViewModel.MostWait);
        Assert.Equal("18:00 on c0", Guide.Panel!.Text.Heading);
        _source.Gate.SetResult();
    }

    [Fact]
    public async Task TheArrows_MoveThreeHours_AndStopWhereTheScheduleDoes()
    {
        await OpenAsync();
        var from = Guide.Grid.View.From;

        Guide.LaterCommand.Execute(null);
        Assert.Equal(from.AddHours(3), Guide.Grid.View.From, TimeSpan.FromSeconds(1));
        for (int step = 0; step < 20; step++)
        {
            Guide.EarlierCommand.Execute(null);
        }

        Assert.False(Guide.EarlierCommand.CanExecute(null));
        Assert.True(Guide.LaterCommand.CanExecute(null));
        Assert.Equal(Guide.Grid.Span.From, Guide.Grid.View.From);
    }

    [Fact]
    public async Task ScrolledAway_ItNoLongerFollowsTheClock_AndDoesAgainNearNow()
    {
        await OpenAsync();
        double left = Guide.Grid.Left;

        Guide.Grid.ScrollTo(left + (10 * GuideGridViewModel.PerMinute), 0);
        Assert.True(Guide.FollowsNow);
        Guide.Grid.ScrollTo(left + (40 * GuideGridViewModel.PerMinute), 0);
        Assert.False(Guide.FollowsNow);
        Guide.Grid.ScrollTo(left + (5 * GuideGridViewModel.PerMinute), 0);
        Assert.True(Guide.FollowsNow);
    }

    [Fact]
    public async Task LeftOpen_ItStaysWithTheClock()
    {
        await OpenAsync();

        Advance(TimeSpan.FromMinutes(89));
        Assert.Equal("17:34", $"{Guide.Grid.View.From:HH:mm}");
        Advance(TimeSpan.FromMinutes(2));

        Assert.Equal("19:05", $"{Guide.Grid.View.From:HH:mm}");
        await SettleAsync();
        Assert.Equal("19:00 on c0", Guide.Panel!.Text.Heading);
    }

    [Fact]
    public async Task ItNamesToday_ThoughTheGridOpensYesterday()
    {
        GoTo(new DateTimeOffset(2026, 10, 3, 0, 10, 0, TimeSpan.Zero));

        await OpenAsync();

        Assert.Equal(2, Guide.Grid.View.From.Day);
        Assert.Equal("Saturday, October 3", Guide.DayText);
    }

    [Fact]
    public async Task LateInTheEvening_TomorrowIsOfferedOnce()
    {
        GoTo(new DateTimeOffset(2026, 10, 2, 21, 10, 0, TimeSpan.Zero));

        await OpenAsync();

        Assert.Equal(["10:00 PM", "Tomorrow"], Guide.Jumps.Select(jump => jump.Text.Replace('\u202f', ' ')));
    }

    [Fact]
    public async Task APick_StaysWhereItWasSeen_WhileItsTimeIsNotRead()
    {
        await OpenAsync();
        await RestAsync();
        Pick(2, Now.AddHours(1));
        Assert.Equal("19:00 on c2", Guide.Panel!.Text.Heading);

        // Two days on, by hand.
        Guide.Grid.ScrollTo(Guide.Grid.Left + (48 * 60 * GuideGridViewModel.PerMinute), 0);
        await SettleAsync();

        Assert.Equal("19:00 on c2", Guide.Panel!.Text.Heading);
        Assert.Equal("Sunday, October 4", Guide.DayText);
    }

    [Fact]
    public async Task APickThatIsGoneFromTheSchedule_GivesWayToWhatIsOnThen()
    {
        await OpenAsync();
        await RestAsync();
        // What is around the view is read too, before the schedule changes.
        _harness.Clock.Advance(GuideSheet.Idle);
        await SettleAsync();
        Pick(2, Now.AddHours(1));
        _source.Instead.Enqueue(() =>
        {
            var page = _source.Page(new GuideSpan(Hour(17), Hour(23)), 0, 50);
            var evening = FakeGuide.Program("c2", page.Start, page.End, "evening");
            return page with { Items = [.. page.Items.Select(row => row.Channel.Id == "c2" ? row with { Cells = [evening] } : row)] };
        });

        Guide.Invalidate();
        _harness.Clock.Advance(GuideSheet.StaleGap);
        await SettleAsync();

        Assert.Equal("Program evening", Guide.Panel!.Text.Heading);
    }

    [Fact]
    public async Task ASearch_IsAListOfItsOwn_AndTheChannelsStayWhereTheyWere()
    {
        await OpenAsync();
        await RestAsync();
        Guide.Grid.ScrollTo(Guide.Grid.Left, 100 * 76);
        await SettleAsync();
        var listed = Guide.Grid.Rows;

        _source.Count = 2;
        _source.Gate = new TaskCompletionSource();
        Guide.Show(new TvFilter(Search: "news"));
        Assert.Equal(LibraryLoadState.Loading, Guide.State);
        Assert.Null(Guide.Panel);
        _source.Gate.SetResult();
        await SettleAsync();
        Assert.Equal((LibraryLoadState.Ready, 2), (Guide.State, Guide.Grid.Total));

        _source.Count = 200;
        Guide.Show(TvFilter.All);
        Assert.Equal(LibraryLoadState.Ready, Guide.State);
        Assert.Equal(listed, Guide.Grid.Rows);
    }

    [Fact]
    public async Task APickedChannelTheFilterLeavesOut_IsStoodInFor_AndIsBackAfterwards()
    {
        await OpenAsync();
        Pick(9, Now.AddHours(1));

        _source.Count = 3;
        Guide.Show(new TvFilter(Kind: "news"));
        await SettleAsync();
        Assert.Equal("19:00 on c0", Guide.Panel!.Text.Heading);
        Assert.Equal("news", Guide.OnlyKind);

        _source.Count = 200;
        Guide.Show(TvFilter.All);
        Assert.Equal("19:00 on c9", Guide.Panel!.Text.Heading);
    }

    [Fact]
    public async Task WhatASearchFoundLater_IsNamedAboveTheGrid_AndLeadsThere()
    {
        await OpenAsync();
        await RestAsync();
        var start = Hour(30);
        _source.Count = 3;
        _source.Matches["c1"] = new TvSearchMatch("upcoming", "p", "The Morning Show", start, start.AddHours(1));
        // On now, and its row says so.
        _source.Matches["c2"] = new TvSearchMatch("program", "q", "18:00 on c2", Hour(18), Hour(19));

        Guide.Show(new TvFilter(Search: "show"));
        await SettleAsync();

        var match = Assert.Single(Guide.Matches);
        Assert.Equal(("The Morning Show", "Tomorrow 6:00 AM"), (match.Title, match.Time.Replace('\u202f', ' ')));

        Guide.ShowMatchCommand.Execute(match);
        await RestAsync();
        Assert.Equal("06:00 on c1", Guide.Panel!.Text.Heading);
        Assert.True(Guide.Grid.View.Holds(match.Start));
    }

    [Fact]
    public async Task OpenedAtAProgram_ItIsThePickedOne()
    {
        _harness.Settings.Set(LastTvChannel.Key, "\"c3\"");
        _guide = NewGuide();
        Guide.OpenAt("c120", Now.AddHours(30));

        Guide.Show(TvFilter.All);
        Guide.Grid.Resize(Width, Height);
        await SettleAsync();

        Assert.Equal(["c120"], _source.Sought);
        Assert.Equal((118, 122), Guide.Grid.Rows);
        Assert.Equal("00:00 on c120", Guide.Panel!.Text.Heading);
        Assert.Equal("Sunday, October 4", Guide.DayText);
    }

    [Fact]
    public async Task OpenedAtAProgram_TheChannelWatchedLast_DoesNotTakeItsPlaceWhenItComesLate()
    {
        _harness.Settings.Set(LastTvChannel.Key, "\"c3\"");
        _harness.Settings.ReadGate = new TaskCompletionSource();
        _guide = NewGuide();
        Guide.OpenAt("c120", Now.AddHours(30));
        Guide.Show(TvFilter.All);

        _harness.Settings.ReadGate.SetResult();
        await SettleAsync();
        Guide.Grid.Resize(Width, Height);
        await SettleAsync();

        Assert.Equal(["c120"], _source.Sought);
        Assert.Equal(((118, 122), "00:00 on c120"), (Guide.Grid.Rows, Guide.Panel!.Text.Heading));
    }

    [Fact]
    public async Task OpenedAtAProgram_WithATypeChosen_ItsRowIsFoundAmongThatTypes()
    {
        await OpenAsync();
        var news = new TvFilter(Kind: "news");
        Guide.Show(news);
        await SettleAsync();
        Assert.Equal(0, Guide.Grid.Rows.First);

        Guide.OpenAt("c120", Now.AddHours(30));
        Guide.Show(news);
        await SettleAsync();

        Assert.Equal(["c120"], _source.Sought);
        Assert.Equal(((118, 122), "00:00 on c120"), (Guide.Grid.Rows, Guide.Panel!.Text.Heading));

        // The next type is a list of its own, from its top.
        Guide.Show(new TvFilter(Kind: "sports"));
        await SettleAsync();
        Assert.Equal((1, 0), (_source.Sought.Count, Guide.Grid.Rows.First));
    }

    [Fact]
    public async Task ARunOfShortPrograms_AsksItsChannelWhatPlays_WhileItIsOn()
    {
        _source.Runs.Add("c0");
        await OpenAsync();

        Assert.Equal(["ask c0"], _done);
        Assert.Equal("The clip on now", Guide.Panel!.Text.PlayingHeading);

        Pick(0, Now.AddHours(1));
        Assert.Equal("", Guide.Panel!.Text.PlayingHeading);
        Assert.Equal(["ask c0"], _done);
    }

    [Fact]
    public async Task AClickOpensTheDetails_AndClosingThemIsKept()
    {
        await OpenAsync();
        Assert.True(Guide.ShowsPanel);

        Guide.CloseDetailsCommand.Execute(null);
        Assert.False(Guide.ShowsPanel);
        Assert.True(_harness.Choices.Current.HidesDetails);
        // The keyboard moves on without them.
        Guide.Grid.FocusCame(Guide.Grid.TabStop);
        Guide.Grid.Press(GuideKey.Down);
        Assert.False(Guide.ShowsPanel);

        Pick(1, Now);
        Assert.True(Guide.ShowsPanel);
    }

    [Fact]
    public async Task WithoutRoom_ABarNamesTheProgram_AndTheDetailsOpenOverThePage()
    {
        await OpenAsync();

        Guide.SetRoomy(false);
        Assert.Equal((false, true, false), (Guide.ShowsPanel, Guide.ShowsBar, Guide.IsSheetOpen));
        Guide.ShowDetailsCommand.Execute(null);
        Assert.True(Guide.IsSheetOpen);

        // They do not come back once the window was wide in between.
        Guide.SetRoomy(true);
        Guide.SetRoomy(false);
        Assert.False(Guide.IsSheetOpen);
    }

    [Fact]
    public async Task HowTheGuideIsShown_IsKeptForTheProfile()
    {
        await OpenAsync();

        Guide.ToggleCompactCommand.Execute(null);
        Guide.ColorProgramsCommand.Execute(GuideColorBy.Channel);
        Guide.Grid.SetColumn(200);
        Guide.KeepColumn();

        using var again = NewGuide();
        Assert.Equal((true, GuideColorBy.Channel, 200.0, 44.0), (again.IsCompact, again.ColorBy, again.Grid.ColumnWidth, again.Grid.RowHeight));
    }

    [Fact]
    public async Task AFailedRead_SaysWhy_AndRetryAsksAgain()
    {
        _source.Failures.Enqueue(new HttpRequestException("no route"));
        await OpenAsync();
        Assert.Equal(LibraryLoadState.Error, Guide.State);
        Assert.NotEqual("", Guide.Error);

        Guide.Retry();
        await SettleAsync();
        Assert.Equal(LibraryLoadState.Ready, Guide.State);
    }

    [Fact]
    public async Task BackAfterHalfADay_ItOpensAnew()
    {
        await OpenAsync();
        Guide.Grid.ScrollTo(0, 0);
        Guide.SetActive(false);

        _harness.Clock.Advance(GuideViewModel.RenewAfter);
        Guide.SetActive(true);
        await SettleAsync();

        Assert.True(Guide.FollowsNow);
        Assert.Equal("06:00 on c0", Guide.Panel!.Text.Heading);
    }

    [Fact]
    public async Task TheMouseOnAnInfoMark_BringsACard_UntilItLeavesOrTheGuideMoves()
    {
        await OpenAsync();
        var cell = new GuideSelection("c1", Guide.Grid.RowAt(1)!.CellAt(Now)!.Key);

        Guide.Hover.Over(cell);
        Assert.Null(Guide.Hover.Card);
        _harness.Clock.Advance(GuideHoverViewModel.OpenAfter);
        Assert.Equal("18:00 on c1", Guide.Hover.Card!.Text.Heading);

        // Into the card and out of it.
        Guide.Hover.Over(null);
        Guide.Hover.Hold();
        _harness.Clock.Advance(GuideHoverViewModel.LeaveAfter);
        Assert.NotNull(Guide.Hover.Card);
        Guide.Hover.Leave();
        _harness.Clock.Advance(GuideHoverViewModel.LeaveAfter);
        Assert.Null(Guide.Hover.Card);

        Guide.Hover.Over(cell);
        _harness.Clock.Advance(GuideHoverViewModel.OpenAfter);
        Guide.Hover.Moved();
        Assert.Null(Guide.Hover.Card);
        _harness.Clock.Advance(GuideHoverViewModel.SettleAfter);
        Assert.NotNull(Guide.Hover.Card);

        // A cell that was pressed shows none until the mouse has left it.
        Guide.Hover.Pressed();
        Guide.Hover.Over(cell);
        _harness.Clock.Advance(GuideHoverViewModel.SettleAfter);
        Assert.Null(Guide.Hover.Card);
    }

    [Fact]
    public async Task AProgramThatLeavesTheSchedule_TakesItsCardAlong()
    {
        await OpenAsync();
        await RestAsync();
        // What is around the view is read too, before the schedule changes.
        _harness.Clock.Advance(GuideSheet.Idle);
        await SettleAsync();
        Guide.Hover.Over(new GuideSelection("c1", Guide.Grid.RowAt(1)!.CellAt(Now)!.Key));
        _harness.Clock.Advance(GuideHoverViewModel.OpenAfter);
        Assert.NotNull(Guide.Hover.Card);
        _source.Instead.Enqueue(() =>
        {
            var page = _source.Page(new GuideSpan(Hour(17), Hour(23)), 0, 50);
            return page with { Items = [.. page.Items.Select(row => row.Channel.Id == "c1" ? row with { Cells = [FakeGuide.Program("c1", page.Start, page.End, "evening")] } : row)] };
        });

        Guide.Invalidate();
        _harness.Clock.Advance(GuideSheet.StaleGap);
        await SettleAsync();
        Guide.Tick();

        Assert.Null(Guide.Hover.Card);
    }

    private GuideViewModel NewGuide() => new(this, _source, new GuideParts(_harness.Api, _harness.Choices, _harness.LastChannel, _harness.Library.Navigation,
        new ImmediateDispatcher(), _harness.Clock, _harness.Library.Logs.For<GuideViewModel>()));

    private async Task OpenAsync()
    {
        _harness.Library.Silo.OnUrl(HttpMethod.Get, "api/v2/tv/programs", (_, _) => ScriptedSilo.Json(HttpStatusCode.NotFound, "{}")());
        _guide = NewGuide();
        Guide.Show(TvFilter.All);
        Guide.Grid.Resize(Width, Height);
        await SettleAsync();
    }

    // An hour of today.
    private DateTimeOffset Hour(int hour) => new DateTimeOffset(Now.Date, TimeSpan.Zero).AddHours(hour);

    private void GoTo(DateTimeOffset at) => _harness.Clock.Advance(at - Now);

    private void Pick(int row, DateTimeOffset at) => Guide.Grid.Click(row, Guide.Grid.RowAt(row)!.CellAt(at)!.Key);

    private void Advance(TimeSpan time)
    {
        _harness.Clock.Advance(time);
        Guide.Tick();
    }

    // A view that has rested is read at once when it moves.
    private async Task RestAsync()
    {
        _harness.Clock.Advance(GuideSheet.Quiet);
        await SettleAsync();
    }

    private async Task SettleAsync()
    {
        for (int round = 0; round < 6; round++)
        {
            await Guide.Opening;
            await Guide.Reading;
            await Task.Yield();
        }
    }
}
