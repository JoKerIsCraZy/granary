using System.Net;
using System.Net.Http.Headers;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Artwork;

/// <summary>
/// Loads artwork for display: from memory, then disk, then the network. Artwork URLs are presigned and public
/// (docs/api-contract.md, 7.10), so requests carry no credentials. Requests for one image share one download,
/// and a failed URL is not asked for again for <see cref="ArtworkLoaderOptions.FailureHold"/>. The work runs on
/// the thread pool, never on the thread of the caller (the UI thread).
/// </summary>
/// <remarks>
/// An image the server marks <c>immutable</c>, or that its name says never changes
/// (<see cref="ArtworkCacheKey.IsRevisioned"/>), is kept under its <see cref="ArtworkCacheKey"/>, in memory and on
/// disk across starts, so a renewed signature finds it. Any other image can be replaced in place: it stays in
/// memory only, under its full URL, which the server renews every 15 minutes.
/// <para>
/// Images on screen and prefetched images download side by side, each with their own limit, so a long
/// prefetch queue never delays what the user is looking at. An image is handed out as soon as it is in, and written to
/// disk after that.
/// </para>
/// </remarks>
public sealed class ArtworkLoader : IArtworkPrefetcher, IDisposable
{
    public const string HttpClientName = "Granary.Artwork";

    // Failed URLs are forgotten once their hold is over, when this many have piled up.
    private const int FailuresBeforePruning = 256;

    private readonly IHttpClientFactory _http;
    private readonly ArtworkDiskCache _disk;
    private readonly ILogger<ArtworkLoader> _logger;
    private readonly ArtworkLoaderOptions _options;
    private readonly TimeProvider _time;
    private readonly ArtworkMemoryCache _memory;
    private readonly ArtworkChunkPool _pool;
    private readonly SemaphoreSlim _downloads;
    private readonly Channel<PrefetchRequest> _prefetches = Channel.CreateUnbounded<PrefetchRequest>();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Load> _loads = new(StringComparer.Ordinal);
    // Images handed out whose files are still being written.
    private readonly Dictionary<string, Store> _stores = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _failedUntil = new(StringComparer.Ordinal);
    private bool _prefetching;

    public ArtworkLoader(
        IHttpClientFactory http,
        ArtworkDiskCache disk,
        ILogger<ArtworkLoader> logger,
        ArtworkLoaderOptions? options = null,
        TimeProvider? time = null)
    {
        _http = http;
        _disk = disk;
        _logger = logger;
        _options = options ?? new ArtworkLoaderOptions();
        _time = time ?? TimeProvider.System;
        _memory = new ArtworkMemoryCache(_options.MemoryCapacityBytes);
        // Enough for the images on their way while the cache lets go of as much: a full pool beside a full cache would keep
        // twice the memory for good.
        _pool = new ArtworkChunkPool(Math.Max(_options.MemoryCapacityBytes / 6, 64L * ArtworkChunkPool.ChunkSize));
        _downloads = new SemaphoreSlim(_options.MaxConcurrentDownloads);
    }

    /// <summary>
    /// The image at <paramref name="url"/>, lent to the caller, or null when it cannot be had (the reason is logged). Dispose
    /// the lease once the bytes are read.
    /// </summary>
    /// <remarks>Cancelling ends only this wait: the download goes on for other requests and the cache.</remarks>
    public Task<ArtworkLease?> GetAsync(Uri url, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        string key = ArtworkCacheKey.From(url);
        if (_memory.TryHold(key, out var cached) || _memory.TryHold(url.AbsoluteUri, out cached))
        {
            return Task.FromResult<ArtworkLease?>(new ArtworkLease(cached, wasKept: true));
        }
        return LendAsync(StartOrJoin(url, key, waiting: true), cancellationToken);
    }

