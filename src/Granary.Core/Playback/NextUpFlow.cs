namespace Granary.Core.Playback;

/// <summary>What a step of <see cref="NextUpFlow"/> asks of the player.</summary>
public enum NextUpStep
{
    None,

    /// <summary>The countdown ran out: play the next episode.</summary>
    PlayNext,

    /// <summary>A movie ended, or an episode with Show Next Up off: nothing follows it here, so the player goes back.</summary>
    Leave,
}

/// <summary>
/// Counts the episodes that started by themselves since the viewer last did something. At the threshold the next one
/// waits for the viewer (Android's pass-out gate, <c>player.passout_threshold</c>, default 3, 0 never).
/// </summary>
public sealed class AutoPlayStreak(Func<int> threshold)
{
    public const int DefaultThreshold = 3;

    public AutoPlayStreak()
        : this(() => DefaultThreshold)
    {
    }

    /// <summary>The largest the contract allows.</summary>
    public const int MaxThreshold = 20;

    /// <summary>The numbers Settings offers by name, as Silo's Android app does; 0 never waits. Custom takes the rest.</summary>
    public static IReadOnlyList<int> ThresholdPresets { get; } = [0, 2, 3, 4, 5];

    public int Count { get; private set; }

    public bool IsGated => threshold() is > 0 and var limit && Count >= limit;

    public void RecordAutomatic() => Count++;

    public void Reset() => Count = 0;
}

/// <summary>
/// The way to the next episode, Silo's web player's look with the apps' rules (docs/api-contract.md, 10.7):
/// <list type="bullet">
/// <item>Crossing <c>playback.next_up_prompt_seconds</c> before the end going forward shows the "Playing Next" screen, the
/// video small in a corner; 0 only at the end. Resuming or seeking past that point does not show the screen, as in
/// Android's <c>NextUpPrompt</c>.</item>
/// <item><c>playback.auto_play_next_preview</c> on: the start of the end credits shows it instead, and the seconds count only
/// after that start, for a viewer who sought past it. Without a credits marker, or when the credits skip themselves
/// (<c>playback.auto_skip_credits</c>), the seconds alone count.</item>
/// <item>With Granary's own countdown at the credits (<see cref="IPlaybackDevicePreferences.CountsDownAtCredits"/>) it
/// runs from that start, not from the end. A pause stops it and playing on starts it again; a viewer who seeks or goes back
/// to the video gets the rest of the title.</item>
/// <item>At the end the screen counts down, 10 s unless this PC has another length
/// (<see cref="IPlaybackDevicePreferences.NextUpCountdownSeconds"/>), and plays the next episode, when auto-play is on, the
/// viewer has not gone back to the video (<see cref="Dismiss"/>; skipping its credits then, <see cref="SkipCredits"/>, lets it count again), and
/// neither <see cref="AutoPlayStreak"/> nor the sleep timer (<see cref="Hold"/>) holds it back. A movie's end leaves the
/// player outside a shuffle.</item>
/// <item><c>playback.next_up_enabled</c> off: an episode plays to its end without a screen, and that leaves the player as a
/// movie's does. A shuffle keeps its screen.</item>
/// </list>
/// </summary>
public sealed class NextUpFlow
{
    /// <summary>The countdown's length in Silo's web.</summary>
    public const int DefaultCountdownSeconds = 10;

    /// <summary>The lengths Settings offers, Granary's own.</summary>
    public static readonly IReadOnlyList<int> CountdownChoices = [5, DefaultCountdownSeconds, 15, 20, 30];

    // Positions further apart than this come from a seek, not from playing on: a seek past a point does not cross it.
    private const double PlayingStep = 5;

    private bool _hasPostRoll;
    private MarkerSettings _settings = MarkerSettings.Default;
    private bool _gated;
    private double? _lastPosition;
    private bool _armed;

    // Keep watching: the screen stays away until the end (dismissed), and the end waits for the viewer (declined).
    private bool _dismissed;
    private bool _declined;
    private bool _shuffleFailed;
    private bool _held;
    private bool _ended;
    private TimeSpan? _countdownEnds;

    // The countdown runs from the credits' start, and they play: the title reached it with the screen, and nobody sought since.
    private bool _countsDownAtCredits;
    private bool _inCredits;
    private bool _paused;

