namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// What a text shown for one place in the title knows of the playhead since (the web's <c>followPlayhead.ts</c>). Once the
/// playhead is back before that place, the text would tell of things to come.
/// </summary>
/// <param name="Seen">The furthest the playhead has been, up to the text's place. A replay starts it again where it lands.</param>
/// <param name="ReplayTo">Where the companion's own replay is headed, until it arrives.</param>
internal readonly record struct CompanionPlayhead(double Seen, double? ReplayTo = null)
{
    private const double SettleSeconds = 2;

    /// <summary>A seek of this player's. The viewer's own to before <paramref name="upTo"/> counts whatever its size; a replay keeps the text.</summary>
    public CompanionPlayhead Sought(double to, bool isReplay, double upTo, out bool isBehind)
    {
        isBehind = !isReplay && to < upTo;
        return isBehind ? new CompanionPlayhead(to) : this with { ReplayTo = isReplay ? to : null };
    }

    /// <summary>
    /// The playhead moved in a Watch Party, where a move back that no seek of this player explains is someone else's.
    /// Elsewhere it is a stream that starts again, so nobody asks then.
    /// </summary>
    public CompanionPlayhead Moved(double now, double upTo, out bool isBehind)
    {
        isBehind = false;
        if (!double.IsFinite(now))
        {
            return this;
        }
        double at = Math.Min(now, upTo);
        double furthest = Math.Min(Seen, upTo);
        if (ReplayTo is { } target && Math.Abs(now - target) <= SettleSeconds)
        {
            return new CompanionPlayhead(at);
        }
        isBehind = furthest - at > SettleSeconds;
        return isBehind ? new CompanionPlayhead(at) : this with { Seen = Math.Max(furthest, at) };
    }
}
