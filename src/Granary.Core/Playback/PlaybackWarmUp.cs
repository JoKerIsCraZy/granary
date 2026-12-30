using Granary.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Playback;

/// <summary>
/// Gets the player ready while the viewer still looks at a title: loading libmpv, starting it with its video output, and
/// asking the graphics card what it decodes take a moment, which the first Play of a run waited for, the first two on the
/// UI thread. Once per run, in the background, and only from a page titles are played from, so browsing alone costs nothing.
/// A Play that comes first does it all itself, as ever; one that comes meanwhile waits only for the rest.
/// </summary>
/// <param name="steps">What to make ready, in order. Each stands alone: one that fails is left to the Play, which then reports it.</param>
public sealed class PlaybackWarmUp(IReadOnlyList<Action> steps, TimeProvider time, ILogger<PlaybackWarmUp> logger)
{
    /// <summary>How long the page gets first, for its own requests and its transition.</summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);

    private int _started;

    /// <summary>The warm-up, for tests.</summary>
    internal Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>The app shows <paramref name="route"/>.</summary>
    public void Shown(AppRoute route)
    {
        if (LeadsToPlayback(route) && Interlocked.Exchange(ref _started, 1) == 0)
        {
            Running = Task.Run(RunAsync);
        }
    }

    private static bool LeadsToPlayback(AppRoute route) =>
        route is AppRoute.Item or AppRoute.BoxSet or AppRoute.WatchPartyRoom or AppRoute.Downloads or AppRoute.DownloadedSeries;

    private async Task RunAsync()
    {
        await Task.Delay(Settle, time).ConfigureAwait(false);
        foreach (var step in steps)
        {
            try
            {
                step();
            }
            catch (Exception ex)
            {
                logger.LogWarning("The player could not be made ready ahead of a title ({Failure})", ex.GetType().Name);
            }
        }
    }
}
