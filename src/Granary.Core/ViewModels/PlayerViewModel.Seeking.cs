using CommunityToolkit.Mvvm.ComponentModel;

namespace Granary.Core.ViewModels;

// As Apple's queueSkipDebounce and Android TV's quick skip accumulator: one source-time target for
// repeated steps. The gamepad's own trigger and D-pad previews already send a single seek on release.
public sealed partial class PlayerViewModel
{
    private static readonly TimeSpan StepDelay = TimeSpan.FromMilliseconds(200);
    private ITimer? _stepTimer;
    private double _stepOrigin;
    private int _stepGeneration;

    /// <summary>The seek bar previews this position while the decoder continues playing the current stream.</summary>
    [ObservableProperty]
    public partial double? StepPreviewSeconds { get; private set; }

    /// <summary>The bar holds a submitted step until its position arrives, as for a drag.</summary>
    public event EventHandler<double>? StepCommitted;

    public bool CombinesSeekSteps => !IsWatchParty && _playback is { LocalFile: null } && DurationSeconds > 0;

    public void StepBy(double delta) => StepTo((StepPreviewSeconds ?? SkipOrigin) + delta);

    public void StepTo(double seconds)
    {
        if (!CanSeek || HasLeft || !double.IsFinite(seconds))
        {
            return;
        }
        // The room owns its pending seek. A file on this PC and a title without known bounds keep their direct controls,
        // a file at its end too: a step back plays it again from there.
        if (!CombinesSeekSteps)
        {
            SeekTo(seconds);
            return;
        }
        if (!IsPlaying)
        {
            return;
        }

        if (StepPreviewSeconds is null)
        {
            _stepOrigin = SkipOrigin;
        }
        BeginViewerSeek();
        double target = Math.Clamp(seconds, 0, DurationSeconds);
        TellCompanion(target);
        if (target == _stepOrigin)
        {
            CancelStep();
            return;
        }
        int generation = ++_stepGeneration;
        long load = _engineState.LoadId;
        _stepTimer?.Dispose();
        _stepTimer = _time.CreateTimer(_ => _dispatcher.Post(() => CommitStep(generation, load)), null, StepDelay, Timeout.InfiniteTimeSpan);
        StepPreviewSeconds = target;
    }

    /// <summary>A drag or a new title replaces a pending step, even one whose timer already posted to the UI.</summary>
    public void CancelStep()
    {
        _stepGeneration++;
        _stepTimer?.Dispose();
        _stepTimer = null;
        StepPreviewSeconds = null;
    }

    private void CommitStep(int generation, long load)
    {
        if (generation != _stepGeneration || StepPreviewSeconds is not { } target)
        {
            return;
        }
        CancelStep();
        if (!HasLeft && IsPlaying && CanSeek && CombinesSeekSteps && _engine.Current.LoadId == load)
        {
            target = Math.Clamp(target, 0, DurationSeconds);
            Seek(target);
            StepCommitted?.Invoke(this, target);
        }
    }

    partial void OnCanSeekChanged(bool value)
    {
        if (!value)
        {
            CancelStep();
        }
    }
}
