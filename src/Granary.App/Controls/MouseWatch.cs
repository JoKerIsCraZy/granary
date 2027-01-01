using Granary.App.Interop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;

namespace Granary.App.Controls;

/// <summary>
/// Notices that the mouse left a control when WinUI does not say so. Its PointerExited goes missing now and then
/// (microsoft-ui-xaml issues 1959 and 5505), and what a control shows under the mouse then stayed for good. While the mouse
/// counts as over the control, Windows is asked a few times a second where it is.
/// </summary>
internal sealed class MouseWatch
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(200);

    private readonly FrameworkElement _over;
    private readonly Action _left;
    private readonly DispatcherQueueTimer _timer;

    /// <summary><paramref name="left"/> does what the control's own PointerExited does.</summary>
    public MouseWatch(FrameworkElement over, Action left)
    {
        _over = over;
        _left = left;
        _timer = over.DispatcherQueue.CreateTimer();
        _timer.Interval = LookEvery;
        WeakTick.Subscribe(_timer, this, static watch => watch.Look());
    }

    /// <summary>The pointer is over the control. Only a mouse is watched: a finger and a pen are not where Windows' cursor is.</summary>
    public void Start(Pointer pointer)
    {
        if (pointer.PointerDeviceType != PointerDeviceType.Mouse)
        {
            _timer.Stop();
        }
        else if (!_timer.IsRunning)
        {
            _timer.Start();
        }
    }

    public void Stop() => _timer.Stop();

    /// <summary>
    /// Whether a drag ended over the control, where the pointer goes on pointing at a place. WinUI does not say it by itself:
    /// the drag's moves and its end reach the control wherever the pointer is. A finger that let go points at nothing.
    /// </summary>
    public bool EndsOver(PointerRoutedEventArgs e)
    {
        var at = e.GetCurrentPoint(_over).Position;
        bool isOver = e.Pointer.PointerDeviceType != PointerDeviceType.Touch
            && at.X >= 0 && at.Y >= 0 && at.X < _over.ActualWidth && at.Y < _over.ActualHeight;
        if (isOver)
        {
            Start(e.Pointer);
        }
        else
        {
            Stop();
        }
        return isOver;
    }

    private void Look()
    {
        if (_over.IsLoaded && MousePlace.IsOver(_over) != false)
        {
            return;
        }
        _timer.Stop();
        App.Services.GetRequiredService<ILogger<MouseWatch>>()
            .LogDebug("The mouse left {Control} without WinUI saying so", _over.GetType().Name);
        _left();
    }
}
