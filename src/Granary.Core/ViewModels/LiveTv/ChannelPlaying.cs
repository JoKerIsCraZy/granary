using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// What one channel plays and what follows, by the channel's own read, walked by the clock between reads (the web's
/// <c>hooks/useTVPlaying.ts</c>).
/// </summary>
internal sealed class ChannelPlaying
{
    // The last minute and a half counts by the second; before that, minutes are enough.
    private static readonly TimeSpan SecondsFrom = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private readonly string _channelId;
    private readonly IOnNowHost _host;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private DateTimeOffset _readAt = DateTimeOffset.MinValue;
    private bool _again;
    private CancellationTokenSource? _run;

    /// <param name="item">What the page knows of the channel already; null for nothing.</param>
    public ChannelPlaying(string channelId, TvOnNowItem? item, IOnNowHost host, TimeProvider time, ILogger logger)
    {
        _channelId = channelId;
        Item = item;
        _host = host;
        _time = time;
        _logger = logger;
    }

    /// <summary>The channel was read again.</summary>
    public event EventHandler? Read;

    /// <summary>Time went on: another program may be on.</summary>
    public event EventHandler? Ticked;

    /// <summary>The last answer.</summary>
    public TvOnNowItem? Item { get; private set; }

    public TvPlaying Playing => TvProgramTimes.PlayingAt(Item, _host.Now);

    /// <summary>The loop that follows the channel, for tests.</summary>
    internal Task Following { get; private set; } = Task.CompletedTask;

    public void Start()
    {
        Stop();
        _run = new CancellationTokenSource();
        Following = FollowAsync(_run.Token);
    }

    public void Stop()
    {
        _run?.Cancel();
        _run = null;
    }

    /// <summary>The schedule may have changed: the channel is read again.</summary>
    public void Refresh()
    {
        if (_run is not null)
        {
            _again = true;
            Start();
        }
    }

    // Reads the channel, then counts until what is known runs out: a run of short clips is walked by the clock.
    private async Task FollowAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                if (NeedsRead())
                {
                    await ReadAsync(token);
                }
                var left = (Playing.Now?.Program.EndAt ?? _host.Now) - _host.Now;
                await Task.Delay(left > SecondsFrom ? Shorter(LiveTvViewModel.TickInterval, left - SecondsFrom + Second) : Second, _time, token);
                Ticked?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Nobody looks at it any more.
        }
    }

    private bool NeedsRead()
    {
        if (_again || _readAt == DateTimeOffset.MinValue)
        {
            return true;
        }
        var since = _time.GetUtcNow() - _readAt;
        var playing = Playing;
        return since >= OnNowList.MinGap && (playing.Now is null || playing.Upcoming.Count == 0) || since >= OnNowList.IdleRefresh;
    }

    private async Task ReadAsync(CancellationToken token)
    {
        _again = false;
        _readAt = _time.GetUtcNow();
        try
        {
            var answer = await _host.ReadChannelAsync(_channelId, isWide: false, token);
            token.ThrowIfCancellationRequested();
            if (answer.Items is [{ } item, ..])
            {
                Item = item;
                Read?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) && !token.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Could not read what a channel shows now");
        }
    }

    private static TimeSpan Shorter(TimeSpan a, TimeSpan b) => a < b ? a : b;
}
