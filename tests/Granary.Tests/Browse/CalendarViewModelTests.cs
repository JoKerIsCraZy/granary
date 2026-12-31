using System.Globalization;
using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Profiles;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Browse;

/// <summary>The Calendar's week grid; the clock stands on Thursday, 1 October 2026, in UTC.</summary>
public sealed class CalendarViewModelTests
{
    private const string CalendarPath = "api/v2/calendar";

    /// <summary>A season premiere tonight and a movie on Saturday.</summary>
    private const string Week = """
        {
          "events": [
            {
              "date": "2026-10-01",
              "items": [
                {
                  "content_id": "episode:severance-s02e01", "type": "episode", "title": "Severance", "series_id": "series:severance",
                  "season_number": 2, "episode_number": 1, "episode_title": "Hello, Ms. Cobel", "air_date": "2026-10-01",
                  "local_air_date": "2026-10-01", "air_at": "2026-10-01T21:00:00Z", "badges": ["season_premiere"],
                  "poster_url": "https://s3.example.test/severance.jpg",
                  "poster_thumbhash": "1QcSHQRnh493V4dIh4eXh1h4kJUI", "watched": false
                }
              ]
            },
            {
              "date": "2026-10-03",
              "items": [
                {
                  "content_id": "movie:dune-3", "type": "movie", "title": "Dune: Part Three", "air_date": "2026-10-03",
                  "local_air_date": "2026-10-03", "air_time": "20:15", "badges": [], "watched": true
                }
              ]
            }
          ]
        }
        """;

    private const string NoEvents = """{ "events": [] }""";

    private readonly LibraryHarness _harness = new();
    private readonly SidebarViewModel _sidebar;

    public CalendarViewModelTests()
    {
        _harness.Answer(CalendarPath, Week);
        _harness.Answer("api/v2/profiles", CollectionPayloads.OneProfile);
        _sidebar = new SidebarViewModel(_harness.Session, new InMemoryServerRegistry(), new ProfilesApi(_harness.Silo.Http), _harness.Libraries(),
            _harness.Navigation, new ImmediateDispatcher(), _harness.Clock, _harness.Logs.For<SidebarViewModel>());
    }

    private CalendarViewModel Create() => new(
        _harness.Session, new CalendarApi(_harness.Silo.Http), _sidebar, _harness.Navigation, _harness.Clock, _harness.Logs.For<CalendarViewModel>());

    private async Task<CalendarViewModel> LoadedAsync()
    {
        var page = Create();
        await page.ActivateAsync(isReturn: false);
        return page;
    }

    private string LastQuery => _harness.Queries(CalendarPath)[^1];

