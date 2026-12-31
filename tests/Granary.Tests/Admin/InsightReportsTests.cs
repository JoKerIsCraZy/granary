using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class InsightReportsTests
{
    private const string Root = "api/v2/admin/insights/";
    private const string History = "api/v2/admin/playback-history";
    private const string Downloads = "api/v2/admin/media-transfers";
    private const string Jobs = "api/v2/admin/subtitle-jobs";
    private const string FirstPage = """{"items":[],"page":{"has_more":true,"next_cursor":"first"}}""";
    private const string NewPage = """{"items":[],"page":{"has_more":true,"next_cursor":"new"}}""";
    private const string LatePage = """{"items":[],"page":{"has_more":true,"next_cursor":"late"}}""";
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();
    private readonly BrowseFakeSilo _silo = new();
    private static readonly InsightFilters Filters = new("custom", "Europe/Berlin", "2026-01-01", "2026-01-30", "2", "4");

    private InsightReportsViewModel Create() => new(_session, new InsightReportsApi(_silo.Http), new AdminInsightsApi(_silo.Http),
        new AdminApi(_silo.Http), new AdminUsersApi(_silo.Http), new TestClock(AdminPayloads.Now));

    [Theory]
    [InlineData(InsightTab.Playback, "activity", true, true)]
    [InlineData(InsightTab.People, "people", true, false)]
    [InlineData(InsightTab.Devices, "devices", true, true)]
    [InlineData(InsightTab.Titles, "titles", true, true)]
    [InlineData(InsightTab.Library, "library", true, true)]
    [InlineData(InsightTab.Bandwidth, "bandwidth", false, false)]
    [InlineData(InsightTab.Ai, "ai", false, false)]
    public async Task OnlyTheVisibleFiltersGoToEachReport(InsightTab tab, string path, bool library, bool account)
    {
        _silo.Map(Root + path, """{ "summary": {}, "accounts": [] }""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(tab, Filters), refresh: true);
        var r = Assert.Single(_silo.To(Root + path));
        Assert.Equal(("1", "7"), (r.AsAccount, r.AsProfile));
        Assert.Equal("custom", r.Query("range"));
        Assert.Equal("2026-01-01", r.Query("from_date"));
        Assert.Equal("2026-01-30", r.Query("to_date"));
        Assert.Equal("true", r.Query("refresh"));
        Assert.Equal(library ? "2" : null, r.Query("library_id"));
        Assert.Equal(account ? "4" : null, r.Query("user_id"));
        Assert.NotEmpty(vm.Report.Sections);
        Assert.Empty(vm.Error);
    }

    [Fact]
    public async Task LateReplyFromAnEarlierTabCannotReplaceTheCurrentReport()
    {
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Root + "activity", (_, _) => reply.Task);
        _silo.Map(Root + "ai", """{"summary":{"requests":52}}""");
        var vm = Create();
        vm.Activate();
        var first = vm.LoadAsync(new(InsightTab.Playback, Filters));
        await vm.LoadAsync(new(InsightTab.Ai, Filters));
        reply.SetResult(BrowseFakeSilo.Json("""{"summary":{"plays":45}}"""));
        await first;
        Assert.Contains(vm.Report.Cards, card => card.Value == "52");
        Assert.Empty(vm.Error);
    }

    [Fact]
    public async Task PeoplePaginationRetainsQueryAndDoesNotLeakAcrossProfiles()
    {
        _silo.Map(Root + "people", """{"total_accounts":3,"accounts":[{"user_id":"2","username":"Alex"}]}""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.People, Filters, Search: "Alex"));
        Assert.True(vm.CanContinue);
        await vm.MoreAsync();
        var second = _silo.To(Root + "people")[1];
        Assert.Equal("1", second.Query("offset"));
        Assert.Equal("Alex", second.Query("search"));
        _session.ProfileId = "8";
        await vm.MoreAsync();
        Assert.Equal(2, _silo.To(Root + "people").Count);
        Assert.Empty(vm.Report.Sections);
        Assert.False(vm.CanContinue);
    }

    [Fact]
    public async Task TitleSortAndDetailsUseTheSameAccountScope()
    {
        _silo.Map(Root + "titles", """{"movies":[{"title":"Film","content_id":"film","plays":4,"viewers":3}]}""");
        _silo.Map(Root + "titles/film", """{"title":"Film","summary":{"plays":4}}""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Titles, Filters, Sort: "viewers"));
        var row = Assert.Single(vm.Report.Sections[0].Rows);
        Assert.Equal("Film", row.Label);
        var detail = await vm.DetailAsync(row.Link!);
        Assert.Equal("Film", detail.Title);
        Assert.Equal("viewers", Assert.Single(_silo.To(Root + "titles")).Query("sort"));
        Assert.Equal("4", Assert.Single(_silo.To(Root + "titles/film")).Query("user_id"));
    }

    [Fact]
    public async Task APersonCombinesMoviesAndShowsAndKeepsTheProfileWhenOpeningATitle()
    {
        _silo.Map(Root + "people", """{"accounts":[]}""");
        _silo.Map(Root + "activity", """
            {"summary":{"plays":4,"sessions":6,"direct_plays":3,"transcode_plays":1},"buckets":[]}
            """);
        _silo.Map(Root + "titles", """
            {"movies":[{"content_id":"m","title":"Movie","plays":2,"watch_seconds":10}],
             "shows":[{"content_id":"s","title":"Show","plays":2,"watch_seconds":50}]}
            """);
        _silo.Map(Root + "devices", """
            {"matrix":[{"client_name":"Silo","device_platform":"Windows","total_sessions":2,"direct_rate":0.5}]}
            """);
        _silo.Map("api/v2/admin/users/9/profiles", """{"items":[{"id":"other","name":"Other"}],"page":{"has_more":false}}""");
        _silo.Map(Root + "titles/s", """
            {"content_id":"s","kind":"series","title":"Show","from":"2026-01-01T00:00:00Z","to":"2026-01-31T00:00:00Z",
             "summary":{"plays":2,"sessions":3,"direct_plays":1,"completed_plays":1},
             "viewers":[{"user_id":"9","profile_id":"p","profile_name":"Alex","username":"alex","plays":2,
                         "last_episode":{"season_number":1,"episode_number":7,"title":"Seven"}}],
             "episodes":[{"content_id":"e","season_number":1,"episode_number":7,"title":"Seven","plays":2,"viewers":1}],
             "episodes_truncated":true}
            """);
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.People, Filters));
        var person = await vm.DetailAsync(new(UserId: "9", ProfileId: "p"));
        Assert.Equal(4, person.Cards.Length);
        Assert.Equal("75%", person.Cards[3].Value);
        Assert.Equal(["other", "p"], person.Scope!.Profiles.Select(p => p.Id));
        Assert.Equal(["Show", "Movie"], person.Sections[1].Rows.Select(r => r.Label));
        Assert.Contains("Windows", Assert.Single(person.Sections[2].Rows).Label, StringComparison.Ordinal);
        Assert.Equal("8", Assert.Single(_silo.To(Root + "titles")).Query("limit"));
        Assert.Equal("1", Assert.Single(_silo.To(Root + "devices")).Query("min_sessions"));
        var title = await vm.DetailAsync(person.Sections[1].Rows[0].Link!);
        Assert.Equal("s", title.Scope!.History.SeriesId);
        Assert.Null(title.Scope.History.MediaItemId);
        Assert.Equal("p", title.Scope.History.ProfileId);
        Assert.Equal("50%", title.Cards[3].Value);
        var viewer = Assert.Single(title.Sections[1].Rows);
        Assert.Contains("Seven", viewer.Detail, StringComparison.Ordinal);
        Assert.Equal(("9", "p"), (viewer.Link!.UserId, viewer.Link.ProfileId));
        Assert.NotEmpty(title.Sections[2].Footer!);
        foreach (var endpoint in new[] { "activity", "titles", "devices", "titles/s" })
        {
            var r = Assert.Single(_silo.To(Root + endpoint));
            Assert.Equal(("9", "p", "2"), (r.Query("user_id"), r.Query("profile_id"), r.Query("library_id")));
            Assert.Equal(("1", "7"), (r.AsAccount, r.AsProfile));
        }
    }

    [Fact]
    public async Task MovieUsesFurthestPositionAndTheMovieHistoryFilter()
    {
        _silo.Map(Root + "titles", "{}");
        _silo.Map(Root + "titles/movie", """
            {"title":"Film","kind":"movie","content_id":"movie","duration_seconds":3600,"summary":{"plays":1},
             "viewers":[{"profile_name":"Alex","plays":1,"furthest_position_seconds":300}],"viewers_truncated":true}
            """);
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Titles, Filters));
        var film = await vm.DetailAsync(new(TitleId: "movie"));
        Assert.Equal("movie", film.Scope!.History.MediaItemId);
        Assert.Equal("4", film.Scope.History.UserId);
        Assert.Null(film.Scope.History.SeriesId);
        Assert.Equal(2, film.Sections.Length);
        Assert.NotEmpty(film.Sections[1].Footer!);
        Assert.Contains(AdminText.Duration(300), Assert.Single(film.Sections[1].Rows).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheWeekStartsOnMondayAsInTheServersHeatmap()
    {
        _silo.Map(Root + "activity", """
            {"summary": {"plays": 4}, "heatmap": [{"day_of_week": 0, "hour": 9, "plays": 4}]}
            """);
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Playback, Filters));
        var grid = Assert.Single(vm.Report.Sections, section => section.Heatmap);
        Assert.Equal("Mon", grid.Rows[0].Label);
        Assert.Equal("4", grid.Rows[0].Cells[9]);
        Assert.Equal("Sun", grid.Rows[6].Label);
    }

    [Fact]
    public async Task AiAverageIncludesQuietDaysAndExcludesDaysBeforeTrackingAndTheExclusiveEnd()
    {
        _silo.Map(Root + "ai", """
            {"from": "2026-01-01T00:00:00Z", "to": "2026-01-05T00:00:00Z", "tracking_since": "2026-01-02",
             "summary": {"requests": 12}, "points": [{"date": "2026-01-03", "input_tokens": 100}]}
            """);
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Ai, Filters));
        Assert.StartsWith("4 ", vm.Report.Cards[1].Hint, StringComparison.Ordinal);
        var points = vm.Report.Sections[0].Plots![0].Points;
        Assert.Equal(["2026-01-02", "2026-01-03", "2026-01-04"], points.Select(p => p.Label));
        Assert.Equal([0d, 100d, 0d], points.Select(p => p.Values[0]));
    }

    [Fact]
    public async Task ANewDrillDown_DisplacesAnOlderDetailRead()
    {
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Root + "titles", "{}");
        _silo.Map(Root + "titles/first", (_, _) => held.Task);
        _silo.Map(Root + "titles/second", """{"title":"Second","summary":{"plays":4}}""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Titles, Filters));

        var old = vm.DetailAsync(new(TitleId: "first"));
        var current = await vm.DetailAsync(new(TitleId: "second"));
        held.SetResult(BrowseFakeSilo.Json("""{"title":"First","summary":{"plays":3}}"""));

        Assert.Equal("Second", current.Title);
        Assert.Same(InsightReport.Empty, await old);
    }

    [Fact]
    public async Task ReturningToAllProfiles_DiscardsThePendingProfile()
    {
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Root + "people", """{"accounts":[]}""");
        _silo.Map(Root + "activity", (_, _) => held.Task);
        _silo.Map(Root + "titles", "{}");
        _silo.Map(Root + "devices", "{}");
        _silo.Map("api/v2/admin/users/9/profiles", """{"items":[{"id":"p","name":"One"},{"id":"q","name":"Two"}]}""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.People, Filters));

        var old = vm.DetailAsync(new(UserId: "9", ProfileId: "p"));
        _silo.Map(Root + "activity", """{"summary":{"plays":4}}""");
        var all = await vm.DetailAsync(new(UserId: "9"));
        held.SetResult(BrowseFakeSilo.Json("""{"summary":{"plays":1}}"""));

        Assert.NotNull(all.Scope);
        Assert.Null(all.Scope.History.ProfileId);
        Assert.Equal(["p", null], _silo.To(Root + "activity").Select(r => r.Query("profile_id")));
        Assert.Same(InsightReport.Empty, await old);
    }

    [Fact]
    public async Task ClosingADialog_DropsAnInFlightTitleAndCancelsItsRead()
    {
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken read = default;
        _silo.Map(Root + "titles", "{}");
        _silo.Map(Root + "titles/film", (_, token) =>
        {
            read = token;
            return held.Task;
        });
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Titles, Filters));
        var loading = vm.DetailAsync(new(TitleId: "film"));

        vm.CloseDialog();
        held.SetResult(BrowseFakeSilo.Json("""{"title":"Film","summary":{"plays":1}}"""));
        Assert.Same(InsightReport.Empty, await loading);
        Assert.True(read.IsCancellationRequested);
        Assert.NotEmpty(vm.Report.Sections);
    }

    [Fact]
    public async Task MatrixDetailsKeepTheirOwnHistoryFiltersAcrossPages()
    {
        _silo.Map(Root + "devices", """
            {
              "summary":{}, "from":"2026-01-01T00:00:00Z", "to":"2026-02-01T00:00:00Z",
              "coverage":{"total_sessions":7,"route_facts_sessions":5},
              "codecs":["hevc","vp9"], "matrix":[{"client_name":"Player","device_platform":"Windows","total_sessions":7,
                "direct_rate":0.86,"cells":[{"source_video_codec":"hevc","sessions":5,"direct_rate":0.6,"transcode_sessions":2}]}],
              "adaptation_reasons":[{"reason":"hdr_tone_map","sessions":2,"share_of_adapted":0.25}],
              "subtitles":{"sessions":5,"subtitled_sessions":2,"languages":[{"key":"en","sessions":1}]},
              "audio":{"sessions":5,"decisions":[{"key":"direct","sessions":3}]}
            }
            """);
        _silo.Map(History, FirstPage);
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Devices, Filters));
        var matrix = Assert.Single(vm.Report.Sections, s => s.Matrix);
        var row = Assert.Single(matrix.Rows);
        Assert.Equal("HEVC", matrix.Headers![1]);
        Assert.Equal(["60%", "—", "86%"], row.Cells);
        Assert.Equal(["5", "", "7"], row.Counts!);
        Assert.Null(row.CellHistory![1]);
        Assert.NotEmpty(vm.Report.Notice!);
        Assert.Equal("25%", vm.Report.Sections[1].Rows[0].Cells[1]);
        Assert.Equal("50%", vm.Report.Sections[^2].Groups![0].Rows[0].Cells[1]);
        Assert.Equal(3, vm.Report.Sections[^1].Groups!.Length);
        await vm.HistoryAsync(filter: row.CellHistory[0]);
        await vm.HistoryAsync(true);
        await vm.HistoryAsync();
        var reads = _silo.To(History);
        Assert.Equal(3, reads.Count);
        Assert.All(reads.Take(2), request =>
        {
            Assert.Equal("hevc", request.Query("source_video_codec"));
            Assert.Equal("Windows", request.Query("device_platform"));
            Assert.Equal("Player", request.Query("client_name"));
            Assert.Equal("2", request.Query("library_id"));
            Assert.Equal("4", request.Query("user_id"));
            Assert.StartsWith("2026-01-01", request.Query("started_after"), StringComparison.Ordinal);
            Assert.StartsWith("2026-02-01", request.Query("started_before"), StringComparison.Ordinal);
        });
        Assert.Null(reads[2].Query("source_video_codec"));
        Assert.Null(reads[2].Query("user_id"));
    }

    [Fact]
    public async Task History_ShowsTheAppsBuildAndSiloDirect_AndCanAskForThatAlone()
    {
        _silo.Map(History, """
            {"items":[
              {"media_title":"Film","username":"alex","play_method":"direct_play","device_platform":"iOS","client_name":"Silo for iOS",
               "client_version":"1.3.0","client_build":"31","media_transport":"direct","started_at":"2026-01-02T00:30:00Z"},
              {"media_title":"Show","username":"kim","play_method":"transcode","device_platform":"Web","started_at":"2026-01-02T00:30:00Z"}]}
            """);
        var vm = Create();
        vm.Activate();

        var rows = Assert.Single((await vm.HistoryAsync(filter: new(null, null, null, "4", SiloDirect: true))).Sections).Rows;

        var client = rows[0].Stacked![1]!;
        Assert.Equal("Silo for iOS", client.Main);
        Assert.Equal(["iOS · 1.3.0 (31)"], client.Details);
        Assert.Equal("Silo Direct", rows[0].Stacked![2]!.Badge);
        Assert.Equal(rows[0].Cells[2], rows[0].Stacked![2]!.Main);
        Assert.Equal((AdminText.None, "Web"), (rows[1].Stacked![1]!.Main, Assert.Single(rows[1].Stacked![1]!.Details)));
        Assert.Null(rows[1].Stacked![2]);
        var read = Assert.Single(_silo.To(History));
        Assert.Equal(("direct", "4"), (read.Query("media_transport"), read.Query("user_id")));
        await vm.HistoryAsync();
        Assert.Null(_silo.To(History)[1].Query("media_transport"));
    }

    [Fact]
    public async Task DevicesListsAnAppsBuildWithItsVersion()
    {
        _silo.Map(Root + "devices", """
            {"summary":{},"client_versions":[{"client_name":"Silo for iOS","device_platform":"iOS","client_version":"1.3.0","client_build":"31","sessions":4}]}
            """);
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Devices, Filters));

        Assert.Contains(vm.Report.Sections, section => section.Rows.Any(row => row.Cells.FirstOrDefault() == "1.3.0 (31)"));
    }

    [Theory]
    [InlineData("""{"available":true,"allowed":true,"problems":true,"downloads":true}""", true)]
    [InlineData("""{"available":true,"allowed":false,"problems":true,"downloads":true}""", false)]
    [InlineData("""{"available":true,"allowed":true,"problems":true}""", false)]
    public async Task TheDownloadsTab_NeedsAServerThatRecordsThem(string capabilities, bool shows)
    {
        _silo.Map(Root + "capabilities", capabilities);
        _silo.Map("api/v2/libraries", """{"items":[]}""");
        _silo.Map("api/v2/admin/users", """{"items":[]}""");
        var vm = Create();
        vm.Activate();
        await vm.OptionsAsync();

        Assert.Equal(shows, vm.HasDownloads);
        vm.Deactivate();
        Assert.False(vm.HasDownloads);
    }

    [Fact]
    public async Task Downloads_TellWhatWasSent_ToWhom_AndHowFast()
    {
        _silo.Map(Downloads, """
            {"items":[
              {"id":"1","kind":"managed_download","active":false,"at_playback_speed":true,"bytes_sent":4200000000,"client_ip":"10.0.0.7",
               "client_name":"Silo for iOS","client_version":"1.3.0","user_agent":"Silo/31","file_size":8400000000,"media_file_id":"77",
               "media_title":"Secrets","series_title":"Dark","playback_pace":0.94,"request_count":12,"started_at":"2026-01-02T12:00:00Z",
               "last_byte_at":"2026-01-02T12:41:05Z","ended_at":"2026-01-02T12:41:05Z","user_id":"4","username":"alex","open_requests":0},
              {"id":"2","kind":"torrent","active":true,"at_playback_speed":false,"bytes_sent":512,"client_ip":"","client_name":"",
               "client_version":"9","user_agent":"curl/8","file_size":null,"media_file_id":"78","media_title":"","series_title":"",
               "playback_pace":null,"request_count":1,"started_at":"2026-01-02T12:00:00Z","last_byte_at":null,"ended_at":null,
               "user_id":"5","username":"","open_requests":1},
              {"id":"3","kind":"direct_download","active":false,"at_playback_speed":false,"bytes_sent":0,"file_size":100,"media_file_id":"79",
               "media_title":"Film","playback_pace":23.6,"request_count":2,"started_at":"2026-01-02T12:00:00Z","last_byte_at":null,
               "user_id":"5","username":"kim"}],
             "page":{"has_more":false}}
            """);
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Downloads, Filters), refresh: true);

        var section = Assert.Single(vm.Report.Sections);
        Assert.True(section.Downloads);
        Assert.Equal(["Started", "File", "Account", "App", "Sent", "Speed"], section.Headers!);
        var first = section.Rows[0].Stacked!;
        // Noon in UTC is one o'clock in the filter's zone, Berlin.
        Assert.Contains("1:00:00", first[0]!.Main, StringComparison.Ordinal);
        Assert.Equal(["41m 5s"], first[0]!.Details);
        Assert.Null(first[0]!.Badge);
        Assert.Equal("Dark", first[1]!.Main);
        Assert.Equal(["Secrets", "Silo app download"], first[1]!.Details);
        Assert.Equal(("alex", "10.0.0.7"), (first[2]!.Main, Assert.Single(first[2]!.Details)));
        Assert.Equal("Silo for iOS", first[3]!.Main);
        Assert.Equal(["1.3.0", "Silo/31"], first[3]!.Details);
        Assert.Equal(("4.2 GB (8.4 GB file)", "12 requests"), (first[4]!.Main, Assert.Single(first[4]!.Details)));
        Assert.Equal(("0.9× playback speed", "At playback speed"), (first[5]!.Main, first[5]!.Badge));

        var second = section.Rows[1].Stacked!;
        Assert.Equal("Active", second[0]!.Badge);
        Assert.Empty(second[0]!.Details);
        Assert.Equal(("File #78", "Other file request"), (second[1]!.Main, Assert.Single(second[1]!.Details)));
        Assert.Equal(AdminText.None, second[2]!.Main);
        Assert.Empty(second[2]!.Details);
        Assert.Equal("curl/8", second[3]!.Main);
        Assert.Empty(second[3]!.Details);
        Assert.Equal(("512 B", "1 request"), (second[4]!.Main, Assert.Single(second[4]!.Details)));
        Assert.Equal((AdminText.None, null), (second[5]!.Main, second[5]!.Badge));

        var third = section.Rows[2].Stacked!;
        Assert.Equal(["0m"], third[0]!.Details);
        Assert.Equal("Film", third[1]!.Main);
        Assert.Equal("Unknown app", third[3]!.Main);
        Assert.Equal("24× playback speed", third[5]!.Main);

        // The account and the days count, a library does not, and the server caches nothing to refresh.
        var read = Assert.Single(_silo.To(Downloads));
        Assert.Equal(("1", "7"), (read.AsAccount, read.AsProfile));
        Assert.Equal(("custom", "Europe/Berlin", "2026-01-01", "2026-01-30"),
            (read.Query("range"), read.Query("tz"), read.Query("from_date"), read.Query("to_date")));
        Assert.Equal(("4", "50"), (read.Query("user_id"), read.Query("limit")));
        foreach (string name in new[] { "library_id", "refresh", "active", "at_playback_speed", "cursor" })
        {
            Assert.Null(read.Query(name));
        }
        Assert.False(vm.CanContinue);
    }

    [Theory]
    [InlineData(InsightDownloadsView.All, null, null, "No downloads in this period")]
    [InlineData(InsightDownloadsView.Active, "true", null, "No matching downloads in this period")]
    [InlineData(InsightDownloadsView.PlaybackSpeed, null, "true", "No matching downloads in this period")]
    public async Task ADownloadsView_AsksForItsOwn_AndAnEmptyOneSaysSo(InsightDownloadsView view, string? active, string? speed, string empty)
    {
        _silo.Map(Downloads, """{"items":[]}""");
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Downloads, Filters with { UserId = null }, Downloads: view));

        var read = Assert.Single(_silo.To(Downloads));
        Assert.Equal((active, speed), (read.Query("active"), read.Query("at_playback_speed")));
        Assert.Equal(empty, Assert.Single(vm.Report.Sections).Empty);
        await vm.LoadAsync(new(InsightTab.Downloads, Filters, Downloads: view));
        Assert.Equal("No matching downloads in this period", Assert.Single(vm.Report.Sections).Empty);
    }

    [Fact]
    public async Task MoreDownloads_FollowTheOnesShown_AndAFailedPageCanBeTriedAgain()
    {
        static string Of(string title, string page) =>
            $$"""{"items":[{"id":"{{title}}","media_title":"{{title}}","started_at":"2026-01-02T12:00:00Z"}],"page":{{page}}}""";
        _silo.Map(Downloads, Of("One", """{"has_more":true,"next_cursor":"a+b"}"""));
        var vm = Create();
        vm.Activate();
        await vm.LoadAsync(new(InsightTab.Downloads, Filters, Downloads: InsightDownloadsView.Active));
        Assert.True(vm.CanContinue);

        _silo.Map(Downloads, _ => BrowseFakeSilo.Problem(503, "unavailable"));
        await vm.MoreAsync();
        Assert.NotEmpty(vm.Error);
        Assert.Equal(["One"], vm.Report.Sections[0].Rows.Select(row => row.Label));
        Assert.True(vm.CanContinue);

        _silo.Map(Downloads, Of("Two", """{"has_more":false}"""));
        await vm.MoreAsync();
        Assert.Empty(vm.Error);
        Assert.Equal(["One", "Two"], vm.Report.Sections[0].Rows.Select(row => row.Label));
        Assert.False(vm.CanContinue);
        Assert.Equal([null, "a+b", "a+b"], _silo.To(Downloads).Select(read => read.Query("cursor")));
        Assert.All(_silo.To(Downloads), read => Assert.Equal("true", read.Query("active")));

        // Another view starts from its own first page.
        await vm.LoadAsync(new(InsightTab.Downloads, Filters));
        Assert.Null(_silo.To(Downloads)[^1].Query("cursor"));
        Assert.Equal(["Two"], vm.Report.Sections[0].Rows.Select(row => row.Label));
    }

    [Fact]
    public async Task History_LabelsTheStartTime()
    {
        _silo.Map(History, """{"items":[{"media_title":"Film","started_at":"2026-01-02T00:30:00Z"}]}""");
        var vm = Create();
        vm.Activate();
        var section = Assert.Single((await vm.HistoryAsync()).Sections);
        Assert.Equal("Started", section.Headers![^1]);
        Assert.NotEmpty(Assert.Single(section.Rows).Cells[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReopeningHistory_DiscardsThePreviousDialogsContinuation(bool closeFirst)
    {
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(History, FirstPage);
        var vm = Create();
        vm.Activate();
        await vm.HistoryAsync();
        _silo.Map(History, (_, _) => held.Task);
        var old = vm.HistoryAsync(true);
        if (closeFirst)
        {
            vm.CloseDialog();
            Assert.False(vm.HasMoreHistory);
            Assert.Same(InsightReport.Empty, await vm.HistoryAsync(true));
        }
        _silo.Map(History, NewPage);
        await vm.HistoryAsync();
        held.SetResult(BrowseFakeSilo.Json(LatePage));
        var late = await old;

        await vm.HistoryAsync(true);
        Assert.Equal([null, "first", null, "new"], _silo.To(History).Select(r => r.Query("cursor")));
        Assert.Same(InsightReport.Empty, late);
        Assert.False(vm.HasMoreHistory);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefreshingJobs_DiscardsThePreviousContinuation(bool clearFirst)
    {
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.Map(Jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(Jobs, FirstPage);
        var vm = Create();
        vm.Activate();
        await vm.JobsAsync();
        _silo.Map(Jobs, (_, _) => held.Task);
        var old = vm.JobsAsync(true);
        if (clearFirst)
        {
            vm.ClearReport();
            Assert.False(vm.HasMoreJobs);
            Assert.Null(await vm.JobsAsync(true));
        }
        _silo.Map(Jobs, NewPage);
        await vm.JobsAsync();
        held.SetResult(BrowseFakeSilo.Json(LatePage));
        var late = await old;

        await vm.JobsAsync(true);
        Assert.Equal([null, "first", null, "new"], _silo.To(Jobs).Select(r => r.Query("cursor")));
        Assert.Null(late);
        Assert.False(vm.HasMoreJobs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InitialJobsFailure_IsDistinctFromAnUnavailableQueueAndCanRecover(bool capabilities)
    {
        _silo.Map(Jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(capabilities ? Jobs + "/capabilities" : Jobs, _ => BrowseFakeSilo.Problem(503, "unavailable"));
        var vm = Create();
        vm.Activate();

        var failure = await Assert.ThrowsAsync<SiloApiException>(() => vm.JobsAsync());
        Assert.Equal(503, failure.Status);
        Assert.False(vm.HasMoreJobs);
        _silo.Map(Jobs + "/capabilities", _ => BrowseFakeSilo.Problem(404, "not_found"));
        Assert.Null(await vm.JobsAsync());
        _silo.Map(Jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(Jobs, FirstPage);
        Assert.NotNull(await vm.JobsAsync());
        Assert.True(vm.HasMoreJobs);
    }

    [Fact]
    public async Task FailedJobsContinuation_RetriesTheSamePage()
    {
        _silo.Map(Jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(Jobs, FirstPage);
        var vm = Create();
        vm.Activate();
        await vm.JobsAsync();
        _silo.Map(Jobs, _ => BrowseFakeSilo.Problem(500, "internal"));
        await Assert.ThrowsAsync<SiloApiException>(() => vm.JobsAsync(true));
        Assert.True(vm.HasMoreJobs);

        _silo.Map(Jobs, """{"items":[{"title":"Second page"}]}""");
        Assert.Equal("Second page", Assert.Single((await vm.JobsAsync(true))!.Rows).Label);
        Assert.Equal([null, "first", "first"], _silo.To(Jobs).Select(r => r.Query("cursor")));
        Assert.False(vm.HasMoreJobs);
    }

    [Fact]
    public async Task JobsBackReadsThePreviousCursorAndDoesNotAdvanceOnError()
    {
        _silo.Map(Jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(Jobs, FirstPage);
        var vm = Create();
        vm.Activate();
        await vm.JobsAsync();
        Assert.False(vm.HasPreviousJobs);
        _silo.Map(Jobs, NewPage);
        await vm.JobsAsync(true);
        Assert.True(vm.HasPreviousJobs);
        _silo.Map(Jobs, _ => BrowseFakeSilo.Problem(500, "internal"));
        await Assert.ThrowsAsync<SiloApiException>(() => vm.JobsAsync(back: true));
        Assert.True(vm.HasPreviousJobs);
        _silo.Map(Jobs, FirstPage);
        Assert.NotNull(await vm.JobsAsync(back: true));
        Assert.False(vm.HasPreviousJobs);
        Assert.True(vm.HasMoreJobs);
        Assert.Equal([null, "first", null, null], _silo.To(Jobs).Select(r => r.Query("cursor")));
    }

    [Fact]
    public async Task OnlyCurrentPendingAndRunningSubtitleJobsCanBeCancelled()
    {
        const string id = "9007199254740993";
        const string cancel = Jobs + "/" + id + "/cancel";
        _silo.Map(Jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(Jobs, """
            {"total":3,"items":[
                {"id":"9007199254740993","title":"Example","requester":"alex","kind":"translate","status":"running","progress":0.5},
                {"id":"42","title":"Done","status":"completed","progress":1},
                {"id":"43","title":"Waiting","status":"pending","progress":0}]}
            """);
        _silo.Map(cancel, "{}");
        var vm = Create();
        vm.Activate();
        var rows = (await vm.JobsAsync())!.Rows;
        Assert.Equal(id, rows[0].JobId);
        Assert.Equal(0.5, rows[0].Amount);
        Assert.Contains("Requested by alex", rows[0].Detail, StringComparison.Ordinal);
        Assert.Null(rows[1].JobId);
        Assert.Null(rows[1].Amount);
        Assert.Equal("43", rows[2].JobId);
        Assert.False(await vm.CancelJobAsync("42"));
        Assert.True(await vm.CancelJobAsync(id));
        Assert.False(await vm.CancelJobAsync(id));
        Assert.Equal(HttpMethod.Post, Assert.Single(_silo.To(cancel)).Method);
        _session.ProfileId = "8";
        Assert.False(await vm.CancelJobAsync("43"));
        Assert.Empty(_silo.To(Jobs + "/43/cancel"));
    }

    [Fact]
    public async Task OptionalJobsWaitForAnAvailableCapabilityAndFollowTheSelectedPeriod()
    {
        const string jobs = "api/v2/admin/subtitle-jobs";
        _silo.Map(jobs + "/capabilities", """{"available":true,"allowed":false,"state":"denied"}""");
        var vm = Create();
        vm.Activate();
        Assert.Null(await vm.JobsAsync());
        Assert.Empty(_silo.To(jobs));
        _silo.Map(jobs + "/capabilities", """{"available":true,"allowed":true,"state":"available"}""");
        _silo.Map(jobs, """{"total":1,"items":[{"title":"Example","progress":0.5}]}""");
        _silo.Map(jobs + "/history", """{"completed":3,"failed":1,"recent":[{"title":"Example"}]}""");
        Assert.Equal("Example", Assert.Single((await vm.JobsAsync())!.Rows).Label);
        Assert.Single((await vm.RecentAsync("week"))!.Rows);
        Assert.Equal("week", Assert.Single(_silo.To(jobs + "/history")).Query("period"));
    }
}
