using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Watch;

/// <summary>
/// One player's stream of a live channel, from the press on a channel to the stop (the web's <c>lib/tv/liveSession.ts</c>). It
/// starts a session, waits until it is ready, keeps it alive, and stops it when the viewer leaves.
/// </summary>
/// <remarks>
/// The rules it keeps:
/// <list type="bullet">
/// <item>A change to another live channel names the session with the picture as the one it replaces, so a source with one stream
/// can change channel. That session stays until the new one is ready; when the change is refused, the state names the channel to
/// go back to.</item>
/// <item>A pick never waits for the one before: a start the viewer moved on from is let go, and what it made is stopped once it
/// answers, or once the next start has. Picks in quick succession settle on the last one before anything starts.</item>
/// <item>Every retry waits longer than the one before, at least as long as the server says, and stops after a bound.</item>
/// <item>A paused picture whose session ends, or whose player fails, rests as it is until the viewer presses Play.</item>
/// </list>
/// Used on the UI thread; <see cref="Changed"/> is raised there.
/// </remarks>
public sealed partial class LiveSessionController : IDisposable
{
    /// <summary>How often a starting session is read.</summary>
    internal static readonly TimeSpan StartPoll = TimeSpan.FromSeconds(1);

    /// <summary>A channel may take this long to get ready.</summary>
    internal static readonly TimeSpan StartGiveUp = TimeSpan.FromSeconds(45);

    /// <summary>How long a start may take to answer: the server gives a channel 30 seconds.</summary>
    internal static readonly TimeSpan StartDeadline = TimeSpan.FromSeconds(35);

    /// <summary>How long the repeat of a start that did not answer may take, a heartbeat, and a read.</summary>
    internal static readonly TimeSpan RequestDeadline = TimeSpan.FromSeconds(10);

    /// <summary>After this long of a channel not starting, or not coming back, only the viewer tries again.</summary>
    internal static readonly TimeSpan GiveUp = TimeSpan.FromMinutes(10);

    /// <summary>Channels picked closer together than this settle on the last one before it is started.</summary>
    internal static readonly TimeSpan QuickPick = TimeSpan.FromMilliseconds(300);

    /// <summary>The session of a channel the viewer left is given up after this long with no word of where they are.</summary>
    internal static readonly TimeSpan LeftBehind = TimeSpan.FromMinutes(3);

    /// <summary>How long after a change of channel an earlier start can still reach the server and end the session they went on to.</summary>
    internal static readonly TimeSpan Overtaken = TimeSpan.FromSeconds(10);

    /// <summary>A session the server ended is started again by itself at most this often in a row.</summary>
    internal const int MaxRestarts = 3;

    private readonly ILiveSessionServer _server;
    private readonly TimeProvider _time;
    private readonly Func<double> _random;
    private readonly string _playerId = Guid.NewGuid().ToString();
    private readonly WatchTimer _retry;
    private readonly WatchTimer _poll;
    private readonly WatchTimer _recover;
    private readonly WatchTimer _away;
    private readonly WatchTimer _settle;
    private readonly IUiDispatcher _dispatcher;

    // The session with the picture, or that had it last: where a refused change goes back to, also once the server ended it.
    private Held? _held;

    // The session of the channel the viewer is on while it is not ready, on top of _held.
    private Held? _opening;

    // The session of a channel the viewer moved on from before it was ready, until the next start has answered.
    private string? _unfinished;
    private Flight? _flight;
    private string? _target;

    // Another target drops the polls and retries of the one before.
    private long _generation;
    private DateTimeOffset _pickedAt = DateTimeOffset.MinValue;
    private bool _paused;
    private int _unavailableFailures;
    private DateTimeOffset? _unavailableSince;
    private int _restarts;
    private int _playerFailures;
    private DateTimeOffset? _playerFailingSince;
    private int _loads;

    // What a waiting retry does, to do it sooner once the server is reachable again, and until when the server asked to wait.
    private (Action Run, DateTimeOffset NotBefore)? _waiting;

    public LiveSessionController(ILiveSessionServer server, IUiDispatcher dispatcher, TimeProvider time, Func<double>? random = null)
    {
        _server = server;
        _time = time;
        _dispatcher = dispatcher;
        _random = random ?? Random.Shared.NextDouble;
        _retry = new WatchTimer(time, dispatcher);
        _poll = new WatchTimer(time, dispatcher);
        _recover = new WatchTimer(time, dispatcher);
        _away = new WatchTimer(time, dispatcher);
        _settle = new WatchTimer(time, dispatcher);
    }

    public event EventHandler<LiveWatch>? Changed;

    public LiveWatch State { get; private set; } = new LiveWatch.Idle();

    private DateTimeOffset Now => _time.GetUtcNow();

    // The session with the picture, unless the server ended it: then it is only remembered.
    private Held? Kept => _held is { Session.HasEnded: false } held ? held : null;

