using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Watch;

/// <summary>
/// Keeps one channel tuned (the web's <c>lib/tv/channelTuner.ts</c>): it asks the server what to play, and asks again when the
/// program's slot ends. At most one question is on its way, and an answer counts only for the channel it was asked for.
/// </summary>
/// <remarks>Used on the UI thread; <see cref="Changed"/> is raised there.</remarks>
/// <param name="tune">Asks the server.</param>
/// <param name="isNotFound">Whether an error means that the channel is not in the profile's lineup.</param>
/// <param name="onFailed">Told of every other failure, also while a program plays on and nothing changes.</param>
public sealed class ChannelTuner(Func<string, CancellationToken, Task<TvTune>> tune, Func<Exception, bool> isNotFound, Action<Exception> onFailed,
    IUiDispatcher dispatcher, TimeProvider time) : IDisposable
{
    /// <summary>An answer that still names a slot this PC thinks is over is asked again no sooner than this.</summary>
    internal static readonly TimeSpan MinRetune = TimeSpan.FromSeconds(1);

    /// <summary>A live channel with no program, or a long one, is asked again this often.</summary>
    internal static readonly TimeSpan LiveAskAgain = TimeSpan.FromMinutes(5);

    /// <summary>A wait is checked against the clock at least this often: a timer does not count the time a PC sleeps.</summary>
    internal static readonly TimeSpan TimerTick = TimeSpan.FromSeconds(30);

    /// <summary>Changes of the schedule that arrive within this long are answered by one question.</summary>
    internal static readonly TimeSpan EventSettle = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// A file that ends this close to its slot's end is the ordinary case (its slot is as long as the file, or another version is
    /// up to 5 seconds shorter): the last picture stays until the next program, without "nothing is playing" for a moment.
    /// </summary>
    internal static readonly TimeSpan BetweenGrace = TimeSpan.FromSeconds(5) + OnAirTune.SlotEndSlack;

    private static readonly TimeSpan[] ErrorRetry =
        [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)];

    private readonly WatchTimer _next = new(time, dispatcher);
    private readonly WatchTimer _settle = new(time, dispatcher);
    private Broadcast? _broadcast;
    private CancellationTokenSource? _question;
    private bool _asking;
    private bool _askAgain;
    private DateTimeOffset? _dueAt;
    private int _errors;
    private int _plays;
    private long _generation;

    public event EventHandler<ChannelTune>? Changed;

    /// <summary>What the channel gives now; null while none is tuned.</summary>
    public ChannelTune? State { get; private set; }

    /// <summary>Tunes <paramref name="channelId"/>; whatever was tuned before is dropped.</summary>
    public void Start(string channelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        Reset();
        Show(new ChannelTune.Tuning(channelId));
        Ask();
    }

    public void Stop()
    {
        Reset();
        State = null;
    }

    /// <summary>Checks the channel again: the PC woke up, or the server is reachable again.</summary>
    public void Verify()
    {
        if (State is not (null or ChannelTune.NotFound))
        {
            Ask();
        }
    }

    /// <summary>Asks now whatever plays: the program could not be started, so the schedule may no longer have it.</summary>
    public void Recheck()
    {
        if (State is null or ChannelTune.NotFound)
        {
            return;
        }
        AskOrAskAgain();
    }

    /// <summary>
    /// The schedule may have changed. A program that plays stays on whatever the new schedule says, so only a change of the
    /// profile's channels is asked about meanwhile; that can also bring back a channel that was gone.
    /// </summary>
    public void ScheduleMayHaveChanged(bool lineupChanged)
    {
        if (State is null || (State is ChannelTune.NotFound && !lineupChanged) || (IsPlaying && !lineupChanged) || _settle.IsWaiting)
        {
            return;
        }
        // The question at the end of the slot comes in a moment anyway.
        if (_dueAt is { } due && due - time.GetUtcNow() <= EventSettle)
        {
            return;
        }
        _settle.Set(EventSettle, AskOrAskAgain);
    }

    /// <summary>The player reached the end of the file of play <paramref name="playKey"/>; an earlier play's end counts for nothing.</summary>
    public void ProgramEnded(string playKey)
    {
        if (State is not ChannelTune.OnAir onAir || _broadcast is not { Ended: false } broadcast || broadcast.PlayKey != playKey)
        {
            return;
        }
        broadcast.Ended = true;
        if (_asking)
        {
            // The answer on its way decides what follows.
            return;
        }
        var over = onAir.Tune.SlotOverAt;
        var now = time.GetUtcNow();
        if (now >= over)
        {
            Ask();
            return;
        }
        if (over - now <= BetweenGrace)
        {
            // A question that failed can have put the next one off past the slot's end.
            if (_dueAt is not { } next || next > over)
            {
                AskAt(over);
            }
            return;
        }
        AskAt(over);
        Show(new ChannelTune.Unavailable(onAir.ChannelId, IsBetween: true, over));
    }

    public void Dispose() => Stop();

    private bool IsPlaying => State is ChannelTune.OnAir && _broadcast is { Ended: false };

    private void Reset()
    {
        _generation++;
        _question?.Cancel();
        _question = null;
        _asking = false;
        _askAgain = false;
        _broadcast = null;
        _errors = 0;
        _dueAt = null;
        _next.Clear();
        _settle.Clear();
    }

    /// <summary>Always the last step: who hears it may tune another channel at once.</summary>
    private void Show(ChannelTune state)
    {
        State = state;
        Changed?.Invoke(this, state);
    }

    private void AskAt(DateTimeOffset due)
    {
        _dueAt = due;
        var left = due - time.GetUtcNow();
        _next.Set(left < TimerTick ? left : TimerTick, () =>
        {
            if (time.GetUtcNow() < due)
            {
                AskAt(due);
            }
            else
            {
                Ask();
            }
        });
    }

    private void AskOrAskAgain()
    {
        if (_asking)
        {
            _askAgain = true;
        }
        else
        {
            Ask();
        }
    }

    private async void Ask()
    {
        if (State is not { } state || _asking)
        {
            return;
        }
        _asking = true;
        _dueAt = null;
        _next.Clear();
        long generation = _generation;
        var question = new CancellationTokenSource();
        _question = question;
        TvTune? answer = null;
        Exception? error = null;
        try
        {
            answer = await tune(state.ChannelId, question.Token);
        }
        catch (Exception ex)
        {
            error = ex;
        }
        question.Dispose();
        if (generation != _generation)
        {
            return;
        }
        _asking = false;
        _question = null;
        if (answer is not null)
        {
            Take(state.ChannelId, answer);
        }
        else
        {
            TakeFailure(state.ChannelId, error!);
        }
        if (_askAgain && generation == _generation)
        {
            _askAgain = false;
            Ask();
        }
    }

    private void TakeFailure(string channelId, Exception error)
    {
        if (isNotFound(error))
        {
            _broadcast = null;
            Show(new ChannelTune.NotFound(channelId));
            return;
        }
        long generation = _generation;
        onFailed(error);
        if (generation != _generation)
        {
            return;
        }
        var retryAt = time.GetUtcNow() + ErrorRetry[Math.Min(_errors, ErrorRetry.Length - 1)];
        _errors++;
        AskAt(retryAt);
        // What plays goes on by itself, a live channel's picture too: it is the session's.
        if (!IsPlaying && State is not ChannelTune.Live)
        {
            Show(new ChannelTune.Failed(channelId, error, retryAt));
        }
    }

    private void Take(string channelId, TvTune answer)
    {
        _errors = 0;
        var now = time.GetUtcNow();
        if (answer.NeedsSession)
        {
            // Asked again when the program ends, so the header follows the guide; how long it still runs is by the server's own clock.
            var left = answer.Program is { } program ? program.EndAt - answer.ServerTime : LiveAskAgain;
            _broadcast = null;
            AskAt(now + Clamp(left, MinRetune, LiveAskAgain));
            Show(new ChannelTune.Live(channelId, answer.Program));
            return;
        }
        if (OnAirTune.From(answer, now) is not { } onAir)
        {
            var retryAt = now + TimeSpan.FromSeconds(Math.Clamp(answer.RetryAfterSeconds ?? 300, 1, 300));
            _broadcast = null;
            AskAt(retryAt);
            Show(new ChannelTune.Unavailable(channelId, IsBetween: false, retryAt));
            return;
        }
        var next = onAir.SlotOverAt > now + MinRetune ? onAir.SlotOverAt : now + MinRetune;
        bool isSame = _broadcast is { } known && known.ProgramId == onAir.Program.Id && known.FileId == onAir.FileId;
        if (isSame && _broadcast!.Ended)
        {
            AskAt(next);
            Show(new ChannelTune.Unavailable(channelId, IsBetween: true, next));
            return;
        }
        if (!isSame)
        {
            _plays++;
            _broadcast = new Broadcast(onAir.Program.Id, onAir.FileId, $"tv:{channelId}:{onAir.Program.Id}:{_plays}");
        }
        AskAt(next);
        Show(new ChannelTune.OnAir(channelId, onAir, _broadcast!.PlayKey));
    }

    private static TimeSpan Clamp(TimeSpan value, TimeSpan least, TimeSpan most) => value < least ? least : value > most ? most : value;

    /// <summary>The play last handed to the player.</summary>
    private sealed class Broadcast(string programId, string fileId, string playKey)
    {
        public string ProgramId { get; } = programId;

        public string FileId { get; } = fileId;

        public string PlayKey { get; } = playKey;

        /// <summary>The player reached the end of its file.</summary>
        public bool Ended { get; set; }
    }
}
