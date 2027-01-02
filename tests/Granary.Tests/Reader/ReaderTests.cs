using System.Net;
using System.Text.Json;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Auth;
using Granary.Core.Api.Ebooks;
using Granary.Core.Playback;
using Granary.Core.ViewModels.Reader;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Reader;

public sealed partial class ReaderTests
{
    private const string Info = "api/v2/catalog/items/book";
    private const string Capability = "api/v2/capabilities/ebooks";
    private const string Root = "api/v2/ebooks/book/";
    private const string Progress = Root + "progress";
    private const string Config = Root + "reader-config";
    private const string Notes = Root + "annotations";
    private const string Read = Root + "files/1/read";
    private const string Allowed = """
        {"allowed":true,"state":"available","ordered_progress":true,"reader_files":true,"guarded_config":true,
        "guarded_annotations":true,"kindle_conversion":true,"header":"X-Silo-Conversion","header_failed_value":"failed",
        "source_formats":["mobi","azw","azw3"],"served_format":"epub"}
        """;
    private const string Item = """
        {"content_id":"book","type":"ebook","title":"A book","status":"matched","versions":[
        {"file_id":"2","file_name":"book.pdf","container":"pdf"},{"file_id":"1","file_name":"book.epub","container":"epub"}]}
        """;
    private const string Defaults = """{"content_id":"book","config":{"settings":{"theme":"sepia"},"other":5}}""";
    private const string Saved = """
        {"progress":{"file_id":"2","content_id":"book","location":"page:4","progress":0.4,"updated_at":"2026-10-01T12:05:00.000Z"}}
        """;
    private const string Mark = """
        {"id":"a123","kind":"bookmark","content_id":"book","location":"fraction:0.25","note":"Bookmark","etag":"\"mark\""}
        """;
    private readonly BrowseFakeSilo _server = new();
    private readonly FakeSessionManager _session = BrowseFakeSilo.ReadySession();
    private readonly ManualTimeProvider _time = new();

