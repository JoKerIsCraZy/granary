using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Watch;

public sealed partial class LiveSessionController
{
    private void Begin(string channelId)
    {
        if (_flight is not null)
        {
            return;
        }
        // The server finds an unfinished one by itself; it is named only when there is no other.
        var flight = new Flight(channelId, Kept?.Session.Id ?? _unfinished);
        _flight = flight;
        if (!(State is LiveWatch.Starting starting && starting.ChannelId == channelId))
        {
            Show(new LiveWatch.Starting(channelId, Now));
        }
        if (!flight.IsOver)
        {
            Send(flight);
        }
    }

    // One request of a start. One the viewer moved on from is left to answer, so that what it made can be stopped.
    private async void Send(Flight flight)
    {
        TvLiveSession? session = null;
        Exception? error = null;
        try
        {
            using var deadline = new CancellationTokenSource(flight.Requests == 0 ? StartDeadline : RequestDeadline, _time);
            flight.Capabilities ??= await _server.GetCapabilitiesAsync(flight.ChannelId, deadline.Token);
            string installationId = await _server.GetInstallationIdAsync(deadline.Token);
            if (flight.IsOver)
            {
                return;
            }
            flight.Requests++;
            session = await _server.StartAsync(flight.ChannelId,
                new TvLiveSessionStart(installationId, _playerId, flight.AttemptId, flight.Capabilities, flight.Replaces), deadline.Token);
        }
        catch (Exception ex)
        {
            error = ex;
        }
        if (session is not null)
        {
            Answered(flight, session);
        }
        else if (!flight.IsOver)
        {
            Failed(flight, error!);
        }
    }

    // The start is over: nothing of it is asked again.
    private void Settle(Flight flight)
    {
        flight.IsOver = true;
        _flight = null;
        _retry.Clear();
    }

    private void Answered(Flight flight, TvLiveSession session)
    {
        if (flight.IsOver)
        {
            // The viewer moved on, or left, while it started: nobody watches what it made.
            StopUnheld(session.Id);
            return;
        }
        Settle(flight);
        bool ranOut = session is { HasEnded: true, Refusal: null } && LiveSessionRules.Restarts(session.EndReason);
        if (flight.Requests > 1 && ranOut && _restarts < MaxRestarts)
        {
            // Its answers were lost until then. Nobody refused the channel.
            _restarts++;
            Begin(flight.ChannelId);
            return;
        }
        var opening = new Held(flight.ChannelId, session, flight.TookHevc, Now, new WatchTimer(_time, _dispatcher));
        _opening = opening;
        StopUnfinished();
        KeepAlive(opening);
        Follow(opening);
    }

    private void Failed(Flight flight, Exception error)
    {
        if (LiveSessionRules.IsUnanswered(error))
        {
            Unanswered(flight, LiveSessionRules.RetryAfter(error));
            return;
        }
        Settle(flight);
        // The server may have refused it before it gave the unfinished one up.
        StopUnfinished();
        Refuse(flight.ChannelId, LiveSessionRules.Refusal(error, Now, _unavailableFailures), flight.TookHevc);
    }

    // A request of the start got no answer: the same start is asked again after a wait, or given up.
    private void Unanswered(Flight flight, TimeSpan asked)
    {
        flight.LostSince ??= Now;
        if (Now - flight.LostSince >= GiveUp)
        {
            Unreachable(flight.ChannelId);
            return;
        }
        var wait = LiveSessionRules.ReconnectWait(flight.Lost, asked, _random());
        flight.Lost++;
        Later(_retry, wait, asked, () => Send(flight));
        Show(new LiveWatch.Recovering(flight.ChannelId));
    }

    // The server did not answer for too long. The sessions are stopped, as far as a stop gets through, so their streams are free.
    private void Unreachable(string channelId)
    {
        if (_flight is not null)
        {
            Settle(_flight);
        }
        var held = _held;
        Drop(held);
        _held = null;
        if (held is not null)
        {
            _server.Stop(held.Session.Id);
        }
        StopUnfinished();
        Show(new LiveWatch.Refused(channelId, new LiveRefusal(LiveRefusalKind.Unreachable)));
    }

