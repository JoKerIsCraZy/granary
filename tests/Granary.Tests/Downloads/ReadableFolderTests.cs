using Granary.Core.Api.Downloads;
using Granary.Core.Downloads;
using Granary.Tests.Fakes;

namespace Granary.Tests.Downloads;

/// <summary>
/// Readable file names (Settings → Downloads): with the switch on, each finished download also shows under its title in
/// <c>Readable</c> in its downloads folder, as a hard link, and only what Granary made there is ever taken away again.
/// </summary>
public sealed class ReadableFolderTests : IDisposable
{
    private static readonly DownloadScope Scope7 = new("srv1", "1", "7");
    private static readonly DownloadScope Scope8 = new("srv1", "1", "8");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "granary-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly LogSink _logs = new();
    private readonly InMemoryDownloadPreferences _preferences;
    private readonly CountingHardLinks _links = new();
    private readonly DownloadStore _store;
    private ReadableFolder? _folder;

    public ReadableFolderTests()
    {
        _preferences = new InMemoryDownloadPreferences(Root);
        _store = new DownloadStore(Path.Combine(_directory, "data", "downloads.json"), _preferences, _time, _logs.For<DownloadStore>());
    }

    private string Root => Path.Combine(_directory, "downloads");

    private string Readable => Path.Combine(Root, "Readable");

    private string LedgerPath => Path.Combine(_directory, "data", "readable-names.json");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _folder?.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private ReadableFolder Started()
    {
        _folder?.Dispose();
        _folder = new ReadableFolder(_store, _preferences, _links, LedgerPath, _logs.For<ReadableFolder>(), _time);
        _folder.Start();
        return _folder;
    }

    private Task SyncAsync() => _folder!.SyncAsync();

    private static DownloadRecord Movie(string id = "dl_m", string title = "Heat", DownloadScope? scope = null) => new()
    {
        DownloadId = id,
        Scope = scope ?? Scope7,
        MediaItemId = "mv_" + id,
        Title = title,
        Quality = DownloadQualities.Original,
        Revision = 1,
        State = DownloadState.Completed,
        MediaFile = "media.mkv",
        CreatedAt = ManualTimeProvider.DefaultStart,
    };

    private static DownloadRecord Episode(string id = "dl_e", string seriesId = "sr_1", string seriesTitle = "Breaking Bad", int season = 1,
        int episode = 2, string title = "Cat's in the Bag", DownloadScope? scope = null) => new()
    {
        DownloadId = id,
        Scope = scope ?? Scope7,
        MediaItemId = "ep_" + id,
        SeriesId = seriesId,
        SeriesTitle = seriesTitle,
        SeasonNumber = season,
        EpisodeNumber = episode,
        Title = title,
        Quality = DownloadQualities.Original,
        Revision = 1,
        State = DownloadState.Completed,
        MediaFile = "media.mkv",
        CreatedAt = ManualTimeProvider.DefaultStart,
    };

    // The download as the queue leaves it: its record, its media file and the server's manifest beside them.
    // As the queue finishes a download: the record while it arrives, its files, then the record finished.
    private async Task<StoredDownload> AddAsync(DownloadRecord record, int? year = null, string? content = null)
    {
        var added = await _store.AddAsync(record with { State = DownloadState.Downloading, MediaFile = null }, Token);
        if (record.MediaFile is not null)
        {
            await File.WriteAllTextAsync(Path.Combine(added.Folder, record.MediaFile), content ?? record.DownloadId + "-bytes", Token);
        }
        string manifest = year is { } y
            ? $$"""{"download_id":"{{record.DownloadId}}","content_id":"c","year":{{y}}}"""
            : $$"""{"download_id":"{{record.DownloadId}}","content_id":"c"}""";
        // As the server's bytes are kept: UTF-8 without a byte order mark.
        await File.WriteAllTextAsync(Path.Combine(added.Folder, DownloadPaths.Manifest), manifest, Token);
        return await _store.UpdateAsync(record.Scope, record.DownloadId, _ => record, Token);
    }

