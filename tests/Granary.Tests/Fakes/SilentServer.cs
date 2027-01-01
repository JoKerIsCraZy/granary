namespace Granary.Tests.Fakes;

/// <summary>An answer that never comes.</summary>
internal static class SilentServer
{
    /// <summary>
    /// Waits until the caller gives up, and says so with <paramref name="cancelled"/>. Not through a registration of its own on
    /// the token: callbacks run last one first, so the wait ends before it and disposes it, now and then before it ran.
    /// </summary>
    public static async Task WaitAsync(Action cancelled, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            cancelled();
            throw;
        }
    }
}
