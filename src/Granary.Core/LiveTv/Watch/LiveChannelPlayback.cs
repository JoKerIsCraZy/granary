using System.Globalization;
using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv.Watch;

/// <summary>What <see cref="LiveChannelPlayback"/> plays: a session's stream, and what the player's page says of it.</summary>
/// <param name="Master">The stream's address. It is the right to watch: it goes to the media proxy and nowhere else.</param>
/// <param name="ShowsCaptions">The viewer had captions on, on the channel before.</param>
public sealed record LiveChannelSource(Uri Master, TvLiveSession Session, string Title, string Subtitle, PlaybackPreferences Preferences, bool ShowsCaptions)
{
    public override string ToString() => $"live source of {Session}";
}

/// <summary>
/// The player's part of a live channel (the web's <c>components/tv/LivePlayer.tsx</c>): it loads a session's stream, keeps the
/// viewer at live or where they went back to, and says when the picture stands still or fails. Starting, keeping and stopping the
/// session is <see cref="LiveSessionController"/>'s: a failure here is told to it, and another load is another playback.
/// </summary>
/// <remarks>
/// Used on the UI thread. mpv cannot seek a live stream but within what it holds, so a place further back is a new load of the same
/// stream from an older segment. Each load counts its own seconds.
/// </remarks>
public sealed partial class LiveChannelPlayback : IServerPlayback
{
    /// <summary>How often the picture is looked at.</summary>
    internal static readonly TimeSpan Sample = TimeSpan.FromMilliseconds(500);

    /// <summary>A picture that does not come, or stands still, for this long has failed.</summary>
    internal static readonly TimeSpan GiveUp = TimeSpan.FromSeconds(45);

    /// <summary>After playing this long, earlier failures stop counting.</summary>
    internal static readonly TimeSpan SettledAfter = TimeSpan.FromSeconds(60);

    /// <summary>How long a move of the viewer's own may wait for data before it counts as a stall.</summary>
    internal static readonly TimeSpan MoveGrace = TimeSpan.FromSeconds(3);

    /// <summary>How often the captions the stream carries are looked for: they are found only once some were sent.</summary>
    internal static readonly TimeSpan TracksEvery = TimeSpan.FromSeconds(4);

    /// <summary>How much slower or faster a picture that is too close to the end, or too far from it, plays.</summary>
    private const double Nudge = 0.05;

    private readonly IPlaybackEngine _engine;
    private readonly IMediaProxy _proxy;
    private readonly LivePlaylistReader _playlists;
    private readonly LiveTvClock _clock;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILogger<LiveChannelPlayback> _logger;
    private readonly LiveChannelSource _source;
    private readonly WatchTimer _sample;
    private readonly long _created;
    private readonly CancellationTokenSource _closing = new();
    private readonly LiveEdge _edge = new();
    private TvLiveSession _session;
    private LivePlaylist? _playlist;
    private LiveFollow _follow = LiveFollow.Default;
    private IMediaRoute? _route;
    private long _loadId;
    private int _loads;
    private double _loadedAt;
    private bool _started;
    private bool _hasPlayed;
    private bool _following = true;
    private bool _paused;
    private double _speed = 1;
    private double _position;
    private double _advancedAt;
    private double _played;
    private bool _settled;
    private bool _failed;
    private bool _stopped;
    private double? _stalledSince;
    private double _movedAt = double.NegativeInfinity;
    private double _tracksAt = double.NegativeInfinity;

    // How far behind live a load on its way starts: what the timeline says until it plays.
    private double? _goingTo;

