using System.Diagnostics;
using Granary.App.Controls;
using Granary.App.Interop;
using Granary.Core.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using WinRT;

namespace Granary.App.Services;

/// <summary>
/// Runs the full collections WinUI asks for while the viewer does nothing (<see cref="CollectionTiming"/>), instead of in the
/// middle of a scroll (<see cref="CollectionHost"/>). UI thread only.
/// </summary>
public sealed class QuietCollections
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(250);

    private readonly CollectionTiming _timing;
    private readonly ILogger<QuietCollections> _logger;
    private DispatcherQueueTimer? _look;
    private nint _window;

    public QuietCollections(TimeProvider time, ILogger<QuietCollections> logger)
    {
        _timing = new CollectionTiming(time);
        _logger = logger;
    }

    /// <summary>Once the window has its content, for the whole run.</summary>
    public void Start(Window window)
    {
        _window = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var queue = window.DispatcherQueue;
        _look = queue.CreateTimer();
        _look.Interval = LookEvery;
        WeakTick.Subscribe(_look, this, static collections => collections.Look());
        nint content = MarshalInspectable<object>.FromManaged(window.Content);
        try
        {
            if (!CollectionHost.Install(content, () => queue.HasThreadAccess && Ask()))
            {
                _logger.LogWarning("WinUI's full collections run as they come: Granary could not put its own host in");
            }
        }
        finally
        {
            MarshalInspectable<object>.DisposeAbi(content);
        }
    }

    /// <summary>A page opened, or a controller or the wheel over a window behind did something: Windows' last input does not tell.</summary>
    public void Use() => _timing.Use();

    // Called by WinUI in the middle of a frame: only noted here.
    private bool Ask()
    {
        _timing.Ask();
        _look!.Start();
        return true;
    }

    private void Look()
    {
        if (_timing.Take(LastInput.Ago(), ForegroundWindow.Is(_window)) is { } waited)
        {
            long started = Stopwatch.GetTimestamp();
            // As .NET's own host runs it: WinUI counts on the blocking kind, which also walks the XAML objects.
            GC.Collect();
            _logger.LogDebug("A full collection WinUI asked for waited {Waited:0.0} s for a quiet moment and took {Took:0} ms",
                waited.TotalSeconds, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        if (!_timing.IsDue)
        {
            _look!.Stop();
        }
    }
}
