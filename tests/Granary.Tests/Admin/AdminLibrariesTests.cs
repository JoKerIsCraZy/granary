using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class AdminLibrariesTests
{
    private const string Root = "api/v2/libraries";
    private const string Library = Root + "/1";
    private const string Jobs = "api/v2/admin/jobs";
    private const string Browse = "api/v2/admin/filesystem/browse";
    private const string Scan = "api/v2/scan";
    private const string ScanAll = "api/v2/admin/tasks/scan_libraries/run";
    private const string First = """
        {"id":"1","name":"Cinema","paths":["/films"],"type":"movies","enabled":true,"sort_order":0,"metadata_language":"de",
         "realtime_monitoring":true,"trailer_kinds":["trailer"],"trickplay_enabled":false,"trickplay_generate":true}
        """;
    private const string Second = """
        {"id":"2","name":"Series","type":"series","sort_order":1,"enabled":false,"paths":["/tv"],"scan_warning_code":"dead_root"}
        """;
    private const string List = $$$"""{"items":[{{{Second}}},{{{First}}}]}""";
    private const string Empty = """{"items":[],"page":{"has_more":false},"total":0}""";
    private const string Refresh = """
        {"id":"a+7","library_id":"1","kind":"library_refresh","state":"running","terminal":false,"cancelable":true,
         "progress":{"current":5,"total":100}}
        """;
    private readonly BrowseFakeSilo _server = new();
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();

    public AdminLibrariesTests()
    {
        _server.Map(Root, List);
        _server.Map(Root + "/capabilities", """{"allowed":true,"state":"available","realtime_monitoring":true,"trickplay":true,"trickplay_supported":true,"box_sets":true,"ignore_unmatched":true,"episode_ordering":true}""");
        _server.Map(Root + "/realtime-monitoring", """{"server_enabled":true,"libraries":[{"library_id":"1","state":"monitoring","directories":7}]}""");
        _server.Map("api/v2/admin/trickplay/libraries", """{"items":[{"library_id":"1","ready":4,"pending":1}]}""");
        _server.Map(Jobs, Empty);
        foreach (string suffix in new[] { "unmatched-items", "metadata-match-queue", "skipped-roots", "stale-ids", "roots", "unlinked-episode-files" })
        {
            _server.Map(Root + "/" + suffix, Empty);
        }
    }

    private async Task<AdminLibrariesViewModel> OpenAsync()
    {
        var vm = new AdminLibrariesViewModel(_session, new ImmediateDispatcher(), new AdminLibrariesApi(_server.Http));
        await vm.ActivateAsync();
        return vm;
    }

    private static void Once(HttpRequestMessage r) =>
        Assert.True(r.Options.TryGetValue(SiloRequestOptions.SingleAttempt, out bool once) && once);

    [Fact]
    public async Task DirectoryOrdersLibrariesAndJoinsOperationalDataById()
    {
        var vm = await OpenAsync();
        Assert.Equal(["1", "2"], vm.Libraries.Select(l => l.Id));
        Assert.All(_server.Requests, req => Assert.Equal(("1", "7"), (req.AsAccount, req.AsProfile)));
        Assert.Equal("monitoring", vm.Monitor("1")?.State);
        Assert.Equal(4, vm.Previews("1")?.Ready);
        Assert.Null(vm.Previews("2"));
        Assert.Equal("library_refresh", Assert.Single(_server.To(Jobs)).Query("kind"));
    }

    [Fact]
    public async Task UnknownAndTruncatedScanSnapshotsNeverEnableDuplicateStarts()
    {
        var vm = await OpenAsync();
        vm.ApplyScans(null);
        Assert.False(vm.ScansComplete);
        await vm.ScanAsync(vm.Libraries[0], cancel: false);
        await vm.ScanAllAsync();
        vm.ApplyScans([new() { Id = "r", LibraryId = 2, Status = "running" }], mayBeMore: true);
        await vm.ScanAsync(vm.Libraries[0], cancel: false);
        await vm.ScanAllAsync();
        Assert.Empty(_server.To(Scan));
        Assert.Empty(_server.To(ScanAll));
        Assert.Single(vm.ScansFor("2"));
        vm.ApplyScans([]);
        Assert.True(vm.ScansComplete);
    }

    [Fact]
    public async Task ScanEndRemainsPendingUntilTheDirectoryIsRead()
    {
        var vm = await OpenAsync();
        vm.ApplyScans([new() { Id = "r", LibraryId = 1, Status = "running" }]);
        vm.ApplyScans(null);
        Assert.False(vm.DirectoryStale);
        vm.ApplyScans([]);
        vm.ApplyScans([]);
        Assert.True(vm.DirectoryStale);
        await vm.RefreshAsync();
        Assert.False(vm.DirectoryStale);
        Assert.Equal(2, _server.To(Root).Count());
    }

    [Fact]
    public void NoteOnlyOverridesDoNotAcquireAnyInferredFields()
    {
        var item = new CatalogIssue
        {
            InferredType = "movie", Title = "Cinema", Year = 2010, TmdbId = "42", TvdbId = "32", ImdbId = "tt77",
        };
        var inferred = AdminLibrariesViewModel.OverrideDraft(item);
        Assert.Equal(new LibraryRootOverride("movie", "Cinema", 2010, "42", "32", "tt77"), inferred);
        var active = new LibraryRootOverride(Note: "only the note");
        Assert.Equal(active, AdminLibrariesViewModel.OverrideDraft(item with { ActiveOverride = active }));
    }

    [Fact]
    public async Task FirstReadyNotificationDoesNotClaimThatAnUnreadDirectoryIsEmpty()
    {
        var vm = new AdminLibrariesViewModel(_session, new ImmediateDispatcher(), new AdminLibrariesApi(_server.Http));
        var emptyStates = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.Ready) && vm.Ready)
            {
                emptyStates.Add(vm.DirectoryLoaded && vm.Libraries.Count == 0);
            }
        };
        await vm.ActivateAsync();
        Assert.True(vm.DirectoryLoaded);
        Assert.DoesNotContain(true, emptyStates);
        vm.Deactivate();
        Assert.False(vm.DirectoryLoaded);
    }

    [Fact]
    public async Task PollingDoesNotTurnAnUnsupportedJobListIntoAnError()
    {
        _server.Map(Jobs, _ => BrowseFakeSilo.Problem(404, "not_found"));
        var vm = await OpenAsync();
        await vm.PollJobsAsync();
        Assert.False(vm.JobsAvailable);
        Assert.False(vm.IsError);
        Assert.True(vm.Ready);
        Assert.Single(_server.To(Jobs));
        Assert.Equal(2, vm.Libraries.Count);
    }

    [Fact]
    public async Task FirstJobReadRecoversOnTheNextPollAfterTemporaryUnavailability()
    {
        _server.Map(Jobs, _ => BrowseFakeSilo.Problem(503, "unavailable"));
        var vm = await OpenAsync();
        Assert.False(vm.JobsAvailable);
        Assert.False(vm.IsError);
        _server.Map(Jobs, $$$"""{"items":[{{{Refresh}}}]}""");
        await vm.PollJobsAsync();
        Assert.True(vm.JobsAvailable);
        Assert.Equal("a+7", vm.ActiveJob("1")?.Id);
        Assert.False(vm.IsError);
    }

    [Fact]
    public async Task PollingReconcilesOlderActiveJobsWithoutDroppingHistory()
    {
        const string recent = """
            {"items":[{"id":"recent","kind":"library_refresh","state":"succeeded","terminal":true}],
            "page":{"has_more":true,"next_cursor":"c1"}}
            """;
        _server.Map(Jobs, recent);
        var vm = await OpenAsync();
        _server.Map(Jobs, $$$"""
            {"items":[{{{Refresh}}},{"id":"old","kind":"library_refresh","state":"succeeded","terminal":true}],
            "page":{"has_more":true,"next_cursor":"c2"}}
            """);
        await vm.MoreJobsAsync();
        Assert.NotNull(vm.ActiveJob("1"));
        _server.Map(Jobs, recent);
        _server.Map(Jobs + "/a+7", """{"id":"a+7","kind":"library_refresh","state":"succeeded","terminal":true}""");
        await vm.PollJobsAsync();
        Assert.False(vm.IsError);
        Assert.Null(vm.ActiveJob("1"));
        Assert.Equal(["recent", "a+7", "old"], vm.Jobs.Select(job => job.Id));
        Assert.Equal("1", vm.Jobs[1].Owner);
        Assert.True(vm.MoreJobs);
        _server.Map(Jobs, Empty);
        await vm.MoreJobsAsync();
        Assert.Equal("c2", _server.To(Jobs).Last().Query("cursor"));
        Assert.False(vm.MoreJobs);
    }

    [Fact]
    public async Task PollingRechecksPermissionsWhenAJobEndpointIsWithdrawn()
    {
        var vm = await OpenAsync();
        _server.Map(Jobs, _ => BrowseFakeSilo.Problem(403, "forbidden"));
        await vm.PollJobsAsync();
        Assert.False(vm.Active);
        Assert.Empty(vm.Libraries);
    }

    [Fact]
    public async Task ScanStartStopAndScanAllHaveDistinctRoutesAndDoNotReplay()
    {
        _server.Map(Scan, r =>
        {
            Once(r);
            return BrowseFakeSilo.Json("""{"library_id":"1","mode":"library","status":"accepted"}""");
        });
        _server.Map(Scan + "/cancel", r =>
        {
            Once(r);
            return BrowseFakeSilo.Json("""{"library_id":"1","cancelled":1}""");
        });
        _server.Map(ScanAll, r =>
        {
            Once(r);
            return BrowseFakeSilo.Json("""{"key":"scan_libraries","state":"running"}""");
        });
        var vm = await OpenAsync();
        vm.ApplyScans([]);
        await vm.ScanAsync(vm.Libraries[0], cancel: false);
        Assert.False(vm.IsError);
        Assert.Equal("""{"library_id":"1"}""", Assert.Single(_server.To(Scan)).Body);
        vm.ApplyScans([new() { Id = "r", LibraryId = 1, Status = "running", Result = new() { FilesProcessed = 5, TotalFiles = 100 } }]);
        Assert.Equal(5d, AdminLibrariesViewModel.Percent(Assert.Single(vm.Scans)));
        await vm.ScanAsync(vm.Libraries[0], cancel: true);
        Assert.Equal("""{"library_id":"1"}""", Assert.Single(_server.To(Scan + "/cancel")).Body);
        await vm.ScanAllAsync();
        Assert.Equal(HttpMethod.Post, Assert.Single(_server.To(ScanAll)).Method);
    }

    [Fact]
    public async Task ReorderSendsAllStringIdsAndZeroBasedPositions()
    {
        var vm = await OpenAsync();
        _server.Map(Root + "/reorder", r =>
        {
            Once(r);
            return BrowseFakeSilo.NoContent();
        });
        await vm.MoveAsync(vm.Libraries[1], 0);
        var move = Assert.Single(_server.To(Root + "/reorder"));
        using var body = JsonDocument.Parse(move.Body!);
        Assert.Equal("""[{"id":"2","position":0},{"id":"1","position":1}]""", body.RootElement.GetProperty("entries").GetRawText());
        Assert.Equal(["2", "1"], vm.Libraries.Select(l => l.Id));
        await vm.MoveAsync(vm.Libraries[0], -1);
        Assert.Single(_server.To(Root + "/reorder"));
    }

    [Fact]
    public async Task FailedReorderingLeavesTheLastServerOrderIntact()
    {
        var vm = await OpenAsync();
        _server.Map(Root + "/reorder", _ => BrowseFakeSilo.Problem(400, "invalid_request"));
        await vm.MoveAsync(vm.Libraries[1], 0);
        Assert.Equal(["1", "2"], vm.Libraries.Select(l => l.Id));
        Assert.True(vm.IsError);
    }

    [Theory]
    [InlineData("quick")]
    [InlineData("full")]
    public async Task MetadataModesNeverUseTheScanner(string mode)
    {
        var vm = await OpenAsync();
        _server.Map(Library + "/refresh-metadata", r =>
        {
            Once(r);
            return BrowseFakeSilo.Json(Refresh);
        });
        await vm.RefreshMetadataAsync(vm.Libraries[0], mode);
        Assert.Equal("{\"mode\":\"" + mode + "\"}", Assert.Single(_server.To(Library + "/refresh-metadata")).Body);
        Assert.Empty(_server.To(Scan));
    }

    [Fact]
    public async Task EmptyRootCleanupNeedsTheCurrentGuardWarning()
    {
        var vm = await OpenAsync();
        string path = Root + "/2/confirm-empty-root-cleanup";
        _server.Map(path, r =>
        {
            Once(r);
            return BrowseFakeSilo.Json("""{"status":"confirmed"}""");
        });
        await vm.ConfirmCleanupAsync(vm.Libraries[0]);
        Assert.DoesNotContain(_server.Requests, r => r.Method == HttpMethod.Post);
        var stale = vm.Libraries[1];
        await vm.RefreshAsync();
        await vm.ConfirmCleanupAsync(stale);
        Assert.Empty(_server.To(path));
        await vm.ConfirmCleanupAsync(vm.Libraries[1]);
        Assert.Single(_server.To(path));
    }

    [Fact]
    public async Task MismatchedMountCheckCannotBecomeTheCurrentResult()
    {
        _server.Map(Library + "/check-mount", """{"library_id":"2","healthy":true,"roots":[]}""");
        var vm = await OpenAsync();
        await vm.CheckMountAsync(vm.Libraries[0]);
        Assert.Null(vm.Mount);
        Assert.True(vm.IsError);
    }

    [Fact]
    public async Task ChangingTheAdministratorInvalidatesPendingDelete()
    {
        var vm = await OpenAsync();
        var row = vm.Libraries[0];
        _session.Account = null;
        await vm.DeleteAsync(row);
        Assert.False(vm.Active);
        Assert.Empty(vm.Libraries);
        Assert.DoesNotContain(_server.Requests, r => r.Method == HttpMethod.Delete);
    }

    [Fact]
    public async Task CreateOmitsUpdateFlagsAndMovieSettingsOnABookLibrary()
    {
        var vm = await OpenAsync();
        _server.Map(Root, r =>
        {
            if (r.Method == HttpMethod.Get)
            {
                return BrowseFakeSilo.Json(List);
            }
            Once(r);
            return BrowseFakeSilo.Json("""{"id":"3","name":"Books","type":"ebooks","paths":["/books"]}""");
        });
        var input = LibraryDraft.From(null);
        input.Name = " Books ";
        input.Paths = [" ", "/books", "/books"];
        input.Type = "ebooks";
        input.AutoTranslateMetadata = true;
        input.BoxSetsEnabled = true;
        await vm.SaveAsync(null, input);
        Assert.False(vm.IsError);
        using var doc = JsonDocument.Parse(Assert.Single(_server.To(Root), r => r.Method == HttpMethod.Post).Body!);
        var body = doc.RootElement;
        Assert.Equal("Books", body.GetProperty("name").GetString());
        Assert.Equal("""["/books"]""", body.GetProperty("paths").GetRawText());
        Assert.Empty(body.GetProperty("trailer_kinds").EnumerateArray());
        Assert.False(body.GetProperty("chapter_thumbnails_enabled").GetBoolean());
        Assert.False(body.TryGetProperty("enabled", out _));
        Assert.False(body.TryGetProperty("auto_translate_metadata", out _));
        Assert.False(body.TryGetProperty("box_sets_enabled", out _));
        Assert.False(body.TryGetProperty("episode_order_provider", out _));
    }

    [Fact]
    public async Task UpdateDoesNotSendUnchangedOptionalFields()
    {
        var vm = await OpenAsync();
        _server.Map(Library, r =>
        {
            Once(r);
            return BrowseFakeSilo.Json(First);
        });
        var input = LibraryDraft.From(vm.Libraries[0]);
        input.Enabled = false;
        input.MetadataLanguage = "fr";
        await vm.SaveAsync(vm.Libraries[0], input);
        var req = Assert.Single(_server.To(Library));
        Assert.Equal(HttpMethod.Patch, req.Method);
        using var json = JsonDocument.Parse(req.Body!);
        var body = json.RootElement;
        Assert.Equal("fr", body.GetProperty("metadata_language").GetString());
        Assert.False(body.GetProperty("enabled").GetBoolean());
        Assert.False(body.TryGetProperty("trickplay_enabled", out _));
        Assert.False(body.TryGetProperty("episode_order_provider", out _));
        Assert.False(body.TryGetProperty("providers", out _));
    }

    [Fact]
    public async Task EmptyDirectoryCannotSubmitAndAbsoluteDirectoryNamesRemainIntact()
    {
        var vm = await OpenAsync();
        var draft = LibraryDraft.From(null);
        draft.Name = "Series";
        draft.Paths = ["  "];
        await vm.SaveAsync(null, draft);
        Assert.True(vm.IsError);
        Assert.DoesNotContain(_server.Requests, r => r.Method == HttpMethod.Post);
        draft.Paths = ["/Shows /", "  "];
        Assert.Equal("/Shows /", Assert.Single(draft.CleanPaths));
    }

    [Fact]
    public async Task AForbiddenBadgeClearsTheEntireAdminVisit()
    {
        _server.Map(Jobs, _ => BrowseFakeSilo.Problem(403, "forbidden"));
        var vm = await OpenAsync();
        Assert.False(vm.Active);
        Assert.Empty(vm.Libraries);
        Assert.Null(vm.Support);
    }

    [Fact]
    public async Task FreshCountsIncludeSupportedUnlinkedFilesAndKeepLazySectionsLazy()
    {
        _server.Map(Root + "/capabilities", """{"allowed":true,"state":"available","unlinked_episode_files":true}""");
        _server.Map(Root + "/unlinked-episode-files", """{"items":[],"total":8}""");
        var vm = await OpenAsync();
        Assert.Empty(_server.To(Root + "/unlinked-episode-files"));
        await vm.OpenHealthAsync();
        Assert.Equal(8, vm.HealthCount("unlinked-episode-files"));
        Assert.Null(vm.HealthCount("skipped-roots"));
        Assert.Empty(_server.To(Root + "/roots"));
        await vm.HealthAsync(new("skipped-roots"));
        Assert.Equal(0, vm.HealthCount("skipped-roots"));
        Assert.Equal(8, vm.HealthCount("unlinked-episode-files"));
        vm.Deactivate();
        Assert.Null(vm.HealthCount("unlinked-episode-files"));
    }

    [Fact]
    public async Task OnlyTheSearchedItemAndReturnedProviderIdsCanBeMatched()
    {
        const string find = "api/v2/admin/items/55/match/search";
        const string apply = "api/v2/admin/items/55/match/apply";
        _server.Map(Root + "/unmatched-items", """
            {"items":[{"library_id":"1","content_id":"55","title":"A"},{"library_id":"1","content_id":"56","title":"B"}],"total":2}
            """);
        _server.Map(find, """{"candidates":[{"title":"X","provider_ids":{}},{"title":"A","provider_ids":{"tmdb":"123"}}]}""");
        _server.Map(apply, r =>
        {
            Once(r);
            return BrowseFakeSilo.Json("""{"content_id":"55","updated":true}""");
        });
        var vm = await OpenAsync();
        await vm.OpenHealthAsync();
        var item = vm.Issues[0];
        await vm.SearchAsync(item, " A ", 2000, new Dictionary<string, string> { ["tmdb"] = "123" });
        using var query = JsonDocument.Parse(Assert.Single(_server.To(find)).Body!);
        Assert.Equal("123", query.RootElement.GetProperty("provider_ids").GetProperty("tmdb").GetString());
        Assert.Equal("A", query.RootElement.GetProperty("title").GetString());
        var result = Assert.Single(vm.Candidates);
        await vm.MatchAsync(vm.Issues[1], result);
        await vm.MatchAsync(item, result with { Title = "changed" });
        Assert.Empty(_server.To(apply));
        await vm.MatchAsync(item, result);
        using var doc = JsonDocument.Parse(Assert.Single(_server.To(apply)).Body!);
        Assert.Equal("1", doc.RootElement.GetProperty("library_id").GetString());
        Assert.Equal("123", doc.RootElement.GetProperty("provider_ids").GetProperty("tmdb").GetString());
        Assert.Empty(vm.Candidates);
        Assert.False(vm.IsError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IgnoringAndRestoringUseOppositeMethodsAndInvalidateTheOldRow(bool ignored)
    {
        const string uri = Root + "/unmatched-items/34/ignore";
        _server.Map(Root + "/unmatched-items", """{"items":[{"library_id":"1","content_id":"34","title":"Q"}],"total":1}""");
        _server.Map(uri, r =>
        {
            Once(r);
            return BrowseFakeSilo.NoContent();
        });
        var vm = await OpenAsync();
        await vm.HealthAsync(new("unmatched-items", Ignored: ignored));
        var item = Assert.Single(vm.Issues);
        await vm.ToggleIgnoredAsync(item);
        await vm.ToggleIgnoredAsync(item);
        Assert.Equal(ignored ? HttpMethod.Delete : HttpMethod.Put, Assert.Single(_server.To(uri)).Method);
        Assert.False(vm.IsError);
    }

    [Fact]
    public async Task BacklogCannotShowEntriesFromAnotherLibrary()
    {
        const string queues = Root + "/metadata-match-queue";
        _server.Map(queues, """{"items":[{"library_id":"1","total_count":27,"pending_count":20,"parked_count":7}]}""");
        _server.Map(Library + "/metadata-match-queue", """
            {"library_id":"1","movies":[],"series":[{"library_id":"2","observed_root_path":"/other"}],"raw_files":[]}
            """);
        var vm = await OpenAsync();
        await vm.HealthAsync(new("metadata-match-queue"));
        Assert.Equal(27, vm.MatcherCount);
        await vm.InspectAsync(Assert.Single(vm.Queues));
        Assert.True(vm.IsError);
        Assert.Empty(vm.Backlog);
        Assert.Null(vm.ExpandedQueue);
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(403, false)]
    public async Task CommittedMatchCannotBeRepeatedAfterReloadFails(int status, bool allowed)
    {
        const string list = Root + "/unmatched-items";
        const string apply = "api/v2/admin/items/55/match/apply";
        _server.Map(list, """{"items":[{"library_id":"1","content_id":"55","title":"A"}],"total":1}""");
        _server.Map("api/v2/admin/items/55/match/search", """{"candidates":[{"title":"A","provider_ids":{"tmdb":"123"}}]}""");
        _server.Map(apply, """{"content_id":"55","updated":true}""");
        var vm = await OpenAsync();
        await vm.HealthAsync(new("unmatched-items"));
        var item = Assert.Single(vm.Issues);
        await vm.SearchAsync(item, "A", null);
        var candidate = Assert.Single(vm.Candidates);
        _server.Map(list, _ => BrowseFakeSilo.Problem(status, "unavailable"));
        await vm.MatchAsync(item, candidate);
        Assert.Equal(allowed, vm.Active);
        Assert.Equal(!allowed, vm.IsError);
        if (allowed)
        {
            Assert.Equal(AdminLibrariesViewModel.SavedWarning, vm.Message);
        }
        Assert.Empty(vm.Issues);
        Assert.Empty(vm.Candidates);
        await vm.MatchAsync(item, candidate);
        Assert.Single(_server.To(apply));
    }

    [Fact]
    public async Task SuccessfulOverrideWithFailedRereadShowsARefreshWarning()
    {
        const string list = Root + "/roots";
        const string uri = list + "/override";
        _server.Map(list, """{"items":[{"library_id":"1","root_path":"/movies/a","active_override":{"forced_type":"movie"}}]}""");
        _server.Map(uri, _ => BrowseFakeSilo.NoContent());
        var vm = await OpenAsync();
        await vm.HealthAsync(new("roots", LibraryId: "1"));
        var item = Assert.Single(vm.Issues);
        _server.Map(list, _ => BrowseFakeSilo.Problem(500, "unavailable"));
        await vm.OverrideAsync(item, null);
        Assert.False(vm.IsError);
        Assert.Equal(AdminLibrariesViewModel.SavedWarning, vm.Message);
        await vm.OverrideAsync(item, null);
        Assert.Single(_server.To(uri));
        _server.Map(list, Empty);
        await vm.HealthAsync(vm.Query);
        Assert.False(vm.HasMessage);
    }

    [Fact]
    public async Task RootOverrideRemovalEscapesTheOriginalPathAndRejectsOtherLibraries()
    {
        const string uri = Root + "/roots/override";
        _server.Map(Root + "/roots", """
            {"items":[{"library_id":"1","root_path":"/movies/a & b+","active_override":{"forced_type":"movie"}}]}
            """);
        _server.Map(uri, r =>
        {
            Once(r);
            return BrowseFakeSilo.NoContent();
        });
        var vm = await OpenAsync();
        await vm.HealthAsync(new("roots", LibraryId: "2"));
        Assert.Empty(vm.Issues);
        Assert.True(vm.IsError);
        await vm.HealthAsync(new("roots", LibraryId: "1"));
        await vm.OverrideAsync(Assert.Single(vm.Issues), null);
        var delete = Assert.Single(_server.To(uri));
        Assert.Equal((HttpMethod.Delete, "1", "/movies/a & b+"), (delete.Method, delete.Query("library_id"), delete.Query("root_path")));
    }

    [Fact]
    public async Task SavingAnEditedProviderChainRetainsDisabledEntriesAndPinsLocalFirst()
    {
        const string providers = Library + "/providers";
        const string sample = """
            {"levels":[{"content_level":"movie","entries":[
            {"plugin_installation_id":"10","capability_id":"local","local":true,"enabled":true,"priority":7},
            {"plugin_installation_id":"12","capability_id":"tmdb","provider_slug":"tmdb","enabled":true,"priority":1},
            {"plugin_installation_id":"14","capability_id":"imdb","provider_slug":"imdb","enabled":false,"priority":2}]}]}
            """;
        _server.Map(Root + "/provider-defaults", sample);
        _server.Map(providers, r => r.Method == HttpMethod.Get ? BrowseFakeSilo.Json(sample) : BrowseFakeSilo.NoContent());
        _server.Map(Library, First);
        _server.Map("api/v2/capabilities/watch-companion", """{"allowed":false,"state":"unavailable"}""");
        _server.Map("api/v2/capabilities/metadata-ai", """{"allowed":false,"state":"unavailable"}""");
        var vm = await OpenAsync();
        var row = vm.Libraries[0];
        var draft = LibraryDraft.From(row);
        await vm.EditorAsync(row, draft);
        Assert.True(vm.ChainLoaded);
        draft.MoveProvider("movie", draft.Remotes("movie")[0], -1);
        Assert.False(draft.ChainEdited);
        draft.MoveProvider("movie", draft.Remotes("movie")[1], -1);
        await vm.SaveAsync(row, draft);
        var put = Assert.Single(_server.To(providers), r => r.Method == HttpMethod.Put);
        using var doc = JsonDocument.Parse(put.Body!);
        var entries = doc.RootElement.GetProperty("levels")[0].GetProperty("entries");
        Assert.Equal(["local", "imdb", "tmdb"], entries.EnumerateArray().Select(p => p.GetProperty("capability_id").GetString()));
        Assert.False(entries[1].GetProperty("enabled").GetBoolean());
        Assert.False(vm.IsError);
    }

    [Fact]
    public async Task DirectoryPickerEscapesPathPrefixAndOpaqueCursor()
    {
        _server.Map(Browse, """
            {"items":[{"path":"/A & B/Movies","name":"Movies"}],"path":"/A & B","parent":"/","page":{"has_more":true,"next_cursor":"a+ &"}}
            """);
        var vm = await OpenAsync();
        await vm.BrowseAsync("/A & B", "M+");
        _server.Map(Browse, """
            {"items":[{"path":"/A & B/Music","name":"Music"}],"path":"/A & B","parent":"/","page":{"has_more":false}}
            """);
        await vm.MoreFoldersAsync();
        Assert.Equal(2, vm.Directory!.Items.Count);
        var page = _server.To(Browse).Last();
        Assert.Equal(("/A & B", "M+", "a+ &"), (page.Query("path"), page.Query("name_prefix"), page.Query("cursor")));
    }

    [Fact]
    public async Task HealthUsesTheFirstTotalAndDoesNotLoopOnACursor()
    {
        var vm = await OpenAsync();
        const string page = Root + "/unmatched-items";
        _server.Map(page, """
            {"items":[{"content_id":"c1","library_id":"1","title":"Film"}],"total":167,"page":{"has_more":true,"next_cursor":"x"}}
            """);
        await vm.HealthAsync(new("unmatched-items", Search: "A+B", Ignored: true));
        _server.Map(page, """
            {"items":[{"content_id":"c2","library_id":"1","title":"Film 2"}],"page":{"has_more":true,"next_cursor":"y"}}
            """);
        await vm.MoreHealthAsync();
        Assert.Equal(2, vm.Issues.Count);
        Assert.Equal(167, vm.IssueTotal);
        Assert.Equal("true", _server.To(page).Last().Query("ignored"));
        Assert.Equal("A+B", _server.To(page).Last().Query("q"));
        await vm.MoreHealthAsync();
        Assert.True(vm.IsError);
        Assert.Equal(2, vm.Issues.Count);
    }
}