    [Fact]
    public async Task TheFirstVisit_ShowsThisWeek_MondayToSunday_FollowedShows()
    {
        var page = await LoadedAsync();

        Assert.Equal("Sep 28 – Oct 4, 2026", page.WeekLabel);
        Assert.StartsWith("start=2026-09-28&end=2026-10-04&filter=following&timezone=", LastQuery, StringComparison.Ordinal);
        Assert.Equal(["MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN"], page.Days.Select(d => d.Weekday));
        Assert.Equal(["28", "29", "30", "1", "2", "3", "4"], page.Days.Select(d => d.DayNumber));
        Assert.Equal([new DateOnly(2026, 10, 1)], page.Days.Where(d => d.IsToday).Select(d => d.Date));
        Assert.Equal([new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 3)], page.Days.Where(d => d.HasAirings).Select(d => d.Date));
    }

    [Fact]
    public async Task EachDay_KnowsWhetherItIsPastTodayOrToCome()
    {
        var page = await LoadedAsync();

        Assert.Equal([CalendarDayTime.Past, CalendarDayTime.Past, CalendarDayTime.Past, CalendarDayTime.Today,
            CalendarDayTime.Future, CalendarDayTime.Future, CalendarDayTime.Future], page.Days.Select(d => d.When));
        Assert.Equal([true, true, true, false, false, false, false], page.Days.Select(d => d.IsPast));

        _harness.Answer(CalendarPath, """
            { "events": [ { "date": "2026-10-07", "items": [ { "content_id": "movie:a", "type": "movie", "title": "A", "badges": [], "watched": false } ] } ] }
            """);
        await page.NextWeekCommand.ExecuteAsync(null);
        Assert.Equal(7, page.Days.Count);
        Assert.All(page.Days, d => Assert.Equal(CalendarDayTime.Future, d.When));
    }

    [Fact]
    public async Task EachDay_IsAColumnOfItsAirings_WordedAsTheWeb()
    {
        var page = await LoadedAsync();

        var aired = Aired(page);
        Assert.Equal(["Thursday, October 1st", "Saturday, October 3rd"], aired.Select(r => r.Heading));
        Assert.Equal(["TODAY", ""], aired.Select(r => r.Badge));
        var premiere = aired[0].Airings[0];
        Assert.Equal("Severance", premiere.Title);
        Assert.Equal("S2 · E1", premiere.Code);
        Assert.Equal("S2 · E1 - Hello, Ms. Cobel", premiere.ToolTip);
        Assert.Equal("NEW SEASON", premiere.Badge);
        Assert.Equal(CalendarBadgeKind.NewSeason, premiere.BadgeKind);
        Assert.Equal(DateText.Time(new DateTime(2026, 1, 1, 21, 0, 0)), premiere.Time);
        Assert.Equal(new Uri("https://s3.example.test/severance.jpg"), premiere.ImageUrl);
        Assert.Equal("1QcSHQRnh493V4dIh4eXh1h4kJUI", premiere.ImageThumbhash);
        Assert.False(premiere.IsWatched);
        // Screen readers hear the title, the episode in the web's capitals, the badge, the time and whether it is watched.
        Assert.Equal($"Severance, S2 · E1 - HELLO, MS. COBEL, NEW SEASON, {premiere.Time}", premiere.AccessibleName);
        var movie = aired[1].Airings[0];
        Assert.Equal("Movie", movie.Code);
        Assert.Null(movie.ToolTip);
        Assert.Equal(CalendarBadgeKind.None, movie.BadgeKind);
        Assert.Equal(DateText.Time(new DateTime(2026, 1, 1, 20, 15, 0)), movie.Time);
        Assert.True(movie.IsWatched);
        Assert.Equal($"Dune: Part Three, MOVIE, {movie.Time}, Watched", movie.AccessibleName);
    }

    [Fact]
    public async Task ThePremiereIsFilled_AndTheOtherBadgesOutlined()
    {
        _harness.Answer(CalendarPath, """
            { "events": [ { "date": "2026-10-02", "items": [
              { "content_id": "episode:a", "type": "episode", "title": "A", "series_id": "series:a", "season_number": 1, "episode_number": 1, "badges": ["series_premiere"], "watched": false },
              { "content_id": "episode:b", "type": "episode", "title": "B", "series_id": "series:b", "season_number": 2, "episode_number": 8, "badges": ["finale"], "watched": false },
              { "content_id": "movie:c", "type": "movie", "title": "C", "badges": ["digital"], "watched": false }
            ] } ] }
            """);

        var page = await LoadedAsync();

        var airings = Assert.Single(Aired(page)).Airings;
        Assert.Equal([CalendarBadgeKind.Premiere, CalendarBadgeKind.Finale, CalendarBadgeKind.Release], airings.Select(a => a.BadgeKind));
        Assert.Equal(["PREMIERE", "FINALE", "DIGITAL"], airings.Select(a => a.Badge));
    }

    [Fact]
    public async Task EachCard_KnowsHowManyShareItsDay()
    {
        _harness.Answer(CalendarPath, """
            { "events": [
              { "date": "2026-10-01", "items": [ { "content_id": "movie:a", "type": "movie", "title": "A", "badges": [], "watched": false } ] },
              { "date": "2026-10-02", "items": [
                { "content_id": "movie:b", "type": "movie", "title": "B", "badges": [], "watched": false },
                { "content_id": "movie:c", "type": "movie", "title": "C", "badges": [], "watched": false }
              ] }
            ] }
            """);

        var page = await LoadedAsync();

        Assert.Equal([("A", 1), ("B", 2), ("C", 2)], Aired(page).SelectMany(day => day.Airings).Select(a => (a.Title, a.CardsOfDay)));
    }

    private static string Episode(string series, int season, int episode, string extra = "") =>
        $$"""
        { "content_id": "episode:{{series}}-s{{season}}e{{episode}}", "type": "episode", "title": "{{series}}", "series_id": "series:{{series}}",
          "season_number": {{season}}, "episode_number": {{episode}}, "episode_title": "Title {{episode}}", "badges": [], "watched": false {{extra}} }
        """;

    private void AnswerDay(params string[] items) =>
        _harness.Answer(CalendarPath, $$"""{ "events": [ { "date": "2026-10-02", "items": [ {{string.Join(",", items)}} ] } ] }""");

    [Fact]
    public async Task ASeriesEpisodesInARow_AreOneCard()
    {
        AnswerDay(
            Episode("Simpsons", 38, 14, """, "air_time": "20:15" """),
            Episode("Other", 1, 3),
            Episode("Simpsons", 38, 15, """, "air_time": "20:45", "badges": ["finale"] """));

        var page = await LoadedAsync();

        var cards = Assert.Single(Aired(page)).Airings;
        Assert.Equal(["Simpsons", "Other"], cards.Select(c => c.Title));
        var both = cards[0];
        Assert.Equal("episode:Simpsons-s38e14", both.Id);
        Assert.Equal("S38 · E14 – E15", both.Code);
        // The badge of whichever episode has one, the first one's time, each episode's title for the pointer.
        Assert.Equal("FINALE", both.Badge);
        Assert.Equal(CalendarBadgeKind.Finale, both.BadgeKind);
        Assert.Equal(DateText.Time(new DateTime(2026, 1, 1, 20, 15, 0)), both.Time);
        Assert.Equal("S38 · E14 - Title 14\nS38 · E15 - Title 15", both.ToolTip);
        Assert.Equal($"Simpsons, S38 · E14 – E15, FINALE, {both.Time}", both.AccessibleName);
        Assert.Equal(2, both.CardsOfDay);
        // The week still counts episodes, not cards.
        Assert.Equal("3 episodes this week · 1 finale", page.Summary);

        page.OpenCommand.Execute(both);
        Assert.Equal("series:Simpsons", Assert.Single(_harness.Navigation.Navigations).Parameter as string);
    }

    [Fact]
    public async Task EpisodesInARow_AreOneCard_WhateverTheirOrder_AndCountAsOne()
    {
        AnswerDay(Episode("A", 2, 3), Episode("A", 2, 1), Episode("A", 2, 2, """, "air_time": "20:45" """));

        var page = await LoadedAsync();

        var card = Assert.Single(Assert.Single(Aired(page)).Airings);
        Assert.Equal("S2 · E1 – E3", card.Code);
        Assert.Equal("episode:A-s2e1", card.Id);
        // Three episodes, one card: the count is of cards.
        Assert.Equal(1, card.CardsOfDay);
        // The time is the first episode's, which has none here: a later one's would be read as when the card starts.
        Assert.Null(card.Time);
    }

    [Fact]
    public async Task OnlyEpisodesThatFollowOneAnother_ShareACard()
    {
        AnswerDay(
            Episode("A", 1, 9), Episode("A", 2, 1), Episode("A", 2, 3), Episode("B", 2, 2),
            """{ "content_id": "movie:m", "type": "movie", "title": "M", "badges": [], "watched": false }""",
            """{ "content_id": "episode:c", "type": "season_premiere", "title": "C", "series_id": "series:C", "season_number": 4, "badges": [], "watched": false }""",
            """{ "content_id": "episode:c2", "type": "season_premiere", "title": "C", "series_id": "series:C", "season_number": 4, "badges": [], "watched": false }""");

        var page = await LoadedAsync();

        Assert.Equal(["S1 · E9", "S2 · E1", "S2 · E3", "S2 · E2", "Movie", "Season 4", "Season 4"],
            Assert.Single(Aired(page)).Airings.Select(c => c.Code));
    }

    [Fact]
    public async Task EpisodesOnOneCard_AreWatchedOnceAllOfThemAre()
    {
        AnswerDay(Episode("A", 1, 1).Replace("\"watched\": false", "\"watched\": true", StringComparison.Ordinal), Episode("A", 1, 2));
        var some = await LoadedAsync();
        Assert.False(Assert.Single(Assert.Single(Aired(some)).Airings).IsWatched);

        AnswerDay(
            Episode("A", 1, 1).Replace("\"watched\": false", "\"watched\": true", StringComparison.Ordinal),
            Episode("A", 1, 2).Replace("\"watched\": false", "\"watched\": true", StringComparison.Ordinal));
        var all = await LoadedAsync();
        var card = Assert.Single(Assert.Single(Aired(all)).Airings);
        Assert.True(card.IsWatched);
        Assert.Equal("A, S1 · E1 – E2, Watched", card.AccessibleName);
    }

    [Fact]
    public async Task TheSummary_CountsTheWeeksEpisodesPremieresAndFinales()
    {
        _harness.Answer(CalendarPath, """
            { "events": [
              { "date": "2026-09-28", "items": [
                { "content_id": "episode:a1", "type": "episode", "title": "A", "series_id": "series:a", "season_number": 1, "episode_number": 1, "badges": ["series_premiere"], "watched": true },
                { "content_id": "episode:b9", "type": "episode", "title": "B", "series_id": "series:b", "season_number": 3, "episode_number": 9, "badges": ["finale"], "watched": false } ] },
              { "date": "2026-10-02", "items": [
                { "content_id": "episode:c1", "type": "episode", "title": "C", "series_id": "series:c", "season_number": 2, "episode_number": 1, "badges": ["season_premiere"], "watched": false },
                { "content_id": "episode:d1", "type": "episode", "title": "D", "series_id": "series:d", "season_number": 1, "episode_number": 1, "badges": ["series_premiere"], "watched": false } ] }
            ] }
            """);

        var page = await LoadedAsync();

        // A new season is not a premiere: the count matches the cards that say PREMIERE.
        Assert.Equal("4 episodes this week · 2 premieres · 1 finale", page.Summary);
    }

    [Fact]
    public async Task TheSummary_NamesMoviesToo_AndOneOfEach()
    {
        var page = await LoadedAsync();
        Assert.Equal("1 episode this week · 1 movie", page.Summary);

        _harness.Answer(CalendarPath, """
            { "events": [ { "date": "2026-10-02", "items": [
              { "content_id": "movie:a", "type": "movie", "title": "A", "badges": [], "watched": false },
              { "content_id": "movie:b", "type": "movie", "title": "B", "badges": [], "watched": false } ] } ] }
            """);
        await page.RetryCommand.ExecuteAsync(null);
        Assert.Equal("2 movies this week", page.Summary);

        _harness.Answer(CalendarPath, NoEvents);
        await page.RetryCommand.ExecuteAsync(null);
        Assert.Equal("", page.Summary);
        Assert.False(page.HasSummary);
    }

    [Fact]
    public async Task AnAiring_OpensItsSeries_AndAMovieItself()
    {
        var page = await LoadedAsync();

        page.OpenCommand.Execute(Aired(page)[0].Airings[0]);
        Aired(page)[1].Airings[0].OpenCommand.Execute(Aired(page)[1].Airings[0]);

        Assert.Equal(["series:severance", "movie:dune-3"], _harness.Navigation.Navigations.Select(n => n.Parameter as string));
    }

    [Fact]
    public async Task TheWeekArrows_AndToday_MoveTheWeek()
    {
        var page = await LoadedAsync();

        await page.NextWeekCommand.ExecuteAsync(null);
        Assert.Equal("Oct 5 – 11, 2026", page.WeekLabel);
        Assert.StartsWith("start=2026-10-05&end=2026-10-11&", LastQuery, StringComparison.Ordinal);
        Assert.DoesNotContain(page.Days, d => d.IsToday);

        await page.ThisWeekCommand.ExecuteAsync(null);
        await page.PreviousWeekCommand.ExecuteAsync(null);
        Assert.StartsWith("start=2026-09-21&end=2026-09-27&", LastQuery, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEmptyWeek_SaysSoForItsPreset_AndOffersTheOthers()
    {
        _harness.Answer(CalendarPath, NoEvents);
        var page = await LoadedAsync();

        page.SelectedPreset = page.Presets.Single(p => p.Label == "Trending");
        await WaitUntilAsync(() => page.State == LibraryLoadState.Empty && LastQuery.Contains("filter=trending", StringComparison.Ordinal));

        Assert.Equal("Nothing trending this week.", page.EmptyText);
        Assert.Equal(["Following", "Show everything"], page.EmptyLinks.Select(l => l.Label));

        page.EmptyLinks[1].Command.Execute(page.EmptyLinks[1].Preset);
        await WaitUntilAsync(() => LastQuery.Contains("filter=everything", StringComparison.Ordinal) && page.State == LibraryLoadState.Empty);
        Assert.Equal("Nothing scheduled this week.", page.EmptyText);
    }

    [Fact]
    public async Task SeveralLibraries_OfferAFilter()
    {
        await _sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        var page = await LoadedAsync();

        Assert.Equal("All Libraries", page.LibraryChoices[0].Label);
        Assert.Equal(_sidebar.Libraries.Select(l => l.Name), page.LibraryChoices.Skip(1).Select(c => c.Label));

        page.SelectedLibrary = page.LibraryChoices[2];
        await WaitUntilAsync(() => LastQuery.EndsWith("&library_id=" + _sidebar.Libraries[1].Id, StringComparison.Ordinal) && page.State == LibraryLoadState.Ready);
    }

    [Fact]
    public async Task AWeekWithAirings_ListsItsEmptyDaysToo()
    {
        var page = await LoadedAsync();

        Assert.Equal(Enumerable.Range(0, 7).Select(i => new DateOnly(2026, 9, 28).AddDays(i)), page.Days.Select(r => r.Date));
        Assert.Equal([false, false, false, true, false, true, false], page.Days.Select(r => r.HasAirings));
        Assert.Equal("Friday, October 2nd", page.Days[4].Heading);
        Assert.True(page.Days[4].HasNoAirings);
        Assert.Equal("TODAY", page.Days[3].Badge);
    }

    [Fact]
    public async Task ADayNamedTwice_IsOneColumn_AndDaysOutsideTheWeekStayOut()
    {
        _harness.Answer(CalendarPath, """
            { "events": [
              { "date": "2026-10-01", "items": [ { "content_id": "movie:a", "type": "movie", "title": "A", "air_date": "2026-10-01", "badges": [], "watched": false } ] },
              { "date": "2026-10-01", "items": [ { "content_id": "movie:b", "type": "movie", "title": "B", "air_date": "2026-10-01", "badges": [], "watched": false } ] },
              { "date": "2026-10-09", "items": [ { "content_id": "movie:c", "type": "movie", "title": "C", "air_date": "2026-10-09", "badges": [], "watched": false } ] }
            ] }
            """);

        var page = await LoadedAsync();

        Assert.Equal(7, page.Days.Count);
        Assert.Equal(["A", "B"], Assert.Single(Aired(page)).Airings.Select(c => c.Title));
    }

    [Fact]
    public async Task AWeekThatFails_CanBeTriedAgain()
    {
        _harness.Answer(CalendarPath, ScriptedSilo.Problem(503, "unavailable"), ScriptedSilo.Json(HttpStatusCode.OK, Week));

        var page = await LoadedAsync();
        Assert.Equal(LibraryLoadState.Error, page.State);

        await page.RetryCommand.ExecuteAsync(null);
        Assert.Equal(2, Aired(page).Count);
    }

    [Fact]
    public async Task Back_KeepsTheWeek_WhileTheSidebarReadsItAgain()
    {
        var page = await LoadedAsync();

        await page.ActivateAsync(isReturn: true);
        Assert.Single(_harness.Queries(CalendarPath));

        await page.ActivateAsync(isReturn: false);
        Assert.Equal(2, _harness.Queries(CalendarPath).Count);
    }

    [Fact]
    public async Task TheSidebar_OpensThisWeekOfEveryLibrary_ButKeepsThePreset()
    {
        await _sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        var page = await LoadedAsync();
        await page.NextWeekCommand.ExecuteAsync(null);
        page.SelectedLibrary = page.LibraryChoices[1];
        page.SelectedPreset = page.Presets.Single(p => p.Label == "Trending");
        // The scripted week is October's first; the next one has no airings of its own.
        await WaitUntilAsync(() => LastQuery.Contains("filter=trending&", StringComparison.Ordinal) && page.State == LibraryLoadState.Empty);
        int asked = _harness.Queries(CalendarPath).Count;

        await page.ActivateAsync(isReturn: false);

        Assert.Equal(asked + 1, _harness.Queries(CalendarPath).Count);
        Assert.StartsWith("start=2026-09-28&end=2026-10-04&filter=trending&timezone=", LastQuery, StringComparison.Ordinal);
        Assert.DoesNotContain("library_id", LastQuery, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BackAfterTheSidebarReadItsLibrariesAgain_KeepsTheLibrary()
    {
        await _sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        var page = await LoadedAsync();
        page.SelectedLibrary = page.LibraryChoices[1];
        await WaitUntilAsync(() => LastQuery.Contains("library_id=", StringComparison.Ordinal) && page.State == LibraryLoadState.Ready);
        int asked = _harness.Queries(CalendarPath).Count;
        int libraryReads = _harness.Count("api/v2/user/libraries");
        _harness.Clock.Advance(SidebarViewModel.StaleAfter);
        await WaitUntilAsync(() => _harness.Count("api/v2/user/libraries") == libraryReads + 1 && _sidebar.Libraries.Count == 3);

        await page.ActivateAsync(isReturn: true);

        Assert.Equal(page.LibraryChoices[1], page.SelectedLibrary);
        Assert.Equal(asked, _harness.Queries(CalendarPath).Count);
    }

    [Fact]
    public async Task AProfileThatHidesEveryLibrary_HasNoLibraryToPick()
    {
        await _sidebar.RefreshAsync(TestContext.Current.CancellationToken);
        var page = await LoadedAsync();
        page.SelectedLibrary = page.LibraryChoices[1];
        _harness.Answer(LibraryHarness.SettingsPath,
            """{ "items": [{ "key": "ui.disabled_library_ids", "value": [1, 2, 3] }, { "key": "ui.library_order", "value": null }], "revision": 2 }""");
        _harness.Clock.Advance(SidebarViewModel.StaleAfter);
        await WaitUntilAsync(() => _sidebar.Libraries.Count == 0);

        await page.ActivateAsync(isReturn: true);

        Assert.Empty(page.LibraryChoices);
        Assert.Equal("All Libraries", page.SelectedLibrary.Label);
    }

    [Fact]
    public async Task AnEarlierWeekAnsweringLate_LeavesTheNewerOneShown()
    {
        var release = new TaskCompletionSource();
        _harness.Answer(CalendarPath, LibraryHarness.Held(release, Week), ScriptedSilo.Json(HttpStatusCode.OK, NoEvents));
        var page = Create();
        var first = page.ActivateAsync(isReturn: false);

        page.SelectedPreset = page.Presets.Single(p => p.Label == "Trending");
        await WaitUntilAsync(() => page.State == LibraryLoadState.Empty);
        release.SetResult();
        await first;

        Assert.Equal(LibraryLoadState.Empty, page.State);
        Assert.Empty(page.Days);
        Assert.Equal("", page.Summary);
        Assert.Equal("Nothing trending this week.", page.EmptyText);
    }

    [Fact]
    public async Task TheDaysAndTimes_FollowTheViewersZone()
    {
        // Sunday 23:30 UTC is already Monday in Berlin, after the clocks went back.
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        var clock = new ZoneClock(new DateTimeOffset(2026, 10, 25, 23, 30, 0, TimeSpan.Zero), berlin);
        _harness.Answer(CalendarPath, """
            { "events": [ { "date": "2026-10-26", "items": [ { "content_id": "movie:m", "type": "movie", "title": "M", "air_date": "2026-10-26",
              "local_air_date": "2026-10-26", "air_at": "2026-10-26T19:00:00Z", "badges": [], "watched": false } ] } ] }
            """);
        var page = new CalendarViewModel(_harness.Session, new CalendarApi(_harness.Silo.Http), _sidebar, _harness.Navigation, clock,
            _harness.Logs.For<CalendarViewModel>());

        await page.ActivateAsync(isReturn: false);

        Assert.StartsWith("start=2026-10-26&end=2026-11-01&filter=following&timezone=Europe%2FBerlin", LastQuery, StringComparison.Ordinal);
        Assert.Equal("TODAY", page.Days[0].Badge);
        Assert.Equal(CalendarDayTime.Today, page.Days[0].When);
        Assert.Equal(DateText.Time(new DateTime(2026, 1, 1, 20, 0, 0)), page.Days[0].Airings[0].Time);
    }

    // Back on a week loaded yesterday: today moves on without reading the week again.
    [Fact]
    public async Task BackAfterMidnight_MovesTodayOn_WithoutReadingTheWeekAgain()
    {
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        var clock = new ZoneClock(new DateTimeOffset(2026, 10, 26, 10, 0, 0, TimeSpan.Zero), berlin);
        _harness.Answer(CalendarPath, """
            { "events": [ { "date": "2026-10-28", "items": [ { "content_id": "movie:m", "type": "movie", "title": "M", "air_date": "2026-10-28",
              "local_air_date": "2026-10-28", "air_at": "2026-10-28T19:00:00Z", "badges": [], "watched": false } ] } ] }
            """);
        var page = new CalendarViewModel(_harness.Session, new CalendarApi(_harness.Silo.Http), _sidebar, _harness.Navigation, clock,
            _harness.Logs.For<CalendarViewModel>());
        await page.ActivateAsync(isReturn: false);
        Assert.Equal(CalendarDayTime.Today, page.Days[0].When);
        int reads = _harness.Silo.Sent.Count(r => r.Uri.AbsolutePath.EndsWith(CalendarPath, StringComparison.Ordinal));

        clock.Now = new DateTimeOffset(2026, 10, 27, 10, 0, 0, TimeSpan.Zero);
        await page.ActivateAsync(isReturn: true);

        Assert.Equal([CalendarDayTime.Past, CalendarDayTime.Today, CalendarDayTime.Future], page.Days.Take(3).Select(d => d.When));
        Assert.Equal(reads, _harness.Silo.Sent.Count(r => r.Uri.AbsolutePath.EndsWith(CalendarPath, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(3, "Etc/GMT-3")]
    [InlineData(-5, "Etc/GMT+5")]
    [InlineData(0, "Etc/UTC")]
    public void AZoneWithoutAName_GoesByItsOffset(int hours, string name)
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Granary test zone", TimeSpan.FromHours(hours), "Test", "Test");

        Assert.Equal(name, CalendarText.IanaZone(zone, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void AZoneOffByHalfAnHour_IsLeftToTheServer()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Granary test zone", TimeSpan.FromMinutes(330), "Test", "Test");

        Assert.Null(CalendarText.IanaZone(zone, DateTimeOffset.UnixEpoch));
    }

    [Theory]
    [InlineData(2026, 10, 1, "Thursday, October 1st")]
    [InlineData(2026, 10, 2, "Friday, October 2nd")]
    [InlineData(2026, 10, 3, "Saturday, October 3rd")]
    [InlineData(2026, 10, 11, "Sunday, October 11th")]
    [InlineData(2026, 10, 12, "Monday, October 12th")]
    [InlineData(2026, 10, 13, "Tuesday, October 13th")]
    [InlineData(2026, 10, 21, "Wednesday, October 21st")]
    [InlineData(2026, 10, 22, "Thursday, October 22nd")]
    [InlineData(2026, 10, 23, "Friday, October 23rd")]
    [InlineData(2026, 10, 31, "Saturday, October 31st")]
    public void DayHeadings_TakeEnglishOrdinals(int year, int month, int day, string heading) =>
        Assert.Equal(heading, CalendarText.DayHeading(new DateOnly(year, month, day)));

    [Fact]
    public void ASunday_BelongsToTheWeekBefore() =>
        Assert.Equal(new DateOnly(2026, 9, 28), CalendarText.WeekStart(new DateOnly(2026, 10, 4)));

    [Fact]
    public void ASeasonWithoutAnEpisode_NamesTheSeason()
    {
        var airing = new CalendarEvent { Type = "season_premiere", SeasonNumber = 3, EpisodeTitle = "Return" };

        Assert.Equal("Season 3 · Return", CalendarText.Subtitle(airing));
        Assert.Equal("", CalendarText.Subtitle(new CalendarEvent { Type = "episode" }));
        Assert.Equal("FINALE", CalendarText.Badge(["finale", "season_premiere"]));
        Assert.Null(CalendarText.AirTime(new CalendarEvent(), TimeZoneInfo.Utc));
    }

    [Fact]
    public async Task TheApi_RefusesAWindowLongerThanTheServerAnswers()
    {
        var api = new CalendarApi(_harness.Silo.Http);
        var start = new DateOnly(2026, 10, 1);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            api.GetAsync(ScriptedSilo.Base, start, start.AddDays(31), cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>A clock standing still in a zone of the test's choosing.</summary>
    private sealed class ZoneClock(DateTimeOffset now, TimeZoneInfo zone) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;

        public override TimeZoneInfo LocalTimeZone => zone;
    }

    private static List<CalendarWeekDay> Aired(CalendarViewModel page) => [.. page.Days.Where(r => r.HasAirings)];

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        Assert.True(condition());
    }
}
