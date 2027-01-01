using System.Net;
using System.Net.Http.Headers;
using Granary.Core.Artwork;
using Granary.Tests.Auth;
using Granary.Tests.Fakes;

namespace Granary.Tests.Artwork;

public sealed class ArtworkLoaderTests : IAsyncDisposable
{
    private static readonly Uri Poster = new("https://nas.example/api/v2/artwork/movies/949/poster/w342.ab12.webp?exp=1&sig=a");
    private static readonly Uri RenewedPoster = new("https://nas.example/api/v2/artwork/movies/949/poster/w342.ab12.webp?exp=2&sig=b");
    private static readonly Uri Still = new("https://nas.example/api/v2/artwork/episodes/1/w400.cd34.webp?exp=1&sig=c");
    private static readonly byte[] PosterBytes = [0x52, 0x49, 0x46, 0x46, 1, 2, 3];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "granary-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new();
    private readonly LogSink _logs = new();
    private readonly List<ArtworkLoader> _loaders = [];
    private readonly ArtworkServer _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        foreach (var loader in _loaders)
        {
            loader.Dispose();
            // An image is written after it was handed out: none may still be on its way as the directory goes.
            await loader.WhenStored;
        }
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Get_DownloadsAnImageOnce_AndServesItFromMemoryAfterwards()
    {
        var loader = Create();

        var first = await loader.GetAsync(Poster, Token);
        var second = await loader.GetAsync(Poster, Token);

        Assert.Equal(PosterBytes, Read(first));
        Assert.Same(first!.Bytes, second!.Bytes);
        Assert.Equal(1, _server.Requests);
    }

    [Fact]
    public async Task Get_FindsTheImageAgain_WhenItsSignatureWasRenewed()
    {
        var loader = Create();

        await loader.GetAsync(Poster, Token);
        var renewed = await loader.GetAsync(RenewedPoster, Token);

        Assert.Equal(PosterBytes, Read(renewed));
        Assert.Equal(1, _server.Requests);
    }

    [Fact]
    public async Task Get_JoinsADownloadThatIsAlreadyRunning()
    {
        var gate = _server.Hold();
        var loader = Create();

        var first = loader.GetAsync(Poster, Token);
        var second = loader.GetAsync(Poster, Token);
        gate.SetResult();

        Assert.Same((await first)!.Bytes, (await second)!.Bytes);
        Assert.Equal(1, _server.Requests);
    }

    [Fact]
    public async Task Get_AsksForHttp2WithoutCredentials()
    {
        await Create().GetAsync(Poster, Token);

        var request = Assert.Single(_server.Sent);
        Assert.Equal(HttpVersion.Version20, request.Version);
        Assert.Equal(HttpVersionPolicy.RequestVersionOrLower, request.VersionPolicy);
        Assert.Null(request.Headers.Authorization);
    }

    [Fact]
    public async Task ImmutableImages_AreKeptOnDiskForTheNextStart()
    {
        var loader = Create();
        await loader.GetAsync(Poster, Token);
        await loader.WhenStored;

        var again = await Create().GetAsync(RenewedPoster, Token);

        Assert.Equal(PosterBytes, Read(again));
        Assert.Equal(1, _server.Requests);
    }

    // A slow or busy disk (a hard disk, a virus scanner looking at each new file) must not hold back the picture.
    [Fact]
    public async Task AnImage_IsHandedOut_BeforeItIsOnDisk()
    {
        using var disk = new HeldDisk();
        var loader = Create(diskTime: disk);

        var shown = await loader.GetAsync(Poster, Token).WaitAsync(TimeSpan.FromSeconds(5), Token);

        Assert.Equal(PosterBytes, Read(shown));
        Assert.False(loader.WhenStored.IsCompleted);
        disk.Release();
        await loader.WhenStored;
        Assert.Equal(PosterBytes, Read(await Create().GetAsync(Poster, Token)));
        Assert.Equal(1, _server.Requests);
    }

    [Fact]
    public async Task AnImageLeavingMemory_BeforeItIsOnDisk_IsReadFromThereInsteadOfDownloadedAgain()
    {
        using var disk = new HeldDisk();
        // Room for one image at a time.
        var loader = Create(new ArtworkLoaderOptions { MemoryCapacityBytes = ArtworkChunkPool.ChunkSize }, disk);
        await loader.GetAsync(Poster, Token);
        await loader.GetAsync(Still, Token);

        var again = loader.GetAsync(Poster, Token);
        disk.Release();

        Assert.Equal(PosterBytes, Read(await again));
        Assert.Equal(2, _server.Requests);
    }