    // Shows a session once it is ready; reads it again while it is not.
    private void Follow(Held mine)
    {
        if (mine.Session.HasEnded)
        {
            if (mine == _opening)
            {
                OpeningOver(mine);
            }
            else
            {
                Ended(mine, mine.Session.EndReason ?? TvEndReasons.Expired);
            }
            return;
        }
        if (!mine.Session.IsStarting)
        {
            if (mine == _opening)
            {
                // The change is made: the session it replaced is over on the server.
                Drop(_held);
                _held = mine;
                _opening = null;
            }
            ShowHeld();
            return;
        }
        // From its own start, not from when the viewer picked it.
        if (Now - mine.Since >= StartGiveUp)
        {
            Drop(mine);
            if (mine == _opening)
            {
                _opening = null;
            }
            else
            {
                _held = null;
            }
            _server.Stop(mine.Session.Id);
            Refuse(mine.ChannelId, LiveSessionRules.NotStarting(Now, _unavailableFailures), mine.TookHevc);
            return;
        }
        _poll.Set(StartPoll, () => ReadAgain(mine));
        if (!(State is LiveWatch.Starting starting && starting.ChannelId == mine.ChannelId))
        {
            Show(new LiveWatch.Starting(mine.ChannelId, Now));
        }
    }

    // Reads a session that is not ready, now: a read that waits, or is on its way, is not heard.
    private async void ReadAgain(Held mine)
    {
        _poll.Clear();
        long generation = _generation;
        int read = ++mine.Reads;
        var next = await ReadAsync(mine);
        if (generation != _generation || read != mine.Reads || (mine != _opening && mine != _held))
        {
            return;
        }
        // A read that failed in passing is made again; the give-up time still counts.
        mine.Session = next.Session ?? mine.Session;
        Follow(mine);
    }

    private async Task<(TvLiveSession? Session, Exception? Error)> ReadAsync(Held mine)
    {
        try
        {
            using var deadline = new CancellationTokenSource(RequestDeadline, _time);
            return (await _server.ReadAsync(mine.Session.Id, deadline.Token), null);
        }
        catch (Exception ex)
        {
            return (null, ex);
        }
    }

    // A start that was answered and then came to nothing: a refusal like any other.
    private void OpeningOver(Held opening)
    {
        Drop(opening);
        _opening = null;
        if (IsOvertaken(opening.Session.EndReason) && _restarts < MaxRestarts)
        {
            _restarts++;
            Begin(opening.ChannelId);
            return;
        }
        Refuse(opening.ChannelId, LiveSessionRules.Refusal(opening.Session, Now, _unavailableFailures), opening.TookHevc);
    }

    private void ShowHeld()
    {
        if (_held is not { } held)
        {
            return;
        }
        _paused = false;
        _loads++;
        Show(new LiveWatch.Playing(held.ChannelId, held.Session, $"{held.Session.Id}:{_loads}"));
    }

    private void Refuse(string channelId, LiveRefusal refused, bool tookHevc)
    {
        if (_server.AfterRefusal(channelId, refused, tookHevc) is not { } refusal)
        {
            Begin(channelId);
            return;
        }
        if (_held is { } back && back.ChannelId != channelId)
        {
            // The channel that was playing is gone back to. The server may have ended its session to make room: it is read first.
            back.IsSuspect = true;
            LeaveLater();
            Show(new LiveWatch.Refused(channelId, refusal, back.ChannelId));
            return;
        }
        if (Kept is { } kept)
        {
            // The viewer had turned back to this channel and its new start came to nothing: its session is gone on with.
            kept.IsPromised = false;
            RecoverAfter(TimeSpan.Zero, kept, TimeSpan.Zero);
            Show(new LiveWatch.Recovering(channelId));
            return;
        }
        if (refusal is { Kind: LiveRefusalKind.Unavailable, RetryAt: { } retryAt })
        {
            _unavailableSince ??= Now;
            if (Now - _unavailableSince >= GiveUp)
            {
                refusal = new LiveRefusal(LiveRefusalKind.Unavailable);
            }
            else
            {
                _unavailableFailures++;
                BeginAfter(retryAt - Now, channelId);
            }
        }
        Show(new LiveWatch.Refused(channelId, refusal));
    }

    private void BeginAfter(TimeSpan wait, string channelId)
    {
        long generation = _generation;
        Later(_retry, wait, wait, () =>
        {
            if (generation == _generation && _target == channelId)
            {
                Begin(channelId);
            }
        });
    }

    private void KeepAlive(Held mine) =>
        mine.Heartbeat.Set(TimeSpan.FromSeconds(Math.Max(1, mine.Session.HeartbeatIntervalSeconds)), () => Beat(mine));

    private bool IsMine(Held mine) => (mine == _held || mine == _opening) && mine is { IsDropped: false, Session.HasEnded: false };

