using Granary.Core.Playback;
using Granary.Core.Texts;

namespace Granary.Core.LiveTv.Watch;

// The look at the picture twice a second: whether it moves, how far it is from live, and what to do about it.
public sealed partial class LiveChannelPlayback
{
    private void Look()
    {
        if (_stopped || _failed)
        {
            return;
        }
        var state = _engine.Current;
        double now = Now;
        if (state.LoadId == _loadId)
        {
            Follow(state, now);
        }
        else if (now - _loadedAt >= GiveUp.TotalSeconds)
        {
            Fail();
        }
        if (!_failed && !_stopped)
        {
            ShowTimeline();
            _sample.Set(Sample, Look);
        }
    }

    private void Follow(PlaybackSnapshot state, double now)
    {
        if (!_started)
        {
            if (now - _loadedAt >= GiveUp.TotalSeconds)
            {
                Fail();
            }
            return;
        }
        Advance(state, now);
        if (_failed)
        {
            return;
        }
        if (now - _tracksAt >= TracksEvery.TotalSeconds)
        {
            _tracksAt = now;
            ReadTracks();
        }
        if (!_paused && Place() is { } place)
        {
            Keep(place, LoadedEnd(state) - _position);
        }
    }

    // Whether the picture moves: played long enough, earlier failures are forgotten; still for too long, it has failed.
    private void Advance(PlaybackSnapshot state, double now)
    {
        double position = state.Position.TotalSeconds;
        double advanced = position - _position;
        _position = position;
        _edge.Note(LoadedEnd(state), position, now);
        if (_paused)
        {
            _advancedAt = now;
        }
        else if (advanced > 0)
        {
            _advancedAt = now;
            // A seek is no playing.
            if (!_settled && advanced < 3)
            {
                _played += advanced;
                if (_played >= SettledAfter.TotalSeconds)
                {
                    _settled = true;
                    Settled?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        else if (now - _advancedAt >= GiveUp.TotalSeconds)
        {
            Fail();
        }
    }

    private void Keep(LivePlace now, double ahead)
    {
        if (!_following)
        {
            SetSpeed(1);
            if (now.Live - now.At < 1)
            {
                // The channel's source stood still for a while, and the picture has come up to live.
                _following = true;
            }
            else if (now.At < now.Earliest - 2 * (_playlist?.TargetSeconds ?? 2))
            {
                // The channel no longer keeps this: its window moved past while the picture waited.
                GoTo(now.Earliest, now, isFollowing: false);
                Say(AppText.Get("web.tv.live.leftWindow"));
            }
            return;
        }
        double behindEnd = now.End - now.At;
        if (_follow.IsLost(behindEnd, ahead))
        {
            GoTo(now.Live, now, isFollowing: true);
        }
        else if (_speed < 1)
        {
            SetSpeed(behindEnd >= _follow.SlowUntil ? 1 : _speed);
        }
        else if (_speed > 1)
        {
            SetSpeed(behindEnd <= _follow.FastUntil ? 1 : _speed);
        }
        else if (behindEnd < _follow.SlowBelow && ahead < _follow.SlowFloor)
        {
            SetSpeed(1 - Nudge);
        }
        else if (behindEnd > _follow.FastAbove)
        {
            SetSpeed(1 + Nudge);
        }
    }

    // The end of the stretch the picture is in.
    private double LoadedEnd(PlaybackSnapshot state)
    {
        double at = state.Position.TotalSeconds;
        foreach (var range in state.Buffered)
        {
            if (at >= range.StartSeconds - 1 && at <= range.EndSeconds)
            {
                return range.EndSeconds;
            }
        }
        return at;
    }

    private void OnStateChanged(object? sender, PlaybackSnapshot state) => _dispatcher.Post(() =>
    {
        if (_stopped || _failed || state.LoadId != _loadId)
        {
            return;
        }
        if (state.IsAtEnd)
        {
            // It could not read on: a live stream has no end.
            Fail();
            return;
        }
        if (state.HasStarted && !_started)
        {
            Started(state);
        }
        FollowStall(state);
    });

    private void Started(PlaybackSnapshot state)
    {
        if (state.IsAudioOnly && _session.IsHevc)
        {
            Fail(isPicture: true);
            return;
        }
        _started = _hasPlayed = true;
        _goingTo = null;
        _advancedAt = _movedAt = Now;
        _position = state.Position.TotalSeconds;
        _edge.Note(LoadedEnd(state), _position, Now);
        if (_paused)
        {
            // Another load while the viewer had paused.
            _engine.SetPaused(true);
        }
        ShowStatus();
        ReadTracks();
        ShowTimeline();
    }

    private void FollowStall(PlaybackSnapshot state)
    {
        if (!state.IsBuffering)
        {
            EndStall();
        }
        else if (_started && !_paused && _stalledSince is null && Now - _movedAt >= MoveGrace.TotalSeconds)
        {
            _stalledSince = Now;
        }
    }

    private void EndStall()
    {
        if (_stalledSince is { } since)
        {
            _stalledSince = null;
            Stalled?.Invoke(this, TimeSpan.FromSeconds(Now - since));
        }
    }

    private void OnEnded(object? sender, PlaybackEnded ended) => _dispatcher.Post(() =>
    {
        if (!_stopped && ended.LoadId == _loadId && ended.Reason != PlaybackEndReason.Stopped)
        {
            Fail();
        }
    });
}
