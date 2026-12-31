using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.Api.Playback;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

// A live channel: the session decides whether there is a picture to load, and each load is a playback of its own.
public sealed partial class ChannelWatchViewModel
{
    private LivePicture? _live;

    // The channel that last had the picture, unless it had stopped by the time the viewer left it: a refused change goes back there.
    private string? _pictureOn;

    // Captions stay as the viewer has them from channel to channel.
    private bool _wantsCaptions;

    // Play on a paused picture whose session was over: that the channel is back at live is said once it is.
    private bool _isRejoining;

    /// <summary>Where the picture is behind live, and how far back it can go.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Behind), nameof(BehindSpoken))]
    public partial LiveTimelineView Timeline { get; private set; } = LiveTimelineView.AtLive;

    /// <summary>"−1:32"; empty at live.</summary>
    public string Behind => Timeline.IsAtLive ? "" : LiveText.BehindClock(Timeline.Behind);

    /// <summary>"92 seconds behind live".</summary>
    public string BehindSpoken => LiveText.Behind(Timeline);

    private void OnSessionChanged(object? sender, LiveWatch state)
    {
        if (_isClosed)
        {
            return;
        }
        switch (state)
        {
            case LiveWatch.Refused refused when refused.ChannelId == ChannelId:
                _pictureOn = _pictureOn == ChannelId ? null : _pictureOn;
                if (refused.Refusal.Kind != LiveRefusalKind.Unreachable && (_pictureOn ?? refused.BackTo) is { } before && before != ChannelId)
                {
                    GoBackTo(before, refused.Refusal);
                    return;
                }
                break;
            case LiveWatch.Ended ended when ended.ChannelId == _pictureOn:
                _pictureOn = null;
                break;
        }
        FollowLive();
        if (state is LiveWatch.Playing { IsResting: false } && _isRejoining)
        {
            _player!.Say(new PlaybackNotice(AppText.Get("web.tv.live.restarted"), ""));
        }
        if (state is LiveWatch.Playing { IsResting: false } or LiveWatch.Refused or LiveWatch.Ended or LiveWatch.Idle)
        {
            _isRejoining = false;
        }
        Refresh();
    }

    // The change was refused: the channel before plays on, and says why the other one does not.
    private void GoBackTo(string channelId, LiveRefusal refusal)
    {
        string refused = ChannelId;
        var (title, detail, _, _) = LiveText.Of(refusal);
        string reason = detail.Length > 0 ? detail : title;
        var notice = Channel is null ? new PlaybackNotice(reason, "", IsWarning: true)
            : new PlaybackNotice(AppText.Get("tv.live.switchFailed", ("channel", ChannelName)), reason, IsWarning: true);
        if (_arrival == Arrival.Stepped)
        {
            KeepRefusedStep(channelId, refused);
        }
        else
        {
            // One picked some other way leaves the keys where the picture is.
            ForgetRefusedStep();
        }
        GoTo(channelId, Arrival.Returned);
        _player!.Say(notice);
    }

    // Loads what the session says is there to play, and only on the channel the viewer is on.
    private void FollowLive()
    {
        if (_tuner!.State is not ChannelTune.Live || _sessions!.State is not LiveWatch.Playing playing || playing.ChannelId != ChannelId)
        {
            StopLive();
        }
        else if (_live is { } live && live.LoadKey == playing.LoadKey)
        {
            live.Playback.Take(playing.Session);
        }
        else
        {
            StopLive();
            StartLive(playing);
        }
    }

    private void StartLive(LiveWatch.Playing playing)
    {
        if (PlaybackUrl.ResolveSidecar(_server, playing.Session.MasterUrl) is not { } master)
        {
            // The address of a stream is on the server that made it; nothing else is asked for one.
            _logger.LogWarning("The server named a live stream somewhere else; it is not played");
            _dispatcher.Post(() => _sessions!.PlayerFailed());
            return;
        }
        var preferences = _preferences is { IsCompletedSuccessfully: true } read ? read.Result : PlaybackPreferences.Default;
        var playback = _parts.Live(new LiveChannelSource(master, playing.Session, PlayerTitle, "", preferences, _wantsCaptions));
        var live = new LivePicture(playback, playing.LoadKey);
        _live = live;
        playback.StatusChanged += OnLiveStatus;
        playback.TimelineChanged += OnTimelineChanged;
        playback.Failed += OnLiveFailed;
        playback.Settled += OnLiveSettled;
        playback.Stalled += OnLiveStalled;
        _sessions!.SetPaused(false);
        ShowTimeline(playback);
        _player!.Play(playback, PlayRequest.Channel(ChannelId));
    }

    private void StopLive()
    {
        if (_live is not { Playback: var playback })
        {
            return;
        }
        _live = null;
        _wantsCaptions = playback.ShowsCaptions;
        playback.StatusChanged -= OnLiveStatus;
        playback.TimelineChanged -= OnTimelineChanged;
        playback.Failed -= OnLiveFailed;
        playback.Settled -= OnLiveSettled;
        playback.Stalled -= OnLiveStalled;
        Timeline = LiveTimelineView.AtLive;
        IsAtLive = true;
        _player!.StopPicture();
    }