    public NextEpisode? Next { get; private set; }

    /// <summary>"Playing Next" shows: the next episode across the page, the video small in a corner.</summary>
    public bool IsShown { get; private set; }

    public bool HasEnded => _ended;

    public bool AutoPlayNext => _settings.AutoPlayNext;

    /// <summary>How long this playback's countdown runs.</summary>
    public int CountdownSeconds { get; private set; } = DefaultCountdownSeconds;

    /// <summary>What the countdown has left; null for none.</summary>
    public int? Seconds { get; private set; }

    /// <summary>The screen shows before the end, and the next episode will start by itself after it.</summary>
    public bool WillCountDown => IsShown && !_ended && !_inCredits && Next is not null && CanCountDown;

    /// <summary>The countdown runs, at the end or from the credits' start.</summary>
    public bool IsCountingDown => _countdownEnds is not null;

    /// <summary>The sleep timer holds the next episode back (<see cref="Hold"/>).</summary>
    public bool IsHeld => _held;

    /// <summary>How much of the countdown is left, 1 to 0, for the screen's ring.</summary>
    public double CountdownLeft { get; private set; }

    /// <summary>
    /// The pass-out gate is what keeps the next episode from starting by itself here, so the screen says so rather than
    /// seem to have stopped. Not when auto-play is off or the viewer turned the prompt away: those are the viewer's own.
    /// </summary>
    public bool IsAskingStillWatching => _gated && _settings.AutoPlayNext && !_declined && !_shuffleFailed;