    public ReaderTests()
    {
        _session.Account = new Account("42", "viewer", "v@example.com", "user", [], false, false, null);
        _server.Acting = _session;
        _server.Map(Info, Item).Map(Capability, Allowed).Map(Notes, """{"items":[]}""")
            .Map(Progress, request => BrowseFakeSilo.Json(request.Method == HttpMethod.Put ? Saved : "{}"))
            .Map(Config, _ => Versioned(Defaults, "config"))
            .Map(Read, _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Epub()) });
    }

    private static HttpResponseMessage Versioned(string body, string tag)
    {
        var reply = BrowseFakeSilo.Json(body);
        reply.Headers.ETag = new("\"" + tag + "\"");
        return reply;
    }

    private readonly ViewerStateChanges _changes = new(new PlaybackStops());

    private ReaderViewModel NewReader() =>
        new(_session, new ImmediateDispatcher(), _server.Catalog, new EbookApi(_server.Http, _time), _time, _changes);

    private async Task<ReaderViewModel> OpenAsync(string? fileId = null)
    {
        var vm = NewReader();
        await vm.OpenAsync("book", fileId);
        Assert.True(vm.Ready, vm.Error);
        return vm;
    }

    [Theory]
    [InlineData("ebook")]
    [InlineData("manga")]
    public async Task AReadableTitleOpensTheReaderWithoutStartingVideo(string kind)
    {
        var f = new ItemDetailFixture();
        var vm = await f.Get(Info, ItemDetailFixture.Ok(Item.Replace("ebook", kind, StringComparison.Ordinal)))
            .Get(ItemDetailFixture.SimilarPath("book"), ItemDetailFixture.Ok("""{"items":[]}""")).LoadAsync("book");
        Assert.True(vm.IsReadable);
        Assert.Equal("Read", vm.PlayButtonText);
        Assert.True(vm.PlayCommand.CanExecute(null));
        Assert.False(vm.StartOverCommand.CanExecute(null));
        vm.PlayCommand.Execute(null);
        Assert.Equal((AppRoute.Reader, (object?)"book"), Assert.Single(f.Navigation.Navigations));
    }

    [Fact]
    public async Task ReadUsesTheRequestedIdentityWhenDetailsHaveNoContentId()
    {
        var f = new ItemDetailFixture();
        string incomplete = Item.Replace("\"content_id\":\"book\",", "", StringComparison.Ordinal);
        var vm = await f.Get(Info, ItemDetailFixture.Ok(incomplete))
            .Get(ItemDetailFixture.SimilarPath("book"), ItemDetailFixture.Ok("""{"items":[]}""")).LoadAsync("book");
        Assert.True(vm.PlayCommand.CanExecute(null));
        vm.PlayCommand.Execute(null);
        Assert.Equal((AppRoute.Reader, (object?)"book"), Assert.Single(f.Navigation.Navigations));

        _server.Map(Info, incomplete);
        var reader = await OpenAsync();
        Assert.Equal("book", reader.ContentId);
        Assert.Single(_server.To(Read));
        await reader.CloseAsync();
    }

    [Fact]
    public async Task AnExplicitlyDifferentBookCannotSupplyTheRequestedFiles()
    {
        _server.Map(Info, Item.Replace("\"content_id\":\"book\"", "\"content_id\":\"other\"", StringComparison.Ordinal));
        var vm = NewReader();
        await vm.OpenAsync("book");
        Assert.False(vm.Ready);
        Assert.NotEmpty(vm.Error);
        Assert.Empty(_server.To(Read));
        await vm.CloseAsync();
    }

    [Fact]
    public async Task AFileBodyThatStopsArrivingReleasesTheReaderAndAllowsRetry()
    {
        var body = new StallingFile();
        _server.Map(Read, _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) });
        var vm = NewReader();
        var load = vm.OpenAsync("book");
        await body.Stalled.Task.WaitAsync(Token);
        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.False(load.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(1));
        await load.WaitAsync(Token);
        Assert.False(vm.Busy);
        Assert.NotEmpty(vm.Error);
        Assert.False(vm.Ready);
        _server.Map(Read, _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Epub()) });
        await vm.OpenAsync("book");
        Assert.True(vm.Ready);
        await vm.CloseAsync();
    }

    private sealed class StallingFile() : MemoryStream("PK"u8.ToArray())
    {
        public TaskCompletionSource Stalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int n = await base.ReadAsync(buffer, cancellationToken);
            if (n == 0)
            {
                Stalled.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            return n;
        }
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("2", false)]
    public async Task PageTurnsFollowTheReadingDirectionAndVerticalWritingOnlyAffectsText(string fileId, bool verticalTurnsLeft)
    {
        _server.Map(Root + "files/2/read",
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent("%PDF-1.7"u8.ToArray()) });
        var vm = await OpenAsync(fileId);
        Assert.False(vm.TurnsRightToLeft);

        Assert.PropertyChanged(vm, nameof(vm.TurnsRightToLeft), () => vm.ChangeSettings(vm.Settings with { Rtl = true }));
        Assert.True(vm.TurnsRightToLeft);
        vm.ChangeSettings(vm.Settings with { Rtl = false, WritingMode = "vertical-rl" });
        Assert.Equal(verticalTurnsLeft, vm.TurnsRightToLeft);
        vm.ChangeSettings(vm.Settings with { WritingMode = "horizontal-tb" });
        Assert.False(vm.TurnsRightToLeft);
        await vm.CloseAsync();
    }

    [Fact]
    public async Task MerelyOpeningAndClosingNeverOverwritesAStoredPosition()
    {
        _server.Map(Progress, Saved);
        var vm = await OpenAsync("1");
        Assert.Equal("book.epub", vm.File?.Name);
        Assert.Equal(0, vm.Progress);
        Assert.Equal("sepia", vm.Settings.Theme);
        Assert.Equal("A book", vm.Title);
        await vm.CloseAsync();
        Assert.Null(vm.Book);
        Assert.False(vm.Ready);
        Assert.All(_server.Requests, r =>
        {
            Assert.Equal(("42", "7"), (r.AsAccount, r.AsProfile));
            Assert.Equal(HttpMethod.Get, r.Method);
        });
    }

    [Fact]
    public async Task TheSavedFileWinsAndTheReturnedPositionBelongsToThatFileOnly()
    {
        _server.Map(Progress, Saved).Map(Root + "files/2/read",
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent("%PDF-1.7"u8.ToArray()) });
        var vm = await OpenAsync();
        Assert.Equal("2", vm.File?.Id);
        Assert.Equal(.4, vm.Progress);
        Assert.Equal("page:4", vm.Location);
        await vm.SwitchFileAsync("1");
        Assert.Equal("1", vm.File?.Id);
        Assert.Equal(0, vm.Progress);
        Assert.Empty(vm.Location);
        await vm.CloseAsync();
    }

    [Fact]
    public async Task ProgressFlushUsesTheMoveTimeAndDoesNotJumpToAnOlderOrNewerServerReply()
    {
        var vm = await OpenAsync();
        vm.Move(.23);
        _time.Advance(TimeSpan.FromMilliseconds(40));
        var moved = _time.GetUtcNow();
        vm.Move(.64);
        _time.Advance(TimeSpan.FromMilliseconds(180));
        await vm.FlushAsync();
        var put = Assert.Single(_server.To(Progress), r => r.Method == HttpMethod.Put);
        using var body = JsonDocument.Parse(put.Body!);
        Assert.Equal("1", body.RootElement.GetProperty("file_id").GetString());
        Assert.Equal(moved, body.RootElement.GetProperty("updated_at").GetDateTimeOffset());
        Assert.Equal("fraction:0.64", body.RootElement.GetProperty("location").GetString());
        Assert.Equal(.64, vm.Progress);
        _time.Advance(TimeSpan.FromMilliseconds(50));
        vm.Move(.72);
        await vm.CloseAsync();
        var closed = _server.To(Progress)[^1];
        using var flushed = JsonDocument.Parse(closed.Body!);
        Assert.Equal(_time.GetUtcNow(), flushed.RootElement.GetProperty("updated_at").GetDateTimeOffset());
    }

    [Fact]
    public async Task ReadingOnMakesTheRowsStaleOnceTheBookCloses()
    {
        var vm = await OpenAsync();
        vm.Move(.64);
        await vm.FlushAsync();
        Assert.Equal(0, _changes.Version);

        await vm.CloseAsync();

        Assert.Equal(1, _changes.Version);
    }

    [Fact]
    public async Task ReadingOnCountsAlsoWhenTheReaderIsRefusedBeforeItCloses()
    {
        var vm = await OpenAsync();
        vm.Move(.64);
        await vm.FlushAsync();
        _server.Map(Config, _ => BrowseFakeSilo.Problem(403, "denied"));
        vm.ChangeSettings(vm.Settings with { FontSize = 140 });

        await vm.FlushAsync();
        await vm.CloseAsync();

        Assert.Equal(1, _changes.Version);
    }

    [Fact]
    public async Task ABookOnlyLookedAtLeavesTheRowsAlone()
    {
        var vm = await OpenAsync();

        await vm.CloseAsync();

        Assert.Equal(0, _changes.Version);
    }

    [Fact]
    public async Task AnUnavailableReaderDoesNotAcquireAFile()
    {
        _server.Map(Capability, """{"allowed":false,"state":"disabled","reader_files":true}""");
        var vm = NewReader();
        await vm.OpenAsync("book");
        Assert.False(vm.Ready);
        Assert.NotEmpty(vm.Error);
        Assert.Empty(_server.To(Read));
        await vm.CloseAsync();
    }

    [Fact]
    public async Task CapabilityFlagsAreIndependentAndAMissingWriteFeatureStaysOff()
    {
        _server.Map(Capability, """{"allowed":true,"state":"available","reader_files":true}""");
        var vm = await OpenAsync();
        vm.Move(.35);
        vm.ChangeSettings(vm.Settings with { FontSize = 140 });
        Assert.False(vm.CanAnnotate);
        await vm.CloseAsync();
        Assert.Empty(_server.To(Config));
        Assert.Empty(_server.To(Notes));
        Assert.Empty(_server.To(Progress));
    }

    [Fact]
    public async Task AProfileChangeImmediatelyDropsTheBookAndPendingChanges()
    {
        var vm = await OpenAsync();
        vm.Move(.75);
        vm.ChangeSettings(vm.Settings with { Theme = "dark" });
        _session.ProfileId = "8";
        _session.RaiseChanged();
        Assert.Null(vm.Book);
        Assert.Empty(vm.Title);
        Assert.False(vm.Ready);
        _time.Advance(TimeSpan.FromSeconds(2));
        await vm.CloseAsync();
        Assert.DoesNotContain(_server.Requests, r => r.Method != HttpMethod.Get);
    }

    [Fact]
    public async Task AReadThatFinishesAfterCloseCannotBringTheBookBack()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.Map(Read, (_, _) =>
        {
            entered.TrySetResult();
            return reply.Task;
        });
        var vm = NewReader();
        var loading = vm.OpenAsync("book");
        await entered.Task.WaitAsync(Token);
        await vm.CloseAsync();
        reply.TrySetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Epub()) });
        await loading;
        Assert.Null(vm.Book);
        Assert.False(vm.Ready);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(536870913)]
    public async Task AnEmptyOrOversizedFileIsRejectedBeforeRendering(long length)
    {
        _server.Map(Read, _ =>
        {
            var body = new ByteArrayContent([]);
            body.Headers.ContentLength = length;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = body };
        });
        var vm = NewReader();
        await vm.OpenAsync("book");
        Assert.NotEmpty(vm.Error);
        Assert.False(vm.Ready);
        await vm.CloseAsync();
    }

    [Fact]
    public async Task KindleConversionFailuresAreNeverTreatedAsEpub()
    {
        _server.Map(Info, Item.Replace("epub", "azw3", StringComparison.Ordinal)).Map(Read, _ =>
        {
            var reply = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Epub()) };
            reply.Headers.Add("X-Silo-Conversion", "failed");
            return reply;
        });
        var vm = NewReader();
        await vm.OpenAsync("book", "1");
        Assert.NotEmpty(vm.Error);
        Assert.False(vm.Ready);
        await vm.CloseAsync();
    }
}
