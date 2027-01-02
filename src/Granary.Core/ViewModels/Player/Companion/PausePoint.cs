using Granary.Core.Playback;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// The point the viewer paused at, which "So far" tells the story up to (the web's <c>usePausePoint.ts</c>). A pause sets it
/// once it lasted 2 s and the server took the pause's own report: the server judges a request by that position. The point
/// outlives the pause, so what shows stays until the viewer pauses somewhere else, and it goes once the playhead is back
/// before it. The end of the title is no pause.
/// </summary>
internal sealed class PausePoint(TimeProvider time, CancellationToken lifetime, Action changed)
{
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(2);

    private Pause? _pause;
    private CompanionPlayhead _playhead;

    /// <summary>Whole seconds from the start of the title; null before the first pause that lasted.</summary>
    public int? Point { get; private set; }

    /// <summary>The player's pause <paramref name="number"/> began at <paramref name="position"/>.</summary>
    public void Begin(int number, double position)
    {
        _pause = new Pause(number, position);
        // A Watch Party can move back from here before the server took the pause's report.
        _playhead = _playhead with { Seen = Math.Max(_playhead.Seen, position) };
        _ = HoldAsync(number);
    }

    /// <summary>The title plays on, or reached its end.</summary>
    public void End() => _pause = null;

    /// <summary>The pause's first report sets its place; another pause's, which can arrive late, and its later ones do not.</summary>
    public void Accept(AcceptedReport report)
    {
        if (_pause is { Anchor: null } pause && report.Pause == pause.Number)
        {
            Take(pause with { Anchor = report.Position });
        }
    }

    /// <summary>The player is minimized, or its Watch Party waits: a pause that set no point yet sets none.</summary>
    public void Suspend()
    {
        if (_pause is { IsSettled: false })
        {
            _pause = null;
        }
    }

    public void Sought(double to, bool isReplay)
    {
        _playhead = _playhead.Sought(to, isReplay, UpTo, out bool isBehind);
        Drop(isBehind);
    }

    /// <summary>The playhead moved in a Watch Party.</summary>
    public void Moved(double now)
    {
        _playhead = _playhead.Moved(now, UpTo, out bool isBehind);
        Drop(isBehind);
    }

    // The place of what is shown, or about to be: the pause's own report may still be out.
    private double UpTo => Math.Max(Point ?? 0, PausedAt);

    private double PausedAt => _pause is { } pause ? pause.Anchor ?? pause.From : 0;

    private async Task HoldAsync(int number)
    {
        try
        {
            await Task.Delay(Hold, time, lifetime);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (_pause is { } pause && pause.Number == number)
        {
            Take(pause with { IsHeld = true });
        }
    }

    private void Take(Pause pause)
    {
        _pause = pause;
        if (pause.IsSettled && (int)Math.Floor(pause.Anchor!.Value) is var point && point != Point)
        {
            Point = point;
            _playhead = new CompanionPlayhead(point);
            changed();
        }
    }

    // The last point can still be behind the playhead when a later pause is not.
    private void Drop(bool isBehind)
    {
        if (!isBehind)
        {
            return;
        }
        if (PausedAt > _playhead.Seen)
        {
            _pause = null;
        }
        if (Point > _playhead.Seen)
        {
            Point = null;
            changed();
        }
    }

    private sealed record Pause(int Number, double From, double? Anchor = null, bool IsHeld = false)
    {
        public bool IsSettled => IsHeld && Anchor is not null;
    }
}