    public LiveChannelPlayback(LiveChannelSource source, IPlaybackEngine engine, IMediaProxy proxy, LivePlaylistReader playlists, LiveTvClock clock,
        IUiDispatcher dispatcher, TimeProvider time, ILogger<LiveChannelPlayback> logger)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(engine);
        _source = source;
        _session = source.Session;
        _engine = engine;
        _proxy = proxy;
        _playlists = playlists;
        _clock = clock;
        _dispatcher = dispatcher;
        _time = time;
        _logger = logger;
        _created = time.GetTimestamp();
        _sample = new WatchTimer(time, dispatcher);
        _wantsCaptions = source.ShowsCaptions;
        Timeline = ReadTimeline();
        _engine.StateChanged += OnStateChanged;
        _engine.Ended += OnEnded;
    }

    /// <summary>The picture failed for good; true when this PC could not show it, though the sound came.</summary>
    public event EventHandler<bool>? Failed;

    /// <summary>The picture has played well for a while.</summary>
    public event EventHandler? Settled;

    /// <summary>The picture stood still this long, waiting for more.</summary>
    public event EventHandler<TimeSpan>? Stalled;

    public event EventHandler? TimelineChanged;

    /// <summary>Where the picture is behind live, and how far back it can go.</summary>
    public LiveTimelineView Timeline { get; private set; }

    /// <summary>The viewer paused.</summary>
    public bool IsPaused => _paused;

    private double Now => _time.GetElapsedTime(_created).TotalSeconds;

    private double Window => _session.TimeshiftWindowSeconds;

    // How far behind live the window lets the viewer go.
    private double Reach => Window < LiveTimelineView.MinWindowSeconds ? 0 : Math.Max(0, Window - _follow.Delay);

    public Task StartAsync(PlayRequest request, CancellationToken cancellationToken)
    {
        try
        {
            // The path is the right to the stream: no header goes along, and no log line may have it.
            _route = _proxy.Open(_source.Master, MediaRouteScope.SecretDirectory,
                static (_, _) => Task.FromResult(new MediaCredentials([], DateTimeOffset.MaxValue)));
        }
        catch (Exception ex)
        {
            // Told a moment later: the channel is still in the middle of starting it.
            _logger.LogWarning("The live stream has no way to the player ({Failure})", ex.GetType().Name);
            _dispatcher.Post(() => Fail());
            return Task.CompletedTask;
        }
        _engine.SetSubtitleLook(Preferences.Subtitles);
        _engine.SetSubtitleBrightness(Preferences.SubtitleBrightness ?? SubtitleBrightness.Default);
        _engine.SetSubtitleDelay(0);
        // The title before may have played faster.
        _engine.SetSpeed(1);
        _engine.SetPaused(false);
        LoadLive();
        ReadPlaylist();
        return Task.CompletedTask;
    }

    /// <summary>The session as the server has it now: how far back it allows, and whether its source is being called again.</summary>
    public void Take(TvLiveSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        double before = Window;
        _session = session;
        SetFollow();
        ShowStatus();
        if (Window < before && _started && !_stopped && Place() is { } now)
        {
            // A rating limit set meanwhile: a picture further behind than it now allows is not left there to run out.
            bool isUnseen = !_following && Window < LiveTimelineView.MinWindowSeconds;
            if (now.At < now.Earliest || (isUnseen && now.At < now.Live))
            {
                bool wasPaused = _paused;
                GoTo(now.Live, now, isFollowing: !wasPaused);
            }
        }
        else if (Window < before && _goingTo > Reach)
        {
            // Nor is one on its way there. A pause stays one: the viewer did not ask for this.
            MovesWhileLoading(Reach, isViewers: false);
        }
        ShowTimeline();
    }

    public void Pause()
    {
        // Before the first frame there is nothing to pause: it would stop the load and leave the cover up for good.
        if (!_started || _paused || _failed)
        {
            return;
        }
        EndStall();
        _paused = true;
        _following = false;
        SetSpeed(1);
        _engine.SetPaused(true);
        ShowTimeline();
    }

    /// <summary>Plays on: where the picture was, or at live when the channel keeps nothing to go on from.</summary>
    public void Resume()
    {
        if (!_paused || _failed)
        {
            return;
        }
        _paused = false;
        _advancedAt = Now;
        _engine.SetPaused(false);
        if (Place() is not { } now)
        {
            ShowTimeline();
            return;
        }
        if (Window < LiveTimelineView.MinWindowSeconds)
        {
            bool isFar = now.Live - now.At > _follow.TooFar;
            if (now.At < now.Live - 0.5)
            {
                GoTo(now.Live, now, isFollowing: true);
            }
            _following = true;
            if (isFar)
            {
                Say(AppText.Get("web.tv.live.pausedNoWindow"));
            }
        }
        else if (now.At < now.Earliest)
        {
            GoTo(now.Earliest, now, isFollowing: false);
            Say(AppText.Get("web.tv.live.pausedPastWindow"));
        }
        else if (now.Live - now.At <= _follow.Tolerance)
        {
            _following = true;
        }
        ShowTimeline();
    }

    /// <summary>To live, and playing.</summary>
    public void GoLive()
    {
        if (_failed || (!_started && _goingTo is null))
        {
            return;
        }
        EndStall();
        PlayOn();
        if (MovesWhileLoading(0))
        {
            return;
        }
        _following = true;
        // Never back: a first viewer already plays closer to the end than "live".
        if (Place() is { } now && now.At < now.Live)
        {
            GoTo(now.Live, now, isFollowing: true);
        }
        ShowTimeline();
    }

    /// <summary>To <paramref name="behind"/> seconds before live: never before what the channel holds, and to live when that is where it ends.</summary>
    public void GoBehind(double behind)
    {
        if (MovesWhileLoading(behind) || !_started || _failed || !Timeline.IsSeekable || Place() is not { } now)
        {
            return;
        }
        // As far back as the bar goes is the earliest second there is, to the second.
        double target = behind >= now.Live - now.Earliest - 1 ? now.Earliest : now.Live - behind;
        if (behind <= LiveTimelineView.SnapToLiveSeconds || target >= now.Live)
        {
            GoLive();
            return;
        }
        GoTo(target, now, isFollowing: false);
        ShowTimeline();
    }

    public void SkipBack()
    {
        if (MovesWhileLoading(_goingTo + Preferences.SkipBackSeconds) || !_started || _failed || !Timeline.CanBack || Place() is not { } now)
        {
            return;
        }
        double from = _following ? Math.Min(now.Live, now.At) : now.At;
        if (from - now.Earliest >= 1)
        {
            GoTo(Math.Max(now.Earliest, from - Preferences.SkipBackSeconds), now, isFollowing: false);
            ShowTimeline();
        }
    }

    /// <summary>Nothing at live; a skip that would pass live lands on it.</summary>
    public void SkipForward()
    {
        if (MovesWhileLoading(_goingTo - Preferences.SkipForwardSeconds) || !_started || _failed || !Timeline.CanForward || Place() is not { } now)
        {
            return;
        }
        double target = Math.Max(now.Earliest, now.At) + Preferences.SkipForwardSeconds;
        if (target >= now.Live - LiveTimelineView.SnapToLiveSeconds)
        {
            GoLive();
            return;
        }
        GoTo(target, now, isFollowing: false);
        ShowTimeline();
    }

    // To live is to play, wherever the picture stood still.
    private void PlayOn()
    {
        if (_paused)
        {
            _paused = false;
            _advancedAt = Now;
            _engine.SetPaused(false);
        }
    }

    // Another move before the picture of the last one is there goes on from where that one was going.
    private bool MovesWhileLoading(double? behind, bool isViewers = true)
    {
        if (_started || _failed || _goingTo is null || behind is not { } asked)
        {
            return false;
        }
        double target = Math.Min(asked, Timeline.Available);
        if (target <= LiveTimelineView.SnapToLiveSeconds)
        {
            if (isViewers)
            {
                PlayOn();
            }
            LoadLive();
        }
        else
        {
            LoadBehindEnd(target + _follow.Delay, target);
        }
        ShowTimeline();
        return true;
    }

    public Task StopAsync()
    {
        if (!_stopped)
        {
            _stopped = true;
            _loads++;
            _sample.Clear();
            _closing.Cancel();
            _engine.StateChanged -= OnStateChanged;
            _engine.Ended -= OnEnded;
            // The speed holds across loads, and the next one may be a file.
            SetSpeed(1);
            _route?.Dispose();
            _route = null;
        }
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _closing.Dispose();
    }

    // At live, where the playlist says.
    private void LoadLive()
    {
        _edge.Reset();
        _goingTo = null;
        // A paused picture stays paused, and so does not follow live.
        _following = !_paused;
        Load(0);
    }

    private void Load(int segmentsFromEnd)
    {
        if (_route is not { } route)
        {
            return;
        }
        _loads++;
        _started = false;
        _position = 0;
        _loadedAt = _advancedAt = Now;
        _stalledSince = null;
        SetSpeed(1);
        ForgetTracks();
        _loadId = _engine.Load(new MediaSource(route.LocalUrl, [], SubtitleStream: 0) { LiveSegmentsFromEnd = segmentsFromEnd });
        ShowStatus();
        _sample.Set(Sample, Look);
    }

    // The same stream again from a place mpv no longer holds.
    private async void LoadBehindEnd(double behindEnd, double behindLive)
    {
        if (_route is not { } route)
        {
            return;
        }
        int load = ++_loads;
        _started = false;
        // What the engine still says is the load before.
        _loadId = 0;
        _goingTo = behindLive;
        _loadedAt = _advancedAt = Now;
        ShowStatus();
        var playlist = await _playlists.ReadAsync(route.LocalUrl, _closing.Token);
        // The viewer went somewhere else, or left, while it was read.
        if (load != _loads || _stopped)
        {
            return;
        }
        if (playlist is null)
        {
            LoadLive();
            ShowTimeline();
            return;
        }
        Take(playlist);
        var (segments, seconds) = playlist.FromEnd(behindEnd);
        Load(segments);
        _edge.Expect(seconds, Now);
    }

    private async void ReadPlaylist()
    {
        if (_route is { } route && await _playlists.ReadAsync(route.LocalUrl, _closing.Token) is { } playlist && !_stopped)
        {
            Take(playlist);
            ShowTimeline();
        }
    }

    private void Take(LivePlaylist playlist)
    {
        _playlist = playlist;
        SetFollow();
    }

    private void SetFollow()
    {
        double target = _playlist?.TargetSeconds ?? 2;
        double? holdBack = _playlist?.HoldBackSeconds;
        if (_session.LiveOffsetSeconds is { } offset && offset > (holdBack ?? 0))
        {
            holdBack = offset;
        }
        _follow = LiveFollow.For(target, holdBack);
        _edge.RunsOn = Math.Max(2 * target, holdBack ?? 0);
    }

    // To a second of the load that plays: within what mpv holds, or with another load.
    private void GoTo(double target, LivePlace now, bool isFollowing)
    {
        EndStall();
        _following = isFollowing;
        _movedAt = _advancedAt = Now;
        SetSpeed(1);
        if (_engine.Current is { } state && state.LoadId == _loadId && state.Buffered.Any(r => target >= r.StartSeconds && target <= r.EndSeconds - 0.5))
        {
            _position = target;
            _engine.Seek(TimeSpan.FromSeconds(target));
        }
        else if (isFollowing)
        {
            LoadLive();
        }
        else
        {
            LoadBehindEnd(now.End - target, now.Live - target);
        }
    }

    private LivePlace? Place()
    {
        if (!_started || _edge.End(Now) is not { } end)
        {
            return null;
        }
        // The server says since when the channel is kept by its own clock; without a word, what mpv holds.
        double? start = _session.WindowStart is { } since ? end - Math.Max(0, (_clock.Now - since).TotalSeconds)
            : _engine.Current.Buffered is [var first, ..] ? first.StartSeconds : null;
        return LivePlace.Of(end, start, _position, Window, _follow.Delay, _playlist?.TargetSeconds ?? 2);
    }

    private LiveTimelineView ReadTimeline()
    {
        var view = LiveTimelineView.Of(Place(), _following, Window, _follow.Delay);
        if (_goingTo is not { } going || _started)
        {
            return view;
        }
        // What the channel holds is not known until the picture is there: as before, as far as the window still allows.
        double available = Math.Min(Timeline.Available, Reach);
        double behind = Math.Min(going, view.Span);
        return view with
        {
            IsAtLive = false, Behind = behind, Available = available,
            CanBack = view.IsSeekable && available - behind >= 1, CanForward = view.IsSeekable,
        };
    }

    private void ShowTimeline()
    {
        var view = ReadTimeline().SteadiedBy(Timeline, isPlaying: !_paused);
        if (view != Timeline)
        {
            Timeline = view;
            TimelineChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void SetSpeed(double speed)
    {
        if (_speed != speed)
        {
            _speed = speed;
            _engine.SetSpeed(speed);
        }
    }

    private void Say(string text) => NoticeRaised?.Invoke(this, new PlaybackNotice(text, "") { ShowsFor = TimeSpan.FromSeconds(4) });

    private void ShowStatus()
    {
        // The picture that was there stays while the same stream is loaded again; before the first one, the cover is up.
        bool isBack = !_started && (_goingTo is not null || _hasPlayed);
        var phase = _started ? ServerPlaybackPhase.Playing : isBack ? ServerPlaybackPhase.Reconnecting : ServerPlaybackPhase.Preparing;
        if (Status.Phase != phase)
        {
            Status = new ServerPlaybackStatus(phase);
            StatusChanged?.Invoke(this, Status);
        }
    }

    private void Fail(bool isPicture = false)
    {
        if (_failed || _stopped)
        {
            return;
        }
        _failed = true;
        _sample.Clear();
        EndStall();
        _logger.LogInformation("The live stream {Failure}", isPicture ? "shows no picture on this PC" : "broke off");
        Failed?.Invoke(this, isPicture);
    }
}