    // A junction needs no administrator, unlike a symbolic link to a folder.
    private static async Task JunctionAsync(string at, string to)
    {
        using var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", at, to])
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        await mklink.WaitForExitAsync(Token);
        Assert.Equal(0, mklink.ExitCode);
    }

    private async Task TurnOnAsync()
    {
        await _preferences.SetReadableNamesAsync(true);
        await SyncAsync();
    }

    private string[] ReadableFiles() => Directory.Exists(Readable)
        ? [.. Directory.EnumerateFiles(Readable, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Readable, f)).Order(StringComparer.Ordinal)]
        : [];

    private static string[] Sorted(params string[] paths) => [.. paths.Order(StringComparer.Ordinal)];

    [Fact]
    public async Task Off_TheDefault_MakesNoReadableFolder()
    {
        await AddAsync(Movie(), year: 1995);
        Started();

        await SyncAsync();

        Assert.False(_preferences.ReadableNames);
        Assert.False(Directory.Exists(Readable));
        Assert.Equal(0, _links.Creates);
    }

    [Fact]
    public async Task On_AMovie_ShowsUnderItsTitleAndYear()
    {
        var movie = await AddAsync(Movie(), year: 1995);
        Started();

        await TurnOnAsync();

        string link = Path.Combine(Readable, "Movies", "Heat (1995).mkv");
        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
        Assert.Equal(_links.IdentityOf(movie.MediaPath!), _links.IdentityOf(link));
        // Granary's own folder is as it was.
        Assert.True(File.Exists(movie.MediaPath));
    }

    [Fact]
    public async Task On_AnEpisode_ShowsUnderItsSeriesAndSeason()
    {
        await AddAsync(Episode());
        Started();

        await TurnOnAsync();

        Assert.Equal([Path.Combine("Series", "Breaking Bad", "Season 01", "S01E02 - Cat's in the Bag.mkv")], ReadableFiles());
    }

    [Fact]
    public async Task ADownloadNotFinished_ShowsOnceItIs()
    {
        await AddAsync(Movie() with { State = DownloadState.Downloading, MediaFile = null });
        Started();
        await TurnOnAsync();
        Assert.Empty(ReadableFiles());

        // As the queue finishes it: the whole file under its name first, then the record.
        await File.WriteAllTextAsync(Path.Combine(_store.Find(Scope7, "dl_m")!.Folder, "media.mkv"), "bytes", Token);
        await _store.UpdateAsync(Scope7, "dl_m", r => r with { State = DownloadState.Completed, MediaFile = "media.mkv" }, Token);
        await SyncAsync();

        Assert.Equal([Path.Combine("Movies", "Heat.mkv")], ReadableFiles());
    }

    [Fact]
    public async Task ADeletedDownload_TakesItsNameAndTheEmptyFoldersWithIt()
    {
        await AddAsync(Episode());
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();

        await _store.RemoveAsync(Scope7, "dl_e", queueServerDelete: false, Token);
        await SyncAsync();

        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
        Assert.False(Directory.Exists(Path.Combine(Readable, "Series")));
    }

    [Fact]
    public async Task TurningItOff_TakesEverythingItMade_AndOnAgainBringsItBack()
    {
        await AddAsync(Episode());
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();

        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();

        Assert.False(Directory.Exists(Readable));
        Assert.Equal(2, _store.All.Count(d => d.CanPlay && File.Exists(d.MediaPath)));

        await TurnOnAsync();

        Assert.Equal(2, ReadableFiles().Length);
    }

    [Fact]
    public async Task AFileSomeoneElsePutAtTheName_IsNeverDeleted()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        string link = Path.Combine(Readable, "Movies", "Heat (1995).mkv");
        File.Delete(link);
        await File.WriteAllTextAsync(link, "someone's own file", Token);

        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();

        Assert.Equal("someone's own file", await File.ReadAllTextAsync(link, Token));
    }

    [Fact]
    public async Task AFolderSomeoneElseMadeThere_IsKept()
    {
        await AddAsync(Movie(), year: 1995);
        Directory.CreateDirectory(Path.Combine(Readable, "Movies", "Mine"));
        Started();
        await TurnOnAsync();

        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();

        Assert.True(Directory.Exists(Path.Combine(Readable, "Movies", "Mine")));
        Assert.Empty(ReadableFiles());
    }

    [Fact]
    public async Task AJunctionInTheWay_IsNeverFollowed()
    {
        string elsewhere = Path.Combine(_directory, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        Directory.CreateDirectory(Root);
        await JunctionAsync(Readable, elsewhere);
        await AddAsync(Movie(), year: 1995);
        Started();

        try
        {
            await TurnOnAsync();

            Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));
            Assert.Equal(0, _links.Creates);
        }
        finally
        {
            // The junction itself, never what it points at.
            Directory.Delete(Readable);
        }
    }

    [Fact]
    public async Task ANameThatIsTaken_GetsANumber()
    {
        Directory.CreateDirectory(Path.Combine(Readable, "Movies"));
        await File.WriteAllTextAsync(Path.Combine(Readable, "Movies", "Heat (1995).mkv"), "someone's own file", Token);
        await AddAsync(Movie(), year: 1995);
        await AddAsync(Movie("dl_m2", scope: Scope8), year: 1995);
        Started();

        await TurnOnAsync();

        Assert.Equal(
            Sorted(Path.Combine("Movies", "Heat (1995) (2).mkv"), Path.Combine("Movies", "Heat (1995) (3).mkv"), Path.Combine("Movies", "Heat (1995).mkv")),
            ReadableFiles());
        Assert.Equal("someone's own file", await File.ReadAllTextAsync(Path.Combine(Readable, "Movies", "Heat (1995).mkv"), Token));
    }

    [Fact]
    public async Task TwoSeriesOfOneTitle_GetFoldersOfTheirOwn_AndASeriesKeepsItsFolder()
    {
        await AddAsync(Episode("dl_a", seriesId: "sr_1", title: "One"));
        await AddAsync(Episode("dl_b", seriesId: "sr_2", title: "Other"));
        Started();
        await TurnOnAsync();

        await AddAsync(Episode("dl_c", seriesId: "sr_2", episode: 3, title: "Third"));
        await SyncAsync();

        Assert.Equal(
            Sorted(
                Path.Combine("Series", "Breaking Bad (2)", "Season 01", "S01E02 - Other.mkv"),
                Path.Combine("Series", "Breaking Bad (2)", "Season 01", "S01E03 - Third.mkv"),
                Path.Combine("Series", "Breaking Bad", "Season 01", "S01E02 - One.mkv")),
            ReadableFiles());
    }

    [Fact]
    public async Task ADriveWithoutHardLinks_IsSkippedQuietly_AndNotTriedOnEveryChange()
    {
        _links.Refuses = true;
        var movie = await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();

        await _store.UpdateAsync(Scope7, "dl_m", r => r with { ResumeMs = 1000 }, Token);
        await SyncAsync();

        Assert.Equal(1, _links.Creates);
        Assert.Empty(ReadableFiles());
        Assert.True(File.Exists(movie.MediaPath));
        Assert.Contains("could not be linked", _logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain(_directory, _logs.All, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Heat", _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLinksItMade_AreKnownAtTheNextStart()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();

        Started();
        await _store.RemoveAsync(Scope7, "dl_m", queueServerDelete: false, Token);
        await SyncAsync();

        Assert.False(Directory.Exists(Readable));
        Assert.Equal(1, _links.Creates);
    }

    [Fact]
    public async Task ADownloadOfANewVersion_IsLinkedAgain()
    {
        var movie = await AddAsync(Movie(), year: 1995, content: "first");
        Started();
        await TurnOnAsync();

        await _store.UpdateAsync(Scope7, "dl_m", r => r with { State = DownloadState.Downloading, MediaFile = null }, Token);
        await SyncAsync();
        Assert.Empty(ReadableFiles());
        // The queue deletes the old file and moves the new one in: another file under the same name.
        File.Delete(movie.MediaPath!);
        await File.WriteAllTextAsync(movie.MediaPath!, "second", Token);
        await _store.UpdateAsync(Scope7, "dl_m", r => r with { State = DownloadState.Completed, MediaFile = "media.mkv" }, Token);
        await SyncAsync();

        Assert.Equal("second", await File.ReadAllTextAsync(Path.Combine(Readable, "Movies", "Heat (1995).mkv"), Token));
    }

    [Fact]
    public async Task ANewRevision_SeenOnlyOnceFinished_IsLinkedAgain()
    {
        var movie = await AddAsync(Movie(), year: 1995, content: "first");
        Started();
        await TurnOnAsync();

        // Its new file arrived between two runs: the store says Completed both times.
        File.Delete(movie.MediaPath!);
        await File.WriteAllTextAsync(movie.MediaPath!, "second", Token);
        await _store.UpdateAsync(Scope7, "dl_m", r => r with { Revision = 2 }, Token);
        await SyncAsync();

        Assert.Equal("second", await File.ReadAllTextAsync(Path.Combine(Readable, "Movies", "Heat (1995).mkv"), Token));
    }

    [Fact]
    public async Task ALinkThatIsNoLongerThere_IsMadeAgain()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        File.Delete(Path.Combine(Readable, "Movies", "Heat (1995).mkv"));

        _folder!.Dispose();
        Started();
        await SyncAsync();

        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
    }

    [Fact]
    public async Task ALinkThatFailsForAMoment_IsTriedAgainLater()
    {
        await AddAsync(Movie(), year: 1995);
        _links.FailNext = 5;
        Started();
        await TurnOnAsync();
        Assert.Empty(ReadableFiles());

        _time.Advance(ReadableFolder.RetryAfter);
        await SyncAsync();

        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
    }

    [Fact]
    public async Task ASeriesFolderWithSomeonesFilesInIt_IsLeftToThem()
    {
        string theirs = Path.Combine(Readable, "Series", "Breaking Bad");
        Directory.CreateDirectory(theirs);
        await File.WriteAllTextAsync(Path.Combine(theirs, "notes.txt"), "someone's own", Token);
        await AddAsync(Episode());
        Started();

        await TurnOnAsync();

        Assert.Equal(Sorted(Path.Combine("Series", "Breaking Bad", "notes.txt"),
            Path.Combine("Series", "Breaking Bad (2)", "Season 01", "S01E02 - Cat's in the Bag.mkv")), ReadableFiles());
    }

    [Fact]
    public async Task AnEmptyFolderOfTheSeriesTitle_IsUsed()
    {
        // As one Granary made and could not finish with: no second folder beside it.
        Directory.CreateDirectory(Path.Combine(Readable, "Series", "Breaking Bad"));
        await AddAsync(Episode());
        Started();

        await TurnOnAsync();

        Assert.Equal([Path.Combine("Series", "Breaking Bad", "Season 01", "S01E02 - Cat's in the Bag.mkv")], ReadableFiles());
    }

    [Fact]
    public async Task AMediaFileDeletedByHand_LeavesItsNameAsTheOnlyCopy()
    {
        // Two names of one file look like a file kept twice: whoever deletes the one in the download's folder keeps the other.
        var movie = await AddAsync(Movie(), year: 1995, content: "the film");
        Started();
        await TurnOnAsync();
        string link = Path.Combine(Readable, "Movies", "Heat (1995).mkv");

        File.Delete(movie.MediaPath!);
        _store.MarkMediaMissing(_store.Find(Scope7, "dl_m")!);
        await SyncAsync();
        Assert.Equal("the film", await File.ReadAllTextAsync(link, Token));

        // Theirs from then on: not with the switch off either, and not when the download is deleted.
        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();
        await _store.RemoveAsync(Scope7, "dl_m", queueServerDelete: false, Token);
        await SyncAsync();

        Assert.Equal("the film", await File.ReadAllTextAsync(link, Token));
    }

    [Fact]
    public async Task TurningItOff_LeavesTheOnlyCopyOfADownloadStillThere()
    {
        var movie = await AddAsync(Movie(), year: 1995, content: "the film");
        await AddAsync(Episode());
        Started();
        await TurnOnAsync();
        // Deleted by hand, and the store has not looked yet.
        File.Delete(movie.MediaPath!);

        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();

        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
        Assert.False(Directory.Exists(Path.Combine(Readable, "Series")));
    }

    [Fact]
    public async Task ADriveThatTellsNoFileApart_GetsNoFolders_AndIsNotTriedAgain()
    {
        // FAT32 and exFAT: no hard links, and no file identity to tell one by.
        _links.NoIdentities = true;
        await AddAsync(Movie(), year: 1995);
        await AddAsync(Episode());
        Started();
        await TurnOnAsync();

        // Nothing is left to try: no retry waits.
        Assert.Null(_time.NextDue);
        await _store.UpdateAsync(Scope7, "dl_m", r => r with { ResumeMs = 1000 }, Token);
        await SyncAsync();

        Assert.Null(_time.NextDue);
        // A change that does bring a run: the downloads known to have none are not looked at again.
        int reads = _links.IdentityReads;
        await AddAsync(Movie(id: "dl_n", title: "Ronin"), year: 1998);
        await SyncAsync();

        Assert.InRange(_links.IdentityReads - reads, 1, 2);
        Assert.Null(_time.NextDue);
        Assert.False(Directory.Exists(Readable));
        Assert.Equal(0, _links.Creates);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(_logs.All, "has no hard links"));
    }

    [Fact]
    public async Task ARunThatLeftSomethingToDo_IsNotRepeatedAtEveryChange_OnlyAfterAWhile()
    {
        await AddAsync(Movie(), year: 1995);
        // No access for now: not a drive without hard links, so it is tried again.
        _links.FailAll = 5;
        Started();
        await TurnOnAsync();
        Assert.Equal(1, _links.Creates);

        // A position, as playing a download saves every few seconds.
        await _store.UpdateAsync(Scope7, "dl_m", r => r with { ResumeMs = 1000 }, Token);
        await SyncAsync();
        await _store.UpdateAsync(Scope7, "dl_m", r => r with { ResumeMs = 2000 }, Token);
        await SyncAsync();
        Assert.Equal(1, _links.Creates);

        _links.FailAll = 0;
        _time.Advance(ReadableFolder.RetryAfter);
        await SyncAsync();

        Assert.Equal(2, _links.Creates);
        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
    }

    [Fact]
    public async Task ASeriesWhoseTitleStartsWithDots_KeepsOneFolder()
    {
        await AddAsync(Episode(id: "dl_1", seriesId: "sr_d", seriesTitle: "...And Mother Makes Five", episode: 1, title: "One"));
        await AddAsync(Episode(id: "dl_2", seriesId: "sr_d", seriesTitle: "...And Mother Makes Five", episode: 2, title: "Two"));
        Started();
        await TurnOnAsync();
        await AddAsync(Episode(id: "dl_3", seriesId: "sr_d", seriesTitle: "...And Mother Makes Five", episode: 3, title: "Three"));
        await SyncAsync();

        Assert.Single(Directory.GetDirectories(Path.Combine(Readable, "Series")));
        Assert.Equal(3, ReadableFiles().Length);
    }

    [Fact]
    public async Task TheList_TakesNoPathWindowsReadsAsWritten_NoStreamAndOnlyMediaFiles()
    {
        var movie = await AddAsync(Movie(), year: 1995);
        string media = movie.MediaPath!;
        string link = Path.Combine(Readable, "Movies", "Heat (1995).mkv");
        string Entry(string path, string mediaPath) => $$"""
            { "server_entry_id": "srv1", "account_id": "1", "profile_id": "7", "download_id": "dl_m",
              "path": {{System.Text.Json.JsonSerializer.Serialize(path)}}, "media": {{System.Text.Json.JsonSerializer.Serialize(mediaPath)}},
              "identity": "id", "series_id": null, "revision": 1 }
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(LedgerPath)!);
        await File.WriteAllTextAsync(LedgerPath, $$"""
            { "links": [
              {{Entry(link, media)}},
              {{Entry(@"\\?\" + link, media)}},
              {{Entry(link, @"\\?\" + media)}},
              {{Entry(@"\\.\" + link, media)}},
              {{Entry(link + ":stream", media)}},
              {{Entry(link, Path.Combine(Path.GetDirectoryName(media)!, "download.json"))}},
              {{Entry(Path.Combine(Readable, "Movies") + @"\..\Heat.mkv", media)}}
            ] }
            """, Token);
        var ledger = new ReadableLedger(LedgerPath, _logs.For<ReadableFolder>());

        Assert.True(ledger.Load());

        Assert.Equal([link], ledger.Links.Select(l => l.Path));
    }

    [Fact]
    public async Task AMediaFileSentToTheRecycleBin_LeavesItsNameToo()
    {
        // File Explorer's Delete moves the file into the drive's Recycle Bin: it still has its name there, so the file has
        // two names yet, and the one in the Readable folder is the only one anyone sees.
        var movie = await AddAsync(Movie(), year: 1995, content: "the film");
        Started();
        await TurnOnAsync();
        string link = Path.Combine(Readable, "Movies", "Heat (1995).mkv");
        string bin = Path.Combine(_directory, "bin");
        Directory.CreateDirectory(bin);

        File.Move(movie.MediaPath!, Path.Combine(bin, "$R1.mkv"));
        _store.MarkMediaMissing(_store.Find(Scope7, "dl_m")!);
        await SyncAsync();
        Assert.Equal("the film", await File.ReadAllTextAsync(link, Token));

        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();

        Assert.Equal("the film", await File.ReadAllTextAsync(link, Token));
    }

    [Fact]
    public async Task TurningItOff_LeavesANameWhoseMediaFileWentToTheRecycleBin_BeforeTheStoreLooked()
    {
        var movie = await AddAsync(Movie(), year: 1995, content: "the film");
        Started();
        await TurnOnAsync();
        string bin = Path.Combine(_directory, "bin");
        Directory.CreateDirectory(bin);
        File.Move(movie.MediaPath!, Path.Combine(bin, "$R1.mkv"));

        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();

        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADownloadsFolderDeletedByHand_LeavesItsName_AlsoAfterAStart(bool restart)
    {
        var movie = await AddAsync(Movie(), year: 1995, content: "the film");
        Started();
        await TurnOnAsync();
        string link = Path.Combine(Readable, "Movies", "Heat (1995).mkv");
        // The download's own folder, into the Recycle Bin: its media file keeps a name there.
        string bin = Path.Combine(_directory, "bin");
        Directory.CreateDirectory(bin);
        Directory.Move(movie.Folder, Path.Combine(bin, "$R2"));
        var store = _store;
        if (restart)
        {
            _folder!.Dispose();
            store = new DownloadStore(Path.Combine(_directory, "data", "downloads.json"), _preferences, _time, _logs.For<DownloadStore>());
            _folder = new ReadableFolder(store, _preferences, _links, LedgerPath, _logs.For<ReadableFolder>(), _time);
            _folder.Start();
        }
        else
        {
            store.RecheckFolders();
        }
        await SyncAsync();
        Assert.Equal("the film", await File.ReadAllTextAsync(link, Token));

        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();
        // The row that says its files are missing can only be deleted: the name is theirs by then.
        await store.RemoveAsync(Scope7, "dl_m", queueServerDelete: false, Token);
        await SyncAsync();

        Assert.Equal("the film", await File.ReadAllTextAsync(link, Token));
    }

    [Fact]
    public async Task ADownloadDeletedInGranary_TakesItsNameAlong_AlsoWhenItsFileStillHasAnotherName()
    {
        var movie = await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        // A third name of the file, as a copy someone linked elsewhere.
        Assert.True(_links.TryCreate(Path.Combine(_directory, "elsewhere.mkv"), movie.MediaPath!, out _));

        await _store.RemoveAsync(Scope7, "dl_m", queueServerDelete: false, Token);
        await SyncAsync();

        Assert.Empty(ReadableFiles());
    }

    [Fact]
    public async Task DownloadsDeletedOneAfterAnother_AllTakeTheirNamesAlong()
    {
        // As a season deleted at once: the run for the first one began while the second was still there, and by the time
        // it looks at the second one's name, Granary has deleted that download too. Not a file deleted by hand.
        await AddAsync(Movie(id: "dl_1", title: "Heat"), year: 1995);
        await AddAsync(Movie(id: "dl_2", title: "Ronin"), year: 1998);
        Started();
        await TurnOnAsync();
        bool done = false;
        _links.BeforeRemove = _ =>
        {
            if (!done)
            {
                done = true;
                _store.RemoveAsync(Scope7, "dl_2", queueServerDelete: false, Token).GetAwaiter().GetResult();
            }
        };

        await _store.RemoveAsync(Scope7, "dl_1", queueServerDelete: false, Token);
        await SyncAsync();
        await SyncAsync();

        Assert.True(done);
        Assert.Empty(ReadableFiles());
        Assert.False(Directory.Exists(Readable));
    }

    [Fact]
    public async Task AFileWhoseIdentityCannotBeReadForAMoment_IsTriedAgain_OnADriveThatHasThem()
    {
        await AddAsync(Movie(), year: 1995);
        _links.NoNextIdentity = true;
        Started();
        await TurnOnAsync();
        Assert.Empty(ReadableFiles());
        Assert.NotNull(_time.NextDue);

        _time.Advance(ReadableFolder.RetryAfter);
        await SyncAsync();

        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
        Assert.DoesNotContain("has no hard links", _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALinkAPlayerHoldsOpen_GoesOnceItIsLetGo()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        string link = Path.Combine(Readable, "Movies", "Heat (1995).mkv");

        using (new FileStream(link, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await _store.RemoveAsync(Scope7, "dl_m", queueServerDelete: false, Token);
            await SyncAsync();
            Assert.True(File.Exists(link));
        }
        _time.Advance(ReadableFolder.RetryAfter);
        await SyncAsync();

        Assert.False(Directory.Exists(Readable));
    }

    [Fact]
    public async Task AListThatCannotBeReadForAMoment_IsReadAgain_AndNothingIsMadeTwice()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        _folder!.Dispose();

        using (new FileStream(LedgerPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Started();
            await _store.UpdateAsync(Scope7, "dl_m", r => r with { ResumeMs = 5 }, Token);
            await SyncAsync();
        }
        await _store.UpdateAsync(Scope7, "dl_m", r => r with { ResumeMs = 6 }, Token);
        await SyncAsync();

        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();
        Assert.False(Directory.Exists(Readable));
    }

    [Fact]
    public async Task AListThatIsNoList_IsKeptAside()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LedgerPath)!);
        await File.WriteAllTextAsync(LedgerPath, "{ not json", Token);
        await AddAsync(Movie(), year: 1995);
        Started();

        await TurnOnAsync();

        Assert.Equal("{ not json", await File.ReadAllTextAsync(LedgerPath + ".bad", Token));
        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
    }

    [Fact]
    public async Task AfterAListKeptAside_ItsOwnLinksAreTakenBackInsteadOfMadeTwice()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        _folder!.Dispose();
        await File.WriteAllTextAsync(LedgerPath, "{ not json", Token);

        Started();
        await _store.UpdateAsync(Scope7, "dl_m", r => r with { ResumeMs = 5 }, Token);
        await SyncAsync();

        Assert.Equal([Path.Combine("Movies", "Heat (1995).mkv")], ReadableFiles());
        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();
        Assert.Empty(ReadableFiles());
    }

    [Fact]
    public async Task OnceDisposed_NoRetryRuns()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        string link = Path.Combine(Readable, "Movies", "Heat (1995).mkv");
        using (new FileStream(link, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await _store.RemoveAsync(Scope7, "dl_m", queueServerDelete: false, Token);
            await SyncAsync();
            _folder!.Dispose();
        }

        _time.Advance(ReadableFolder.RetryAfter);
        await _folder.SyncAsync();

        Assert.True(File.Exists(link));
    }

    // The list as a file, with one link: the download's own file under a second name at path, as the list would say it.
    private async Task ListAsync(StoredDownload download, string path)
    {
        string Json(string text) => System.Text.Json.JsonSerializer.Serialize(text);
        Directory.CreateDirectory(Path.GetDirectoryName(LedgerPath)!);
        await File.WriteAllTextAsync(LedgerPath, $$"""
            { "links": [ { "server_entry_id": "srv1", "account_id": "1", "profile_id": "7", "download_id": {{Json(download.Record.DownloadId)}},
              "path": {{Json(path)}}, "media": {{Json(download.MediaPath!)}}, "identity": {{Json(_links.IdentityOf(download.MediaPath!)!)}},
              "series_id": null, "revision": 1 } ] }
            """, Token);
    }

    [Fact]
    public async Task ALinkOutsideAReadableFolder_IsNeverDeleted_WhateverTheListSays()
    {
        var movie = await AddAsync(Movie(), year: 1995);
        // The download's own file under a second name, but not in a Readable folder: the switch is off, so every listed
        // link is to go, and this one is not Granary's to take.
        string outside = Path.Combine(_directory, "mine", "Heat.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
        Assert.True(_links.TryCreate(outside, movie.MediaPath!, out _));
        await ListAsync(movie, outside);
        Started();

        await SyncAsync();

        Assert.True(File.Exists(outside));
        Assert.True(File.Exists(movie.MediaPath));
    }

    [Fact]
    public async Task ALinkListedWithDots_IsNeverDeleted()
    {
        var movie = await AddAsync(Movie(), year: 1995);
        string outside = Path.Combine(_directory, "mine", "Heat.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
        Assert.True(_links.TryCreate(outside, movie.MediaPath!, out _));
        // A path that reads as in the Readable folder and leads out of it.
        await ListAsync(movie, Path.Combine(Readable, "Movies") + @"\..\..\..\mine\Heat.mkv");
        Started();

        await SyncAsync();

        Assert.True(File.Exists(outside));
    }

    [Fact]
    public async Task AnEmptyFolderSomeoneMadeBesideGranarys_IsKept()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        // Not on the way of any link: nothing ever looks at it.
        string theirs = Path.Combine(Readable, "Series", "Mine");
        Directory.CreateDirectory(theirs);

        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();

        Assert.True(Directory.Exists(theirs));
        Assert.False(Directory.Exists(Path.Combine(Readable, "Movies")));
    }

    [Fact]
    public async Task AFolderWithSomeonesFileBesideALink_StaysWithIt()
    {
        await AddAsync(Episode());
        Started();
        await TurnOnAsync();
        string season = Path.Combine(Readable, "Series", "Breaking Bad", "Season 01");
        await File.WriteAllTextAsync(Path.Combine(season, "notes.txt"), "someone's own", Token);

        await _preferences.SetReadableNamesAsync(false);
        await SyncAsync();

        Assert.Equal([Path.Combine("Series", "Breaking Bad", "Season 01", "notes.txt")], ReadableFiles());
    }

    [Fact]
    public async Task AFolderBehindAJunction_IsNeverDeleted()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        _folder!.Dispose();
        // Someone swaps the Readable folder for a junction to a folder of theirs, with an empty Movies in it.
        Directory.Delete(Readable, recursive: true);
        string elsewhere = Path.Combine(_directory, "elsewhere");
        Directory.CreateDirectory(Path.Combine(elsewhere, "Movies"));
        await JunctionAsync(Readable, elsewhere);
        try
        {
            Started();
            await _preferences.SetReadableNamesAsync(false);
            await SyncAsync();

            Assert.True(Directory.Exists(Path.Combine(elsewhere, "Movies")));
        }
        finally
        {
            Directory.Delete(Readable);
        }
    }

    [Fact]
    public async Task TheStoresLookForDownloads_PassesTheReadableFolderBy()
    {
        await AddAsync(Movie(), year: 1995);
        Started();
        await TurnOnAsync();
        _folder!.Dispose();
        File.Delete(Path.Combine(_directory, "data", "downloads.json"));

        var again = new DownloadStore(Path.Combine(_directory, "data", "downloads.json"), _preferences, _time, _logs.For<DownloadStore>());
        await again.LoadAsync(Token);

        Assert.False(DownloadPaths.IsSegment("Readable"));
        var found = Assert.Single(again.All);
        Assert.Equal("dl_m", found.Record.DownloadId);
        Assert.False(found.IsDamaged);
    }
}
