using Granary.Core.Abstractions;

namespace Granary.Core.LiveTv.Watch;

/// <summary>
/// One wait on the UI thread at a time: setting it again drops the wait before, also one whose time has come and whose work is
/// still queued.
/// </summary>
internal sealed class WatchTimer(TimeProvider time, IUiDispatcher dispatcher) : IDisposable
{
    private ITimer? _timer;
    private long _round;

    public bool IsWaiting { get; private set; }

    public void Set(TimeSpan delay, Action run)
    {
        Clear();
        long round = _round;
        IsWaiting = true;
        _timer = time.CreateTimer(_ => dispatcher.Post(() =>
        {
            if (round != _round)
            {
                return;
            }
            Clear();
            run();
        }), null, delay > TimeSpan.Zero ? delay : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    public void Clear()
    {
        _round++;
        IsWaiting = false;
        _timer?.Dispose();
        _timer = null;
    }

    public void Dispose() => Clear();
}