    /// <summary>The viewer is on live channel <paramref name="channelId"/>: goes on with the session held for it, or starts one.</summary>
    public void Watch(string channelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        _away.Clear();
        if (_target == channelId && State is not LiveWatch.Idle)
        {
            return;
        }
        var now = Now;
        // Close on the heels of a pick that has not been answered: more may follow.
        bool isQuick = (_flight is not null || _opening is not null || _settle.IsWaiting) && now - _pickedAt < QuickPick;
        _pickedAt = now;
        LetGo();
        Retarget(channelId);
        if (Resume(channelId))
        {
            return;
        }
        // The server ends an unfinished start itself when this player's next one arrives; it is stopped only after that.
        _unfinished = _opening?.Session.Id ?? _unfinished;
        Drop(_opening);
        _opening = null;
        if (!isQuick)
        {
            Begin(channelId);
            return;
        }
        _settle.Set(QuickPick, () => Begin(channelId));
        Show(new LiveWatch.Starting(channelId, now));
    }

    /// <summary>
    /// The viewer is on a channel that has not said yet whether it is live. The session of the one they left has no picture
    /// meanwhile: it is kept for the change that may follow, but not for good.
    /// </summary>
    public void Unsettled(string channelId)
    {
        if (_target == channelId)
        {
            _away.Clear();
        }
        else if (_target is not null)
        {
            if (Kept is not null || _opening is not null || _flight is not null)
            {
                LeaveLater();
            }
            else
            {
                Leave();
            }
        }
    }

    /// <summary>The viewer's own try after a refusal, an end or a rest.</summary>
    public void Retry()
    {
        if (_target is not { } channelId || _flight is not null)
        {
            return;
        }
        bool isResting = State is LiveWatch.Playing { IsResting: true };
        _paused = false;
        Retarget(channelId);
        if (_held?.ChannelId == channelId)
        {
            _held.IsSuspect = true;
        }
        // The session may still be alive: it is read, not replaced. Not from a rest: Play is at live, in a new one.
        if (isResting || !Resume(channelId))
        {
            Begin(channelId);
        }
    }

    /// <summary>The viewer left live channels: every session is stopped.</summary>
    public void Leave()
    {
        _target = null;
        _generation++;
        ClearRetries();
        _away.Clear();
        LetGo();
        foreach (var mine in new[] { _opening, _held })
        {
            Drop(mine);
            if (mine is { Session.HasEnded: false })
            {
                _server.Stop(mine.Session.Id);
            }
        }
        _opening = null;
        _held = null;
        StopUnfinished();
        Show(new LiveWatch.Idle());
    }

    /// <summary>Whether the viewer has the picture paused, for the next heartbeat.</summary>
    public void SetPaused(bool isPaused) => _paused = isPaused;

    /// <summary>The picture stood still this long, waiting for more.</summary>
    public void Stalled(TimeSpan length)
    {
        if (_held is not null)
        {
            _held.Stalls = _held.Stalls.With(length);
        }
    }

    /// <summary>The picture of load <paramref name="loadKey"/> has played well for a while: earlier failures stop counting.</summary>
    public void PlaybackSettled(string loadKey)
    {
        if (State is LiveWatch.Playing playing && playing.LoadKey == loadKey)
        {
            _restarts = 0;
            _playerFailures = 0;
            _playerFailingSince = null;
        }
    }

    /// <summary>The server is reachable again: a retry that waits goes out now, unless the server asked for the wait.</summary>
    public void NetworkBack()
    {
        _playerFailures = 0;
        if (_flight is not null)
        {
            _flight.Lost = 0;
        }
        if (_waiting is { } waiting && Now >= waiting.NotBefore && (_retry.IsWaiting || _recover.IsWaiting))
        {
            _retry.Clear();
            _recover.Clear();
            _waiting = null;
            waiting.Run();
        }
    }

    /// <summary>The server said that session <paramref name="sessionId"/> ended (<c>tv.session_ended</c>).</summary>
    public void SessionEnded(string sessionId, string reason)
    {
        if (_opening?.Session.Id == sessionId)
        {
            // One that never got ready says more than its reason: it is read.
            ReadAgain(_opening);
        }
        else if (_held?.Session.Id == sessionId)
        {
            Ended(_held, reason);
        }
    }

    /// <summary>
    /// The player met an error it cannot play through. After a wait the session is read: it may have ended, with a reason to show,
    /// or it lives and its address is loaded again.
    /// </summary>
    /// <param name="isPicture">This PC could not show the picture. The source's own HEVC is then not asked for again.</param>
    public void PlayerFailed(bool isPicture = false)
    {
        if (_held is not { } held || _target != held.ChannelId || State is not LiveWatch.Playing playing)
        {
            return;
        }
        if (isPicture && held.Session.IsHevc)
        {
            _server.HevcFailed(held.ChannelId);
            if (!_paused)
            {
                // Nothing to go back to when H.264 is refused: it would fail again.
                Drop(held);
                _held = null;
                _unfinished = held.Session.Id;
                Begin(held.ChannelId);
                return;
            }
        }
        held.IsSuspect = true;
        if (_paused)
        {
            Show(playing with { IsResting = true });
            return;
        }
        FailedOnce(held, TimeSpan.Zero);
        if (_held == held)
        {
            Show(new LiveWatch.Recovering(held.ChannelId));
        }
    }