    private void OnLiveStatus(object? sender, ServerPlaybackStatus status)
    {
        if (_live is { HasPicture: false } live && sender == live.Playback && status.Phase == ServerPlaybackPhase.Playing)
        {
            live.HasPicture = true;
            GotPicture();
            Refresh();
        }
    }

    private void OnTimelineChanged(object? sender, EventArgs e)
    {
        if (_live is { } live && sender == live.Playback)
        {
            ShowTimeline(live.Playback);
        }
    }

    private void ShowTimeline(LiveChannelPlayback playback)
    {
        Timeline = playback.Timeline;
        IsAtLive = Timeline.IsAtLive;
    }

    private void OnLiveFailed(object? sender, bool isPicture)
    {
        if (sender == _live?.Playback)
        {
            _sessions!.PlayerFailed(isPicture);
        }
    }

    private void OnLiveSettled(object? sender, EventArgs e)
    {
        if (_live is { } live && sender == live.Playback)
        {
            _sessions!.PlaybackSettled(live.LoadKey);
        }
    }

    private void OnLiveStalled(object? sender, TimeSpan length)
    {
        if (sender == _live?.Playback)
        {
            _sessions!.Stalled(length);
        }
    }

    // The channel the viewer is on has its picture.
    private void GotPicture()
    {
        _pictureOn = ChannelId;
        if (_refusedStep is { } step && step.From != ChannelId)
        {
            ForgetRefusedStep();
        }
    }

    private void StopPicture()
    {
        StopProgram();
        StopLive();
    }

    // The player is closing and ends what plays itself.
    private void LetGoOfPicture()
    {
        if (_program?.Playback is { } playback)
        {
            playback.StatusChanged -= OnProgramStatus;
        }
        if (_live is { Playback: var live })
        {
            live.StatusChanged -= OnLiveStatus;
            live.TimelineChanged -= OnTimelineChanged;
            live.Failed -= OnLiveFailed;
            live.Settled -= OnLiveSettled;
            live.Stalled -= OnLiveStalled;
        }
        _program = null;
        _live = null;
    }

    /// <summary>The viewer's own try, after a refusal or an end.</summary>
    [RelayCommand]
    private void Retry() => _sessions?.Retry();

    /// <summary>To where the channel is, playing.</summary>
    [RelayCommand]
    private void GoLive()
    {
        if (_program is { HasPicture: true } play)
        {
            ProgramToLive(play);
        }
        else if (!RejoinFromRest() && _live is { } live)
        {
            live.Playback.GoLive();
            _sessions!.SetPaused(live.Playback.IsPaused);
        }
    }

    /// <summary>Play or pause on a live channel; false when the picture is an ordinary file's.</summary>
    public bool TogglePause()
    {
        if (!IsLive)
        {
            return false;
        }
        if (!RejoinFromRest() && _live is { } live)
        {
            if (live.Playback.IsPaused)
            {
                live.Playback.Resume();
            }
            else
            {
                live.Playback.Pause();
            }
            _sessions!.SetPaused(live.Playback.IsPaused);
        }
        return true;
    }

    /// <summary>Pauses a live channel; false when the picture is an ordinary file's.</summary>
    public bool Pause()
    {
        if (IsLive && _live is { Playback: { IsPaused: false } playback })
        {
            playback.Pause();
            _sessions!.SetPaused(playback.IsPaused);
        }
        return IsLive;
    }

    /// <summary>The viewer's skip on a live channel; false when the picture is an ordinary file's.</summary>
    public bool Skip(bool isForward)
    {
        if (isForward)
        {
            _live?.Playback.SkipForward();
        }
        else
        {
            _live?.Playback.SkipBack();
        }
        if (_live is { } live)
        {
            _sessions!.SetPaused(live.Playback.IsPaused);
        }
        return IsLive;
    }

    /// <summary>The viewer moved along a live channel's timeline, to <paramref name="behind"/> seconds before live.</summary>
    public void GoBehind(double behind)
    {
        if (_live is { } live)
        {
            live.Playback.GoBehind(behind);
            _sessions!.SetPaused(live.Playback.IsPaused);
        }
    }

    // A picture that rests has nothing left to play on from: Play is another start, at live.
    private bool RejoinFromRest()
    {
        if (_sessions?.State is not LiveWatch.Playing { IsResting: true })
        {
            return false;
        }
        _isRejoining = true;
        _sessions.Retry();
        return true;
    }

    private sealed class LivePicture(LiveChannelPlayback playback, string loadKey)
    {
        public LiveChannelPlayback Playback { get; } = playback;

        public string LoadKey { get; } = loadKey;

        /// <summary>The first frame came. A move along the timeline loads again and keeps it.</summary>
        public bool HasPicture { get; set; }
    }
}
