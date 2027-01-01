using System.Diagnostics;
using System.Runtime.CompilerServices;
using Granary.Core.Artwork;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>
/// Whether the cards' scrollers are moving fast, so a card holds its artwork back meanwhile, as the Android app's feeds
/// do (DeferImagePresentationWhileScrolling): its blurred thumbhash stands in. Decoding and drawing each poster that
/// rushed past took the frames the scroll needed, most on a wide window, so the limit goes by the cards that pass
/// (<see cref="ScrollPace"/>). A slower scroll shows the artwork as the cards come; a fast one as soon as it slows down or
/// stops. Grids and rows follow the scrollers they sit in. UI thread only.
/// </summary>
internal static class ScrollMotion
{
    // Wheel turns come about 60 ms apart; a scroller this long without moving has stopped.
    private static readonly TimeSpan SettleAfter = TimeSpan.FromMilliseconds(100);

    private static readonly ConditionalWeakTable<object, Position> Followed = [];
    private static DispatcherQueueTimer? _settle;
    private static TaskCompletionSource? _fast;
    private static readonly ScrollPace Pace = new();

    /// <summary>A scroller moves fast right now.</summary>
    public static bool IsFast => _fast is not null;

    /// <summary>Done at once unless a scroller moves fast, else once it slows down or stops.</summary>
    public static Task WhenSlowAsync() => _fast?.Task ?? Task.CompletedTask;

    /// <summary>Follows a page's scroller; following one again changes nothing.</summary>
    public static void Follow(ScrollViewer scroller)
    {
        if (!Followed.TryGetValue(scroller, out _))
        {
            var position = new Position(scroller.HorizontalOffset, scroller.VerticalOffset);
            Followed.Add(scroller, position);
            scroller.ViewChanged += (_, _) => Moved(position, scroller.HorizontalOffset, scroller.VerticalOffset,
                scroller.ViewportWidth, scroller.ViewportHeight);
        }
    }

    /// <summary>Follows a row's scroller; following one again changes nothing.</summary>
    public static void Follow(ScrollView scroller)
    {
        if (!Followed.TryGetValue(scroller, out _))
        {
            var position = new Position(scroller.HorizontalOffset, scroller.VerticalOffset);
            Followed.Add(scroller, position);
            scroller.ViewChanged += (_, _) => Moved(position, scroller.HorizontalOffset, scroller.VerticalOffset,
                scroller.ViewportWidth, scroller.ViewportHeight);
        }
    }

    private static void Moved(Position position, double across, double down, double viewWidth, double viewHeight)
    {
        long now = Stopwatch.GetTimestamp();
        Pace.Move(across - position.Across, down - position.Down, viewWidth, viewHeight, Stopwatch.GetElapsedTime(position.At, now));
        position.Across = across;
        position.Down = down;
        position.At = now;
        if (Pace.IsFast)
        {
            _fast ??= new TaskCompletionSource();
        }
        else
        {
            Release();
        }
        Settle().Stop();
        Settle().Start();
    }

    private static DispatcherQueueTimer Settle()
    {
        if (_settle is null)
        {
            _settle = DispatcherQueue.GetForCurrentThread().CreateTimer();
            _settle.Interval = SettleAfter;
            _settle.IsRepeating = false;
            _settle.Tick += (_, _) =>
            {
                Pace.Stop();
                Release();
            };
        }
        return _settle;
    }

    private static void Release()
    {
        var fast = _fast;
        _fast = null;
        fast?.TrySetResult();
    }

    private sealed class Position(double across, double down)
    {
        public double Across { get; set; } = across;

        public double Down { get; set; } = down;

        public long At { get; set; } = Stopwatch.GetTimestamp();
    }
}