    // The load's result carries a hold for this caller; a caller that stops waiting lets go of it when the load ends.
    private static async Task<ArtworkLease?> LendAsync(Task<ArtworkBytes?> load, CancellationToken cancellationToken)
    {
        try
        {
            return await load.WaitAsync(cancellationToken).ConfigureAwait(false) is { } bytes ? new ArtworkLease(bytes, bytes.IsFromDisk) : null;
        }
        catch (OperationCanceledException)
        {
            _ = load.ContinueWith(static ended => ended.Result?.Release(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            throw;
        }
    }

    /// <summary>The chunks images are held in, for tests.</summary>
    internal ArtworkChunkPool Pool => _pool;

    /// <summary>Completes when the images handed out so far are on disk, for tests.</summary>
    internal Task WhenStored
    {
        get
        {
            lock (_gate)
            {
                return Task.WhenAll(_stores.Values.Select(store => store.Completion.Task));
            }
        }
    }

    public void Prefetch(IEnumerable<Uri> urls, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(urls);
        StartPrefetching();
        foreach (var url in urls)
        {
            if (url is { IsAbsoluteUri: true })
            {
                _prefetches.Writer.TryWrite(new PrefetchRequest(url, cancellationToken));
            }
        }
    }

    /// <summary>Forgets a stored image that turned out to be unusable (it would not decode), so the next request downloads it again.</summary>
    public void Invalidate(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        string key = ArtworkCacheKey.From(url);
        lock (_gate)
        {
            // Its file may still be on the way: it goes once it is written (StoreAsync).
            if (_stores.TryGetValue(key, out var store))
            {
                store.IsForgotten = true;
            }
        }
        _memory.Remove(key);
        _memory.Remove(url.AbsoluteUri);
        _disk.Remove(key);
    }

    public void Dispose()
    {
        _prefetches.Writer.TryComplete();
        _lifetime.Cancel();
    }

    // A waiting caller gets a hold on the image with it; a prefetch, which only fills the cache, does not, and gets the
    // end of the whole load instead, its file written: the disk sets the pace of a long queue.
    private Task<ArtworkBytes?> StartOrJoin(Uri url, string key, bool waiting)
    {
        Load load;
        lock (_gate)
        {
            if (_loads.TryGetValue(key, out var running))
            {
                running.Waiters += waiting ? 1 : 0;
                return running.For(waiting);
            }
            // A load that finished since the caller looked keeps its image in memory.
            if (_memory.Contains(key) || _memory.Contains(url.AbsoluteUri))
            {
                if (!waiting)
                {
                    return Task.FromResult<ArtworkBytes?>(null);
                }
                if (_memory.TryHold(key, out var cached) || _memory.TryHold(url.AbsoluteUri, out cached))
                {
                    return Task.FromResult<ArtworkBytes?>(cached);
                }
            }
            // Held per URL: an expired signature fails, and the renewed URL for the same image must not wait.
            if (_failedUntil.TryGetValue(url.AbsoluteUri, out var until))
            {
                if (_time.GetUtcNow() < until)
                {
                    return Task.FromResult<ArtworkBytes?>(null);
                }
                _failedUntil.Remove(url.AbsoluteUri);
            }
            load = new Load { Waiters = waiting ? 1 : 0 };
            _loads[key] = load;
        }
        // Images on screen download beside the prefetches, each with their own limit.
        _ = Task.Run(() => RunAsync(url, key, onScreen: waiting, load));
        return load.For(waiting);
    }

    // Never throws: every waiter gets the image, with a hold of its own, or null.
    private async Task RunAsync(Uri url, string key, bool onScreen, Load load)
    {
        Loaded? result = null;
        try
        {
            result = await LoadAsync(url, key, onScreen, _lifetime.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // The path only: the query holds the signature.
            _logger.LogWarning("Artwork {Path} could not be loaded: {Failure}", url.AbsolutePath, ex.Message);
        }
        ArtworkBytes? shared = null;
        Store? store = null;
        lock (_gate)
        {
            _loads.Remove(key);
            if (result is { } loaded)
            {
                if (loaded.GoesToDisk && loaded.Bytes.TryHold())
                {
                    _stores[key] = store = new Store();
                }
                // A hold for every waiter before the cache takes over the load's own, which it may let go of at once.
                for (int i = 0; i < load.Waiters; i++)
                {
                    loaded.Bytes.TryHold();
                }
                shared = load.Waiters > 0 ? loaded.Bytes : null;
                _memory.Add(loaded.Identity, loaded.Bytes);
            }
            else if (!_lifetime.IsCancellationRequested)
            {
                HoldFailed(url.AbsoluteUri);
            }
        }
        load.Completion.SetResult(shared);
        if (store is not null)
        {
            await StoreAsync(key, result!.Bytes, store).ConfigureAwait(false);
        }
        load.End.SetResult(null);
    }

    // Writes an image that was handed out, and lets go of the hold taken for it. Never throws.
    private async Task StoreAsync(string key, ArtworkBytes bytes, Store store)
    {
        try
        {
            await _disk.WriteAsync(key, bytes, _lifetime.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Artwork could not be stored: {Failure}", ex.Message);
        }
        bytes.Release();
        try
        {
            lock (_gate)
            {
                _stores.Remove(key);
                if (store.IsForgotten)
                {
                    // Under the lock, so that no load finds the file in between.
                    _disk.Remove(key);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Artwork could not be forgotten: {Failure}", ex.Message);
        }
        finally
        {
            // Whatever failed, a load of the same image and the prefetches wait for this.
            store.Completion.SetResult();
        }
    }

    // Called under the lock.
    private void HoldFailed(string url)
    {
        var now = _time.GetUtcNow();
        if (_failedUntil.Count >= FailuresBeforePruning)
        {
            foreach (var (expired, _) in _failedUntil.Where(f => f.Value <= now).ToList())
            {
                _failedUntil.Remove(expired);
            }
        }
        _failedUntil[url] = now + _options.FailureHold;
    }

    // The image, held by the load, with the identity it is cached under.
    private async Task<Loaded?> LoadAsync(Uri url, string key, bool onScreen, CancellationToken cancellationToken)
    {
        // Pushed out of memory before its file was written: the file is there in a moment.
        Task stored = Task.CompletedTask;
        lock (_gate)
        {
            if (_stores.TryGetValue(key, out var store))
            {
                stored = store.Completion.Task;
            }
        }
        await stored.WaitAsync(cancellationToken).ConfigureAwait(false);
        // Only immutable images are on disk.
        if (await _disk.ReadAsync(key, _pool, cancellationToken).ConfigureAwait(false) is { } kept)
        {
            kept.IsFromDisk = true;
            return new Loaded(kept, key, GoesToDisk: false);
        }
        Download? download;
        if (onScreen)
        {
            await _downloads.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        try
        {
            download = await DownloadWithinTimeoutAsync(url, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (onScreen)
            {
                _downloads.Release();
            }
        }
        return download switch
        {
            null => null,
            { IsImmutable: true } => new Loaded(download.Data, key, GoesToDisk: true),
            _ => new Loaded(download.Data, url.AbsoluteUri, GoesToDisk: false),
        };
    }

    private async Task<Download?> DownloadWithinTimeoutAsync(Uri url, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(_options.DownloadTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            return await DownloadAsync(url, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Artwork {Path} did not arrive within {Timeout}", url.AbsolutePath, _options.DownloadTimeout);
            return null;
        }
    }

    private async Task<Download?> DownloadAsync(Uri url, CancellationToken cancellationToken)
    {
        using var client = _http.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, url)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        string? refusal = response switch
        {
            { IsSuccessStatusCode: false } => $"status {(int)response.StatusCode}",
            _ when !IsImageType(response.Content.Headers.ContentType?.MediaType) => "the answer is not an image",
            _ when response.Content.Headers.ContentLength > _options.MaxImageBytes => "the image is too large",
            _ => null,
        };
        ArtworkBytes? data = null;
        if (refusal is null)
        {
            // Null when the body is longer than allowed, which a missing or wrong Content-Length does not reveal.
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            data = await ArtworkBytes.ReadAsync(body, _options.MaxImageBytes, _pool, cancellationToken).ConfigureAwait(false);
        }
        if (data is null)
        {
            _logger.LogDebug("Artwork {Path} was refused: {Reason}", url.AbsolutePath, refusal ?? "the image is too large");
            return null;
        }
        data.MediaType = response.Content.Headers.ContentType?.MediaType;
        return new Download(data, IsImmutable(url, response.Headers.CacheControl));
    }

    // The server says so, or the name does, and nothing speaks against it: object storage hands out what was stored before Silo
    // Server 0.24 without a word on caching, and those posters were downloaded again after every start.
    private static bool IsImmutable(Uri url, CacheControlHeaderValue? caching) =>
        caching is not ({ NoCache: true } or { NoStore: true })
        && (caching?.Extensions.Any(e => string.Equals(e.Name, "immutable", StringComparison.OrdinalIgnoreCase)) == true
            || ArtworkCacheKey.IsRevisioned(url));

    // Object storage may label images generically; anything else (an HTML error page, JSON) is no image.
    private static bool IsImageType(string? mediaType) =>
        mediaType is null
        || mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
        || mediaType.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase)
        || mediaType.Equals("binary/octet-stream", StringComparison.OrdinalIgnoreCase);

    private void StartPrefetching()
    {
        lock (_gate)
        {
            if (_prefetching)
            {
                return;
            }
            _prefetching = true;
        }
        for (int i = 0; i < _options.PrefetchWorkers; i++)
        {
            _ = Task.Run(PrefetchAsync);
        }
    }

    private async Task PrefetchAsync()
    {
        try
        {
            await foreach (var request in _prefetches.Reader.ReadAllAsync(_lifetime.Token).ConfigureAwait(false))
            {
                if (request.CancellationToken.IsCancellationRequested)
                {
                    continue;
                }
                string key = ArtworkCacheKey.From(request.Url);
                if (!_memory.Contains(key) && !_memory.Contains(request.Url.AbsoluteUri) && !_disk.Contains(key))
                {
                    await StartOrJoin(request.Url, key, waiting: false).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
    }

    private readonly record struct PrefetchRequest(Uri Url, CancellationToken CancellationToken);

    private sealed record Download(ArtworkBytes Data, bool IsImmutable);

    private sealed record Loaded(ArtworkBytes Bytes, string Identity, bool GoesToDisk);

    // A load in flight, and how many callers wait for its image (a prefetch does not count).
    private sealed class Load
    {
        public TaskCompletionSource<ArtworkBytes?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The image is written as well, or was not to be; carries no image.</summary>
        public TaskCompletionSource<ArtworkBytes?> End { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Waiters { get; set; }

        public Task<ArtworkBytes?> For(bool waiting) => waiting ? Completion.Task : End.Task;
    }

    // The file of an image that was handed out, on its way to the disk.
    private sealed class Store
    {
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The image turned out unusable meanwhile: its file goes once it is written.</summary>
        public bool IsForgotten { get; set; }
    }
}