    public void Dispose()
    {
        Changed = null;
        Leave();
    }

    /// <summary>Always the last step: who hears it may go to another channel at once.</summary>
    private void Show(LiveWatch state)
    {
        State = state;
        Changed?.Invoke(this, state);
    }

    private void LeaveLater()
    {
        if (!_away.IsWaiting)
        {
            _away.Set(LeftBehind, Leave);
        }
    }

    private void Retarget(string channelId)
    {
        _target = channelId;
        _generation++;
        ClearRetries();
        _unavailableFailures = 0;
        _unavailableSince = null;
        _restarts = 0;
        _playerFailures = 0;
        _playerFailingSince = null;
    }

    private void ClearRetries()
    {
        _retry.Clear();
        _poll.Clear();
        _recover.Clear();
        _settle.Clear();
        _waiting = null;
    }

    // Goes on with the session held for the channel; false when there is none to go on with.
    private bool Resume(string channelId)
    {
        if (_held is not { Session.HasEnded: false, IsPromised: false } held || held.ChannelId != channelId)
        {
            return false;
        }
        // The channel the viewer turned back from would replace it once ready.
        _unfinished = _opening?.Session.Id ?? _unfinished;
        if (_unfinished is not null)
        {
            Drop(_opening);
            _opening = null;
            StopUnfinished();
            held.IsSuspect = true;
        }
        if (held.IsSuspect)
        {
            RecoverAfter(TimeSpan.Zero, held, TimeSpan.Zero);
            Show(new LiveWatch.Recovering(channelId));
        }
        else
        {
            Follow(held);
        }
        return true;
    }

    // The viewer moved on from the start on its way: nothing waits for it, and nothing is asked again.
    private void LetGo()
    {
        if (_flight is not { } flight)
        {
            return;
        }
        Settle(flight);
        if (flight.Requests > 0 && _held is not null)
        {
            _held.IsPromised = true;
        }
    }

    private void Drop(Held? mine)
    {
        if (mine is not null)
        {
            mine.Heartbeat.Clear();
            mine.IsDropped = true;
        }
    }

    private void StopUnfinished()
    {
        if (_unfinished is { } id)
        {
            _unfinished = null;
            StopUnheld(id);
        }
    }

    // Stops what a start made that nobody waits for; never a session in use (a repeat may have taken it).
    private void StopUnheld(string sessionId)
    {
        if (_held?.Session.Id != sessionId && _opening?.Session.Id != sessionId)
        {
            _server.Stop(sessionId);
        }
    }

    // A session ended for a change of the viewer's own that came to nothing, or that they had moved on from.
    private bool IsOvertaken(string? reason) => reason == TvEndReasons.Replaced && Now - _pickedAt < Overtaken;

    private void Later(WatchTimer timer, TimeSpan delay, TimeSpan asked, Action run)
    {
        void Fire()
        {
            _waiting = null;
            run();
        }
        _waiting = (Fire, Now + asked);
        timer.Set(delay, Fire);
    }

    /// <summary>A session this player has on the server.</summary>
    private sealed class Held(string channelId, TvLiveSession session, bool tookHevc, DateTimeOffset since, WatchTimer heartbeat)
    {
        public string ChannelId { get; } = channelId;

        public TvLiveSession Session { get; set; } = session;

        /// <summary>Its start said that the player takes HEVC.</summary>
        public bool TookHevc { get; } = tookHevc;

        /// <summary>A channel's time to get ready counts from here.</summary>
        public DateTimeOffset Since { get; set; } = since;

        public WatchTimer Heartbeat { get; } = heartbeat;

        public LiveStalls Stalls { get; set; }

        /// <summary>Only the answer of the last read is heard.</summary>
        public int Reads { get; set; }

        /// <summary>It may have ended, or its player failed, since it was last read: read before it is loaded again.</summary>
        public bool IsSuspect { get; set; }

        /// <summary>A start the viewer moved on from named it as the one to replace and may still end it.</summary>
        public bool IsPromised { get; set; }

        /// <summary>No longer this player's to keep alive.</summary>
        public bool IsDropped { get; set; }
    }

    /// <summary>One start. A request of it that got no answer may have landed all the same, so it is sent again exactly as it was.</summary>
    private sealed class Flight(string channelId, string? replaces)
    {
        public string ChannelId { get; } = channelId;

        public string AttemptId { get; } = Guid.NewGuid().ToString();

        public string? Replaces { get; } = replaces;

        /// <summary>Asked once: a repeat has to say the same.</summary>
        public TvClientCapabilities? Capabilities { get; set; }

        public bool TookHevc => Capabilities is { TakesHevc: true };

        /// <summary>How many requests went out: only one that did can have made a session.</summary>
        public int Requests { get; set; }

        /// <summary>Requests in a row with no answer.</summary>
        public int Lost { get; set; }

        public DateTimeOffset? LostSince { get; set; }

        /// <summary>Settled or let go: a later answer belongs to nobody.</summary>
        public bool IsOver { get; set; }
    }
}