    /// <summary>
    /// A new playback: an episode or not, the profile's settings, whether the pass-out gate holds, whether the countdown
    /// runs from the credits' start where the screen opens there, and how long it runs.
    /// </summary>
    public void Start(
        bool isEpisode, MarkerSettings settings, bool gated, bool isShuffle = false, bool countsDownAtCredits = false,
        int countdownSeconds = DefaultCountdownSeconds)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(countdownSeconds);
        _hasPostRoll = (isEpisode && settings.NextUpEnabled) || isShuffle;
        _settings = settings;
        _gated = gated;
        _lastPosition = null;
        _countsDownAtCredits = countsDownAtCredits;
        CountdownSeconds = countdownSeconds;
        _armed = _dismissed = _declined = _shuffleFailed = _held = _ended = _inCredits = _paused = false;
        _countdownEnds = null;
        Next = null;
        Show(TimeSpan.Zero);
    }

    /// <summary>A different pick gets the full countdown. No pick ends the countdown, even after the title has ended.</summary>
    public void TakeNext(NextEpisode? next, TimeSpan now)
    {
        // A successful retry releases only the failed change, even if the server kept the last eligible pick.
        _shuffleFailed = false;
        if (next?.ContentId != Next?.ContentId)
        {
            _countdownEnds = null;
        }
        Next = next;
        StartCountdown(now);
        Show(now);
    }

    /// <summary>
    /// Follows playback in the title's seconds. <paramref name="creditsStart"/> is where its end credits start
    /// (<see cref="EndCredits"/>), null while none are known: they can be found while it plays.
    /// </summary>
    public void Update(double position, double duration, TimeSpan now, double? creditsStart = null, bool isPaused = false)
    {
        if (_ended)
        {
            return;
        }
        if (_lastPosition is { } last && position > last && position - last <= PlayingStep)
        {
            double? credits = _settings is { NextUpAtCredits: true, AutoSkipCredits: false } ? creditsStart : null;
            double point = duration - _settings.NextUpPromptSeconds;
            // A point before the credits' start says nothing then: the start does.
            bool hasPoint = _settings.NextUpPromptSeconds > 0 && point > 0 && !(point < credits);
            bool creditsStarted = credits is { } start && Crosses(start);
            _armed |= creditsStarted || (hasPoint && Crosses(point));
            _inCredits |= creditsStarted && _countsDownAtCredits && !_dismissed;

            bool Crosses(double at) => last < at && position >= at;
        }
        _lastPosition = position;
        _paused = isPaused;
        if (_paused)
        {
            _countdownEnds = null;
        }
        StartCountdown(now);
        Show(now);
    }

    /// <summary>The title played to its end.</summary>
    public NextUpStep End(TimeSpan now)
    {
        if (_ended)
        {
            return NextUpStep.None;
        }
        _ended = true;
        if (!_hasPostRoll)
        {
            return NextUpStep.Leave;
        }
        StartCountdown(now);
        Show(now);
        return NextUpStep.None;
    }

    /// <summary>The countdown moves on.</summary>
    public NextUpStep Tick(TimeSpan now)
    {
        if (_countdownEnds is not { } ends)
        {
            return NextUpStep.None;
        }
        if (now >= ends)
        {
            // The title can play on until the next one takes over.
            _inCredits = false;
            _countdownEnds = null;
            Show(now);
            return NextUpStep.PlayNext;
        }
        Show(now);
        return NextUpStep.None;
    }

    /// <summary>Pick Another or an advance failed. Keep the offer on screen and leave the retry to the viewer.</summary>
    internal void WaitForViewer(TimeSpan now)
    {
        _shuffleFailed = true;
        _countdownEnds = null;
        Show(now);
    }

    /// <summary>
    /// The viewer sought: a short skip past the point is no crossing of it, and who looks for something in the credits sees them
    /// to their end.
    /// </summary>
    public void Sought()
    {
        _lastPosition = null;
        LeaveCredits();
    }

    /// <summary>The playback failed: nothing starts by itself behind the error.</summary>
    public void Interrupt() => LeaveCredits();

    // A countdown from the credits' start is over; the one at the end still comes.
    private void LeaveCredits()
    {
        _inCredits = false;
        if (!_ended)
        {
            _countdownEnds = null;
            Seconds = null;
            CountdownLeft = 0;
        }
    }

    /// <summary>Keep watching on the screen: no prompt until the end, and no countdown at it.</summary>
    public void Dismiss(TimeSpan now)
    {
        _dismissed = _declined = true;
        _inCredits = false;
        _countdownEnds = null;
        Show(now);
    }

    /// <summary>
    /// The viewer skipped the end credits: after <see cref="Dismiss"/> they go on after all, so the end counts down again, as
    /// in the Apple app. The screen itself stays away until then, for what may still come after the credits.
    /// </summary>
    public void SkipCredits() => _declined = false;

    /// <summary>
    /// The sleep timer keeps the next episode from starting by itself (End of episode, or a timer that ran out at the end):
    /// the end waits, as with auto-play off. False before the end lets it come again; after
    /// the end, or in the credits it runs from, the countdown the hold kept back starts as usual.
    /// </summary>
    public void Hold(bool held, TimeSpan now)
    {
        bool wasHeld = _held;
        _held = held;
        if (held)
        {
            _countdownEnds = null;
        }
        else if (wasHeld)
        {
            StartCountdown(now);
        }
        Show(now);
    }

    /// <summary>
    /// The screen's "Auto-play is on/off": turned on at the end, the countdown starts, as the viewer's own choice. In the credits
    /// it runs from, it starts where nothing else holds it back.
    /// </summary>
    public void SetAutoPlayNext(bool enabled, TimeSpan now)
    {
        _settings = _settings with { AutoPlayNext = enabled };
        if (!enabled)
        {
            _countdownEnds = null;
        }
        else
        {
            if (_ended)
            {
                _gated = _dismissed = _declined = _shuffleFailed = _held = false;
            }
            StartCountdown(now);
        }
        Show(now);
    }

    private bool CanCountDown => _settings.AutoPlayNext && !_gated && !_declined && !_shuffleFailed && !_held;

    // At the end, or while the credits play that it runs from; one that runs already goes on.
    private void StartCountdown(TimeSpan now)
    {
        if ((_ended || (_inCredits && !_paused)) && Next is not null && CanCountDown && _countdownEnds is null)
        {
            _countdownEnds = now + TimeSpan.FromSeconds(CountdownSeconds);
        }
    }

    private void Show(TimeSpan now)
    {
        IsShown = _hasPostRoll && (_ended || (_armed && !_dismissed));
        Seconds = IsShown && _countdownEnds is { } ends ? (int)Math.Ceiling(Math.Max(0, (ends - now).TotalSeconds)) : null;
        CountdownLeft = _countdownEnds is { } end ? Math.Clamp((end - now).TotalSeconds / CountdownSeconds, 0, 1) : 0;
    }
}