    private async void Beat(Held mine)
    {
        if (!IsMine(mine))
        {
            return;
        }
        var known = mine.Session;
        TvLiveSession? session = null;
        Exception? error = null;
        try
        {
            using var deadline = new CancellationTokenSource(RequestDeadline, _time);
            session = await _server.SendHeartbeatAsync(known.Id, _paused, mine.Stalls, deadline.Token);
        }
        catch (Exception ex)
        {
            error = ex;
        }
        if (!IsMine(mine))
        {
            return;
        }
        if (error is not null && LiveSessionRules.IsGone(error))
        {
            await SessionGone(mine);
            return;
        }
        if (session is not null && mine == _held)
        {
            if (session.HasEnded)
            {
                Ended(mine, session.EndReason ?? TvEndReasons.Expired);
                return;
            }
            // Older than what a read has said meanwhile: nothing to learn from it.
            if (mine.Session == known)
            {
                if (session.IsStarting && !known.IsStarting)
                {
                    // The stream is set up anew under the session: its time to get ready counts from now.
                    mine.Since = Now;
                }
                mine.Session = session;
                KeepAlive(mine);
                if (State is LiveWatch.Playing playing && playing.ChannelId == mine.ChannelId)
                {
                    Show(playing with { Session = session });
                }
                return;
            }
        }
        // One that is not ready yet is followed by its reads, and one that failed in passing by the next heartbeat.
        KeepAlive(mine);
    }

    // The server no longer has the session: its record may still say why.
    private async Task SessionGone(Held mine)
    {
        if (mine == _opening)
        {
            ReadAgain(mine);
            return;
        }
        var (record, _) = await ReadAsync(mine);
        if (mine == _held && IsMine(mine))
        {
            Ended(mine, record?.EndReason ?? TvEndReasons.Expired);
        }
    }

    // One more failure of the player, or of the read after it: wait longer, or stop asking.
    private void FailedOnce(Held held, TimeSpan asked)
    {
        _playerFailingSince ??= Now;
        if (Now - _playerFailingSince >= GiveUp)
        {
            Unreachable(held.ChannelId);
            return;
        }
        var wait = LiveSessionRules.ReconnectWait(_playerFailures, asked, _random());
        _playerFailures++;
        RecoverAfter(wait, held, asked);
    }

    // Reads the held session after a wait, and loads its address again when it lives.
    private void RecoverAfter(TimeSpan wait, Held held, TimeSpan asked)
    {
        long generation = _generation;
        Later(_recover, wait, asked, async () =>
        {
            if (_held != held || generation != _generation)
            {
                return;
            }
            var (session, error) = await ReadAsync(held);
            if (_held != held || generation != _generation)
            {
                return;
            }
            if (session is not null)
            {
                held.Session = session;
                held.IsSuspect = false;
                if (session.IsStarting)
                {
                    held.Since = Now;
                }
                Follow(held);
            }
            else if (LiveSessionRules.IsGone(error!))
            {
                Ended(held, TvEndReasons.Expired);
            }
            else
            {
                FailedOnce(held, LiveSessionRules.RetryAfter(error));
            }
        });
    }

    // The held session is over on the server.
    private void Ended(Held held, string reason)
    {
        Drop(held);
        if (_target != held.ChannelId || _flight is not null || _opening is not null || _settle.IsWaiting)
        {
            // Not what is on screen: the viewer is changing channel, or this channel's own start is on its way. It stays the
            // channel a refused change goes back to.
            held.Session = held.Session with { State = "ended", EndReason = reason };
            return;
        }
        _held = null;
        _generation++;
        _retry.Clear();
        _poll.Clear();
        _recover.Clear();
        _waiting = null;
        if (_away.IsWaiting)
        {
            // The viewer is on another channel that has not said what it is: the one they left is not started again.
            _away.Clear();
            _target = null;
            Show(new LiveWatch.Idle());
            return;
        }
        if (_paused && State is LiveWatch.Playing playing)
        {
            // However it ended: only the viewer's Play goes on from a paused picture.
            Show(playing with { IsResting = true });
            return;
        }
        if (reason == TvEndReasons.UnsupportedSource)
        {
            Refuse(held.ChannelId, new LiveRefusal(LiveRefusalKind.Unsupported), held.TookHevc);
            return;
        }
        if ((LiveSessionRules.Restarts(reason) || IsOvertaken(reason)) && _restarts < MaxRestarts)
        {
            _restarts++;
            Begin(held.ChannelId);
            return;
        }
        Show(new LiveWatch.Ended(held.ChannelId, reason));
    }
}