    // An image that would not decode is forgotten while its file is still being written: the file must not bring it back.
    [Fact]
    public async Task Invalidate_ForgetsAnImageStillOnItsWayToTheDisk()
    {
        using var disk = new HeldDisk();
        var loader = Create(diskTime: disk);
        await loader.GetAsync(Poster, Token);

        loader.Invalidate(Poster);
        var again = loader.GetAsync(Poster, Token);
        disk.Release();

        Assert.NotNull(await again);
        Assert.Equal(2, _server.Requests);
    }

    [Fact]
    public async Task Prefetch_WaitsForTheDisk_BeforeItFetchesMore()
    {
        using var disk = new HeldDisk();
        var loader = Create(new ArtworkLoaderOptions { PrefetchWorkers = 1 }, disk);
        var answers = _server.Hold();

        loader.Prefetch([Poster, Still], Token);
        await AuthPipeline.Eventually(() => _server.Requests == 1);
        // Joins the prefetch, which hands the image out while its file waits.
        var shown = loader.GetAsync(Poster, Token);
        answers.SetResult();
        Assert.NotNull(await shown);
        Assert.Equal(1, _server.Requests);

        disk.Release();
        await AuthPipeline.Eventually(() => _server.Requests == 2);
        // Through before the test's folder goes.
        Assert.NotNull(await loader.GetAsync(Still, Token));
    }

