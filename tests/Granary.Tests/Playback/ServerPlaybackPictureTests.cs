using System.Net;
using System.Text.RegularExpressions;
using Granary.Core.Api.Images;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using static Granary.Tests.Playback.ServerPlaybackFixture;

namespace Granary.Tests.Playback;

/// <summary>
/// The seek bar's pictures the server makes only once a file plays (docs/api-contract.md, 11.3 and 11.4): a chapter's and a
/// marked part's come over the control lane, as in the web player, and previews are asked for while there are none.
/// </summary>
public sealed class ServerPlaybackPictureTests
{
    private const string WatchPath = "api/v2/watch/" + MovieId;
    private const string TrickplayPath = WatchPath + "/trickplay";
    private const string TicketPath = "api/v2/playback/sessions/" + Session + "/control/ws-ticket";

    private readonly ServerPlaybackFixture _fixture = new();
    private readonly List<FakeRealtimeSocket> _sockets = [];

    private static string WithChapters(string? openingPicture = null, string? heistPicture = null)
    {
        string Picture(string? url) => url is null ? "" : $$""", "thumbnail_url": "{{url}}", "thumbnail_thumbhash": "read" """;
        string json = Regex.Replace(PlaybackPayloads.WatchStateOk, @"""chapters"": \[[^\]]*\]", $$"""
            "chapters": [
              { "index": 1, "title": "Opening", "start_seconds": 0, "end_seconds": 300 {{Picture(openingPicture)}} },
              { "index": 2, "title": "Heist", "start_seconds": 300, "end_seconds": 900 {{Picture(heistPicture)}} }
            ]
            """);
        Assert.Contains("Heist", json, StringComparison.Ordinal);
        return json;
    }

    private static Uri On(string path) => ArtworkUrl.Resolve(ScriptedSilo.Base, path)!;

    private static string Event(string name, string payload, string session = Session) =>
        $$"""{ "type": "event", "session_id": "{{session}}", "name": "{{name}}", "payload": {{payload}} }""";

    private static string ChapterPicture(int chapter, string url, string fileId = "42", string session = Session) => Event("chapter_thumbnail_ready",
        $$"""{ "session_id": "{{session}}", "file_id": {{fileId}}, "chapter_index": {{chapter}}, "thumbnail_url": "{{url}}", "thumbnail_thumbhash": "sent" }""",
        session);

    private static string IntroPicture => Event("marker_thumbnail_ready", $$"""
        { "session_id": "{{Session}}", "file_id": 42, "kind": "intro", "start_seconds": 0, "end_seconds": 90, "thumbnail_url": "/api/v2/artwork/intro" }
        """);

    private async Task<ServerPlayback> WithLaneAsync(bool untilFirstFrame = false)
    {
        _fixture.Silo.On(HttpMethod.Post, TicketPath, ScriptedSilo.Json(HttpStatusCode.OK,
            """{ "ticket": "t0k3n", "expires_in": 30, "max_connection_seconds": 14400, "protocol": "silo.playback-control.v2" }"""));
        _fixture.ControlLane = new PlaybackControlLane(new PlaybackControlApi(_fixture.Silo.Http), () =>
        {
            var socket = new FakeRealtimeSocket();
            _sockets.Add(socket);
            return socket;
        }, _fixture.Time, _fixture.Logs.For<PlaybackControlLane>());
        var playback = await _fixture.StartAsync();
        await Until(() => _sockets.Count == 1 && _sockets[0].Sent.Count == 1, "the lane's hello");
        if (!untilFirstFrame)
        {
            _fixture.Engine.RaiseState(Frame(12.5));
            await Until(() => Reads == 2, "the read after the first frame");
        }
        return playback;
    }

    // How often the file's watch detail was asked for: once to start, once after the first frame.
    private int Reads => _fixture.Silo.SentTo(HttpMethod.Get, WatchPath).Count;

    [Fact]
    public async Task AChaptersPicture_MadeWhileTheFilePlays_IsTakenAtOnce()
    {
        _fixture.Silo.On(HttpMethod.Get, WatchPath, Ok(WithChapters()));
        await using var playback = await WithLaneAsync();
        int changes = 0;
        playback.ChaptersChanged += (_, _) => changes++;

        _sockets[0].Push(ChapterPicture(2, "/api/v2/artwork/heist?exp=1&sig=a"));
        await Until(() => changes == 1, "the picture is taken");

        Assert.Equal(
            [new PlaybackChapter("Opening", 0, 300, null), new PlaybackChapter("Heist", 300, 900, On("/api/v2/artwork/heist?exp=1&sig=a"), "sent")],
            playback.Chapters);
        Assert.Single(_sockets[0].Sent);
        // Its address is good for a quarter of an hour only, so the picture itself is fetched now.
        Assert.Equal([On("/api/v2/artwork/heist?exp=1&sig=a")], _fixture.Artwork.Urls);
    }

    [Fact]
    public async Task PicturesOfAnotherFileOrSession_AndOnesThatCannotBeShown_AreLeftAlone()
    {
        _fixture.Silo.On(HttpMethod.Get, WatchPath, Ok(WithChapters()));
        await using var playback = await WithLaneAsync();
        int changes = 0;
        playback.ChaptersChanged += (_, _) => changes++;

        _sockets[0].Push(ChapterPicture(1, "/api/v2/artwork/a", fileId: "99"));
        _sockets[0].Push(ChapterPicture(1, "/api/v2/artwork/b", session: OtherSession));
        _sockets[0].Push(ChapterPicture(1, "//elsewhere.example.test/c"));
        _sockets[0].Push(ChapterPicture(7, "/api/v2/artwork/d"));
        _sockets[0].Push(Event("chapter_thumbnail_ready", """{ "file_id": 42, "chapter_index": "1", "thumbnail_url": 5 }"""));
        _sockets[0].Push(ChapterPicture(2, "/api/v2/artwork/heist"));
        await Until(() => changes > 0, "the last picture is taken");

        Assert.Equal(1, changes);
        Assert.Equal([null, On("/api/v2/artwork/heist")], playback.Chapters.Select(c => c.ThumbnailUrl));
        Assert.DoesNotContain(On("/api/v2/artwork/a"), _fixture.Artwork.Urls);
    }

    [Fact]
    public async Task PicturesMadeByTheFirstFrame_ComeWithTheReadThatFollowsIt()
    {
        _fixture.Silo.On(HttpMethod.Get, WatchPath, Ok(WithChapters()), Ok(WithChapters(openingPicture: "/api/v2/artwork/opening")));
        var playback = await _fixture.StartAsync();
        int changes = 0;
        playback.ChaptersChanged += (_, _) => changes++;
        Assert.All(playback.Chapters, chapter => Assert.Null(chapter.ThumbnailUrl));

        _fixture.Engine.RaiseState(Frame(12.5));
        await Until(() => changes == 1, "the read chapters are taken");

        Assert.Equal([On("/api/v2/artwork/opening"), null], playback.Chapters.Select(c => c.ThumbnailUrl));
    }

    [Fact]
    public async Task AReadOnItsWay_KeepsThePicturesThatCameMeanwhile_AndBringsTheNewestAddresses()
    {
        var reread = new TaskCompletionSource();
        string read = WithChapters(openingPicture: "/api/v2/artwork/opening?sig=new").Replace("https://images.example.test/intro.webp", "", StringComparison.Ordinal);
        _fixture.Silo.On(HttpMethod.Get, WatchPath, Ok(WithChapters(openingPicture: "/api/v2/artwork/opening?sig=old")), After(reread.Task, Ok(read)));
        await using var playback = await WithLaneAsync(untilFirstFrame: true);
        int changes = 0;
        playback.ChaptersChanged += (_, _) => changes++;
        _sockets[0].Push(ChapterPicture(2, "/api/v2/artwork/heist"));
        _sockets[0].Push(IntroPicture);
        await Until(() => playback.Markers[0].ThumbnailUrl == On("/api/v2/artwork/intro"), "the pictures are taken");
        Assert.Equal(1, changes);

        _fixture.Engine.RaiseState(Frame(12.5));
        reread.SetResult();
        await Until(() => changes == 2, "the read is taken");

        Assert.Equal([On("/api/v2/artwork/opening?sig=new"), On("/api/v2/artwork/heist")], playback.Chapters.Select(c => c.ThumbnailUrl));
        Assert.Equal(On("/api/v2/artwork/intro"), Assert.Single(playback.Markers).ThumbnailUrl);
    }

    [Fact]
    public async Task PicturesMadeWhileTheLaneWasGone_AreReadOnceItIsBack()
    {
        _fixture.Silo.On(HttpMethod.Get, WatchPath, Ok(WithChapters()), Ok(WithChapters()),
            Ok(WithChapters(openingPicture: "/api/v2/artwork/opening", heistPicture: "/api/v2/artwork/heist")));
        await using var playback = await WithLaneAsync();

        await LoseTheLaneAsync(1);
        await Until(() => playback.Chapters.All(c => c.ThumbnailUrl is not null), "the pictures are read");
        Assert.Equal(3, Reads);

        // Nothing is missing any more, so the next time asks for nothing. The lane gets events only after it told that it is open.
        await LoseTheLaneAsync(2);
        _sockets[2].Push(ChapterPicture(2, "/api/v2/artwork/heist?sig=sent"));
        await Until(() => playback.Chapters[1].ThumbnailUrl == On("/api/v2/artwork/heist?sig=sent"), "an event on the new lane");
        Assert.Equal(3, Reads);
    }

    [Fact]
    public async Task AReadThatTookLongerThanANewerOne_IsLeftOut()
    {
        var first = new TaskCompletionSource();
        _fixture.Silo.On(HttpMethod.Get, WatchPath, Ok(WithChapters()),
            After(first.Task, Ok(WithChapters(openingPicture: "/api/v2/artwork/opening?sig=old"))),
            Ok(WithChapters(openingPicture: "/api/v2/artwork/opening?sig=new")));
        await using var playback = await WithLaneAsync();
        await LoseTheLaneAsync(1);
        await Until(() => playback.Chapters[0].ThumbnailUrl == On("/api/v2/artwork/opening?sig=new"), "the newer read is taken");

        first.SetResult();
        await Until(() => _fixture.Logs.Lines.Any(l => l.Contains("older read", StringComparison.Ordinal)), "the older read came");

        Assert.Equal(On("/api/v2/artwork/opening?sig=new"), playback.Chapters[0].ThumbnailUrl);
    }

    [Fact]
    public async Task AMarkedPartsPicture_MadeWhileTheFilePlays_IsTakenAtOnce()
    {
        string bare = PlaybackPayloads.WatchStateOk.Replace("https://images.example.test/intro.webp", "", StringComparison.Ordinal);
        _fixture.Silo.On(HttpMethod.Get, WatchPath, Ok(bare));
        await using var playback = await WithLaneAsync();
        int changes = 0;
        playback.MarkersChanged += (_, _) => changes++;
        Assert.Null(Assert.Single(playback.Markers).ThumbnailUrl);

        _sockets[0].Push(Event("marker_thumbnail_ready", $$"""
            { "session_id": "{{Session}}", "file_id": 42, "kind": "credits", "start_seconds": 0, "end_seconds": 90, "thumbnail_url": "/api/v2/artwork/no" }
            """));
        _sockets[0].Push(IntroPicture);
        await Until(() => changes > 0, "the picture is taken");

        Assert.Equal(1, changes);
        Assert.Equal(On("/api/v2/artwork/intro"), Assert.Single(playback.Markers).ThumbnailUrl);
        Assert.Equal([On("/api/v2/artwork/intro")], _fixture.Artwork.Urls);
        // The server sends these only to a start that asked for them.
        Assert.Contains("marker_thumbnails_v1",
            _fixture.Body(HttpMethod.Post, StartPath).GetProperty("client_features").EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public async Task PreviewsMadeWhileTheFilePlays_AreFound()
    {
        _fixture.Silo.On(HttpMethod.Get, TrickplayPath, ScriptedSilo.Problem(404, "not_found"), Ok(Manifest()));
        var playback = await _fixture.PlayingAsync();
        int changes = 0;
        playback.TrickplayChanged += (_, _) => changes++;

        await _fixture.AdvanceAsync(TrickplayReads.WhileNone - TimeSpan.FromSeconds(1));
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, TrickplayPath));
        await _fixture.AdvanceAsync(TimeSpan.FromSeconds(1));
        await Until(() => _fixture.Silo.SentTo(HttpMethod.Get, TrickplayPath).Count == 1, "the previews are asked for");
        Assert.Null(playback.Trickplay);

        await Until(() => AskedAgain(2), "they are asked for again");
        await Until(() => changes == 1, "the previews are taken");
        Assert.Equal(90, playback.Trickplay!.Count);
    }

    [Fact]
    public async Task ListedPreviewsThatAreGone_AreAskedForAgain()
    {
        _fixture.Silo.On(HttpMethod.Get, WatchPath, Ok(PlaybackPayloads.WatchStateOk.Replace(
            "\"trickplay_available\": false", "\"trickplay_available\": true", StringComparison.Ordinal)));
        _fixture.Silo.On(HttpMethod.Get, TrickplayPath, ScriptedSilo.Problem(404, "not_found"), Ok(Manifest()));
        var playback = await _fixture.PlayingAsync();
        await Until(() => _fixture.Silo.SentTo(HttpMethod.Get, TrickplayPath).Count == 1, "the previews are asked for");

        await Until(() => AskedAgain(2), "they are asked for again");
        await Until(() => playback.Trickplay is not null, "the previews are taken");
    }

    [Fact]
    public async Task AStoppedPlay_AsksForNoPreviews()
    {
        var playback = await _fixture.PlayingAsync();

        await playback.DisposeAsync();
        await _fixture.AdvanceAsync(TrickplayReads.WhileNone * 3);

        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, TrickplayPath));
    }

    // The server closes the lane, and a new one says hello: its wait starts on another thread, so the clock moves until it did.
    private async Task LoseTheLaneAsync(int times)
    {
        _sockets[^1].Close();
        await Until(() =>
        {
            if (_sockets.Count <= times)
            {
                _fixture.Time.Advance(TimeSpan.FromSeconds(1));
            }
            return _sockets.Count > times && _sockets[times].Sent.Count == 1;
        }, "the lane is back");
    }

    // The wait starts only once the answer before it is taken, which happens on another thread: the clock moves until it did.
    private bool AskedAgain(int times)
    {
        if (_fixture.Silo.SentTo(HttpMethod.Get, TrickplayPath).Count < times)
        {
            _fixture.Time.Advance(TrickplayReads.WhileNone);
        }
        return _fixture.Silo.SentTo(HttpMethod.Get, TrickplayPath).Count >= times;
    }

    private string Manifest()
    {
        string expires = _fixture.Time.GetUtcNow().AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
        return $$"""
            { "file_id": "42", "interval_ms": 10000, "thumbnail_width": 320, "thumbnail_height": 180, "tile_columns": 10,
              "tile_rows": 10, "thumbnail_count": 90, "sheets": [ { "index": 0, "url": "/api/v2/artwork/t0?exp=1&sig=a" } ],
              "expires_at": "{{expires}}" }
            """;
    }
}
