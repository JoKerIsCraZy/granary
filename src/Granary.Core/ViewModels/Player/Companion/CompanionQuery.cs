using Granary.Core.Api;
using Granary.Core.Playback;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// A read of the companion's: it tries again when the server is busy, and reads on every 3 s while the answer says that
/// the server still works on it. An answer stays when a later read fails.
/// </summary>
/// <param name="read">Counts the reads that answered, across the title's queries; answers the new count.</param>
internal sealed class CompanionQuery<T>(Func<CancellationToken, Task<T>> fetch, Func<T, bool> isPreparing, Action changed, Func<int> read,
    TimeProvider time, CancellationToken lifetime)
    where T : class
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    private CancellationTokenSource? _run;

    public T? Data { get; private set; }

    /// <summary>The last read failed.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>The number of the read <see cref="Data"/> is from.</summary>
    public int ReadAt { get; private set; }

    /// <summary>Reads now, in place of a read on its way, and goes on while the server prepares. Completes with the first answer or failure.</summary>
    public Task RefreshAsync()
    {
        Stop();
        var run = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        _run = run;
        var first = new TaskCompletionSource();
        _ = RunAsync(run.Token, first);
        return first.Task;
    }

    /// <summary>Drops what was read: the viewer may no longer see what it quotes. A read that fails after it leaves nothing of it.</summary>
    public void Clear()
    {
        Stop();
        Data = null;
        HasFailed = false;
    }

    /// <summary>Reads no more until the next <see cref="RefreshAsync"/>; what was read stays.</summary>
    public void Stop()
    {
        _run?.Cancel();
        _run = null;
    }

    private async Task RunAsync(CancellationToken token, TaskCompletionSource first)
    {
        try
        {
            while (await ReadAsync(token) is { } wait && Data is { } data && isPreparing(data))
            {
                first.TrySetResult();
                await Task.Delay(wait, time, token);
            }
        }
        catch (Exception ex) when (token.IsCancellationRequested && CompanionRetry.IsExpected(ex))
        {
            // Stopped, or read again meanwhile.
        }
        finally
        {
            first.TrySetResult();
        }
    }

    // How long to wait before the next read; null when the server refused, as asking again would get the same answer.
    private async Task<TimeSpan?> ReadAsync(CancellationToken token)
    {
        try
        {
            var data = await CompanionRetry.RunAsync(fetch, time, token);
            token.ThrowIfCancellationRequested();
            Data = data;
            HasFailed = false;
            ReadAt = read();
            changed();
            return PollInterval;
        }
        catch (Exception ex) when (CompanionRetry.IsExpected(ex) && !token.IsCancellationRequested)
        {
            HasFailed = true;
            changed();
            return PlaybackProgress.IsTransient(ex) ? CompanionRetry.Delay(ex, PollInterval) : null;
        }
    }
}

/// <summary>How the companion tries a request again, as the web's <c>useWatchCompanion.ts</c>.</summary>
internal static class CompanionRetry
{
    private const int MaxRetries = 2;

    // No timer waits for what a broken Retry-After can say.
    private static readonly TimeSpan LongestDelay = TimeSpan.FromDays(1);

    /// <summary>Sends up to two more times while the server is busy or out of reach, after 1 s and 2 s, or its Retry-After when that is longer.</summary>
    public static async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> send, TimeProvider time, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return await send(token);
            }
            catch (Exception ex) when (attempt < MaxRetries && IsExpected(ex) && PlaybackProgress.IsTransient(ex) && !token.IsCancellationRequested)
            {
                await Task.Delay(Delay(ex, TimeSpan.FromSeconds(1 << attempt)), time, token);
            }
        }
    }

    public static bool IsExpected(Exception ex) => LibraryErrors.IsExpected(ex) || ex is ProfileChangedException;

    /// <summary><paramref name="fallback"/>, or longer when the server asked for it (the web's <c>v2RetryDelayMs</c>).</summary>
    public static TimeSpan Delay(Exception ex, TimeSpan fallback)
    {
        var asked = (ex as SiloApiException)?.RetryAfter ?? fallback;
        return asked > LongestDelay ? LongestDelay : asked > fallback ? asked : fallback;
    }
}