    [Fact]
    public async Task ImagesThatMayChange_StayOnlyInMemory()
    {
        _server.CacheControl = "private, no-cache";
        await Create().GetAsync(Poster, Token);

        await Create().GetAsync(Poster, Token);

        Assert.Equal(2, _server.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("max-age=14400")]
    public async Task AnImageWhoseNameNeverChanges_IsKeptOnDisk_ThoughTheStorageDoesNotSaySo(string? cacheControl)
    {
        // Object storage hands out what was stored before Silo Server 0.24 without a Cache-Control of its own.
        _server.CacheControl = cacheControl;
        var loader = Create();
        await loader.GetAsync(Poster, Token);
        await loader.WhenStored;

        var renewed = await Create().GetAsync(RenewedPoster, Token);

        Assert.Equal(PosterBytes, Read(renewed));
        Assert.Equal(1, _server.Requests);
    }

    [Theory]
    [InlineData("library-posters/7.webp", null)]
    [InlineData("library-posters/7.webp", "max-age=14400")]
    [InlineData("movies/949/poster/w342.ab12.webp", "no-store")]
    [InlineData("movies/949/poster/w342.ab12.webp", "no-store, immutable")]
    public async Task AnImageThatCanBeReplaced_OrMayNotBeStored_StaysOffTheDisk(string key, string? cacheControl)
    {
        _server.CacheControl = cacheControl;
        var image = new Uri($"https://nas.example/api/v2/artwork/{key}?exp=1&sig=a");
        var loader = Create();
        await loader.GetAsync(image, Token);
        await loader.WhenStored;

        await Create().GetAsync(image, Token);

        Assert.Equal(2, _server.Requests);
    }

    [Fact]
    public async Task ALease_TellsWhetherTheImageWasOnThisPc()
    {
        var loader = Create();

        Assert.False((await loader.GetAsync(Poster, Token))!.WasKept);
        Assert.True((await loader.GetAsync(Poster, Token))!.WasKept);
        await loader.WhenStored;
        Assert.True((await Create().GetAsync(Poster, Token))!.WasKept);
    }

    [Fact]
    public async Task ImagesThatMayChange_AreAskedForAgain_UnderARenewedSignature()
    {
        // Replaced in place, such an image gets a new URL every 15 minutes (docs/api-contract.md, 7.10).
        _server.CacheControl = "private, no-cache";
        var loader = Create();

        await loader.GetAsync(Poster, Token);
        await loader.GetAsync(Poster, Token);
        Assert.Equal(1, _server.Requests);

        await loader.GetAsync(RenewedPoster, Token);
        Assert.Equal(2, _server.Requests);
    }

    [Fact]
    public async Task AFailedImage_IsNotAskedForAgainForAMinute()
    {
        _server.Status = HttpStatusCode.NotFound;
        var loader = Create();

        Assert.Null(await loader.GetAsync(Poster, Token));
        Assert.Null(await loader.GetAsync(Poster, Token));
        Assert.Equal(1, _server.Requests);

        _time.Advance(TimeSpan.FromMinutes(1));
        _server.Status = HttpStatusCode.OK;

        Assert.NotNull(await loader.GetAsync(Poster, Token));
        Assert.Equal(2, _server.Requests);
        Assert.DoesNotContain("sig=", _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedUrl_DoesNotHoldBackItsRenewedUrl()
    {
        // An expired signature answers 404; the card then brings a fresh URL for the same image.
        _server.Status = HttpStatusCode.NotFound;
        var loader = Create();
        Assert.Null(await loader.GetAsync(Poster, Token));

        _server.Status = HttpStatusCode.OK;

        Assert.NotNull(await loader.GetAsync(RenewedPoster, Token));
        Assert.Equal(2, _server.Requests);
    }

    [Fact]
    public async Task TransportFailures_AreLoggedWithoutTheSignature()
    {
        _server.Failure = new HttpRequestException("connection reset");
        var loader = Create();

        Assert.Null(await loader.GetAsync(Poster, Token));

        Assert.Contains(_logs.Lines, l => l.Contains(Poster.AbsolutePath, StringComparison.Ordinal) && l.Contains("connection reset", StringComparison.Ordinal));
        Assert.DoesNotContain("sig=", _logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStalledDownload_GivesUpAfterTheTimeout()
    {
        // Headers arrived, then nothing: a NAS that rebooted mid-answer. HttpClient's own timeout has ended by then.
        _server.StallsBody = true;
        var loader = Create(new ArtworkLoaderOptions { DownloadTimeout = TimeSpan.FromSeconds(30) });

        var load = loader.GetAsync(Poster, Token);
        await _time.WaitForTimerAsync(Token);
        _time.Advance(TimeSpan.FromSeconds(30));

        Assert.Null(await load.WaitAsync(TimeSpan.FromSeconds(5), Token));
    }

    [Fact]
    public async Task Get_DoesNotNeedTheCallersThread()
    {
        // The UI thread calls GetAsync; disk and network work must not queue up on it.
        Task<ArtworkLease?> load;
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new NeverRunsContext());
        try
        {
            load = Create().GetAsync(Poster, Token);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.NotNull(await load.WaitAsync(TimeSpan.FromSeconds(5), Token));
    }

    [Fact]
    public async Task AnswersThatAreNoImage_AreRefused()
    {
        _server.ContentType = "text/html";
        var loader = Create();

        Assert.Null(await loader.GetAsync(Poster, Token));
    }

    // What the server said the image is goes with its bytes: a preset avatar is drawn as SVG only when labelled so.
    [Fact]
    public async Task TheAnswersMediaType_StaysWithTheBytes()
    {
        _server.ContentType = "image/svg+xml";
        var loader = Create();

        using var image = await loader.GetAsync(Poster, Token);

        Assert.Equal("image/svg+xml", image!.Bytes.MediaType);
    }

    [Fact]
    public async Task ImagesLargerThanTheLimit_AreRefused()
    {
        var loader = Create(new ArtworkLoaderOptions { MaxImageBytes = PosterBytes.Length - 1 });

        Assert.Null(await loader.GetAsync(Poster, Token));
    }

    [Fact]
    public async Task ImagesLargerThanTheLimit_AreRefused_WhenTheServerSendsNoLength()
    {
        _server.SendsLength = false;
        var loader = Create(new ArtworkLoaderOptions { MaxImageBytes = PosterBytes.Length - 1 });

        Assert.Null(await loader.GetAsync(Poster, Token));
    }

    [Fact]
    public async Task ACancelledRequest_LeavesTheDownloadRunningForOthers()
    {
        var gate = _server.Hold();
        var loader = Create();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var abandoned = loader.GetAsync(Poster, cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned);
        gate.SetResult();

        Assert.NotNull(await loader.GetAsync(Poster, Token));
        Assert.Equal(1, _server.Requests);
    }

    [Fact]
    public async Task Prefetch_FetchesImagesBeforeTheyAreShown()
    {
        var loader = Create();

        loader.Prefetch([Poster, Still], Token);
        await AuthPipeline.Eventually(() => _server.Requests == 2);

        Assert.NotNull(await loader.GetAsync(Poster, Token));
        Assert.NotNull(await loader.GetAsync(Still, Token));
        Assert.Equal(2, _server.Requests);
    }

    [Fact]
    public async Task Prefetch_SkipsABatchThatWasCancelled()
    {
        var loader = Create(new ArtworkLoaderOptions { PrefetchWorkers = 1 });
        using var stale = new CancellationTokenSource();
        await stale.CancelAsync();

        loader.Prefetch([Poster], stale.Token);
        loader.Prefetch([Still], Token);
        await AuthPipeline.Eventually(() => _server.Requests == 1);
        await loader.GetAsync(Still, Token);

        Assert.Equal(Still.AbsolutePath, Assert.Single(_server.Sent).RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Prefetch_DoesNotDownloadImagesThatAreAlreadyStored()
    {
        var before = Create();
        await before.GetAsync(Poster, Token);
        await before.WhenStored;
        var loader = Create(new ArtworkLoaderOptions { PrefetchWorkers = 1 });

        loader.Prefetch([Poster, Still], Token);
        await AuthPipeline.Eventually(() => _server.Requests == 2);
        await loader.GetAsync(Still, Token);

        Assert.Equal(Still.AbsolutePath, _server.Sent[^1].RequestUri!.AbsolutePath);
        Assert.Equal(2, _server.Requests);
    }

    [Fact]
    public async Task Invalidate_ForgetsAnImageThatCouldNotBeShown()
    {
        var loader = Create();
        await loader.GetAsync(Poster, Token);

        loader.Invalidate(Poster);
        await loader.GetAsync(Poster, Token);

        Assert.Equal(2, _server.Requests);
    }

    [Fact]
    public async Task AnImageLeavingTheCache_GivesItsChunksToTheNext_OnceItsLeasesEnd()
    {
        // Room for one image at a time: each new one pushes the last out.
        var loader = Create(new ArtworkLoaderOptions { MemoryCapacityBytes = ArtworkChunkPool.ChunkSize });
        var poster = await loader.GetAsync(Poster, Token);
        var chunk = OnlyChunk(poster);

        var still = await loader.GetAsync(Still, Token);

        Assert.Equal(PosterBytes, Read(poster));
        Assert.NotSame(chunk, OnlyChunk(still));
        await loader.WhenStored;
        poster!.Dispose();
        still!.Dispose();
        _server.Body = [9, 8, 7];
        var next = await loader.GetAsync(new Uri("https://nas.example/api/v2/artwork/movies/1/poster/w342.ef56.webp?exp=1&sig=d"), Token);

        Assert.Same(chunk, OnlyChunk(next));
        Assert.Equal([9, 8, 7], Read(next));
    }

    [Fact]
    public async Task ACallerThatStoppedWaiting_LetsGoOfItsShare_WhenTheDownloadEnds()
    {
        var gate = _server.Hold();
        var loader = Create(new ArtworkLoaderOptions { MemoryCapacityBytes = ArtworkChunkPool.ChunkSize });
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var abandoned = loader.GetAsync(Poster, cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned);

        gate.SetResult();
        using (var poster = await loader.GetAsync(Poster, Token))
        {
            loader.Invalidate(Poster);
        }

        // Only once the abandoned caller's share is let go too is the image's chunk free again.
        await AuthPipeline.Eventually(() => loader.Pool.FreeChunks == 1);
    }

    [Fact]
    public async Task TwoCallersOfOneDownload_EachHoldTheImage_UntilBothLetGo()
    {
        var gate = _server.Hold();
        var loader = Create();
        var first = loader.GetAsync(Poster, Token);
        var second = loader.GetAsync(Poster, Token);
        gate.SetResult();
        var one = await first;
        var two = await second;
        await loader.WhenStored;

        loader.Invalidate(Poster);
        one!.Dispose();

        Assert.Equal(0, loader.Pool.FreeChunks);
        Assert.Equal(PosterBytes, Read(two));
        two!.Dispose();
        Assert.Equal(1, loader.Pool.FreeChunks);
    }

    [Fact]
    public async Task APrefetchedImage_IsHeldByTheCacheAlone()
    {
        var loader = Create();
        loader.Prefetch([Poster], Token);
        await AuthPipeline.Eventually(() => _server.Requests == 1);
        using (var shown = await loader.GetAsync(Poster, Token))
        {
            Assert.Equal(PosterBytes, Read(shown));
        }
        await loader.WhenStored;

        loader.Invalidate(Poster);

        Assert.Equal(1, loader.Pool.FreeChunks);
    }

    private static byte[] OnlyChunk(ArtworkLease? lease)
    {
        Assert.NotNull(lease);
        Assert.True(System.Runtime.InteropServices.MemoryMarshal.TryGetArray(Assert.Single(lease.Bytes.Chunks), out var segment));
        return segment.Array!;
    }

    private ArtworkLoader Create(ArtworkLoaderOptions? options = null, TimeProvider? diskTime = null)
    {
        var loader = new ArtworkLoader(
            new SingleClientFactory(_server),
            new ArtworkDiskCache(_directory, 1024 * 1024, _logs.For<ArtworkDiskCache>(), diskTime ?? _time),
            _logs.For<ArtworkLoader>(),
            options,
            _time);
        _loaders.Add(loader);
        return loader;
    }

    private static byte[] Read(ArtworkLease? artwork)
    {
        Assert.NotNull(artwork);
        using var stream = artwork.Bytes.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>A disk whose first write ends only once the test lets it: the cache dates a file by this clock, after writing it.</summary>
    private sealed class HeldDisk : TimeProvider, IDisposable
    {
        private readonly ManualResetEventSlim _released = new();
        private int _asked;

        public void Release() => _released.Set();

        public override DateTimeOffset GetUtcNow()
        {
            if (Interlocked.Increment(ref _asked) == 1)
            {
                _released.Wait(TimeSpan.FromSeconds(10));
            }
            return DateTimeOffset.UnixEpoch;
        }

        public void Dispose() => _released.Set();
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal(ArtworkLoader.HttpClientName, name);
            return new HttpClient(handler, disposeHandler: false);
        }
    }

    /// <summary>Serves <see cref="PosterBytes"/> for every path, as the test configures it.</summary>
    private sealed class ArtworkServer : HttpMessageHandler
    {
        private readonly Lock _gate = new();
        private readonly List<HttpRequestMessage> _sent = [];
        private TaskCompletionSource? _hold;

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public string ContentType { get; set; } = "image/webp";

        public string? CacheControl { get; set; } = "private, max-age=3600, immutable";

        public bool SendsLength { get; set; } = true;

        public byte[] Body { get; set; } = PosterBytes;

        /// <summary>Sends the headers, then never a byte of the body.</summary>
        public bool StallsBody { get; set; }

        /// <summary>Thrown instead of answering.</summary>
        public Exception? Failure { get; set; }

        public int Requests
        {
            get
            {
                lock (_gate)
                {
                    return _sent.Count;
                }
            }
        }

        public IReadOnlyList<HttpRequestMessage> Sent
        {
            get
            {
                lock (_gate)
                {
                    return [.. _sent];
                }
            }
        }

        /// <summary>Holds every answer until the test completes the returned source.</summary>
        public TaskCompletionSource Hold() => _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _sent.Add(request);
            }
            if (_hold is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken);
            }
            if (Failure is { } failure)
            {
                throw failure;
            }
            HttpContent content = StallsBody ? new StreamContent(new StalledStream())
                : SendsLength ? new ByteArrayContent(Body)
                : new StreamContent(new UnknownLengthStream(Body));
            content.Headers.ContentType = new MediaTypeHeaderValue(ContentType);
            var response = new HttpResponseMessage(Status) { Content = content, Version = request.Version };
            response.Headers.CacheControl = CacheControl is null ? null : CacheControlHeaderValue.Parse(CacheControl);
            return response;
        }
    }

    /// <summary>A body that never arrives: reads wait until they are cancelled.</summary>
    private sealed class StalledStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <summary>Runs nothing that is posted to it, like a UI thread that is busy.</summary>
    private sealed class NeverRunsContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();
    }

    /// <summary>A stream that cannot tell its length, like a chunked answer.</summary>
    private sealed class UnknownLengthStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
    }
}
