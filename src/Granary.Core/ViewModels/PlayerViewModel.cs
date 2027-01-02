using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Settings;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Player;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Granary.Core.ViewModels;

public enum PlayerPhase
{
    /// <summary>Asking the server for a plan and loading it; nothing to show yet.</summary>
    Preparing,

    Playing,

    /// <summary>Playback could not start or broke off; <see cref="PlayerViewModel.ErrorMessage"/> says why.</summary>
    Failed,

    /// <summary>The title played to its end.</summary>
    Ended,
}

/// <summary>
/// The player page: what plays, the transport state in the title's own time, and the commands of the
/// on-screen controls and keyboard. <see cref="StartAsync"/> starts a <see cref="PlayRequest"/>: a server
/// title through an <see cref="IServerPlayback"/>, or a local file or URL straight into the engine.
/// </summary>
public sealed partial class PlayerViewModel : ObservableObject, IDisposable
{
    private readonly IPlaybackEngine _engine;
    private readonly IUiDispatcher _dispatcher;
    private readonly INavigationService _navigation;
    private readonly Func<IServerPlayback> _serverPlaybacks;
    private readonly PlaybackStops _stops;
    private IDisposable? _playing;
    private readonly TimeProvider _time;
    private readonly long _created;
    private readonly IUpNextSource? _upNext;
    private readonly AutoPlayStreak _streak;
    private readonly ILogger _logger;
    private readonly global::Granary.Core.WatchParty.WatchPartySession? _watchParty;
    private readonly EpisodeSpoilerSettings? _spoilers;
    // This PC's own player choices, such as the Sleep button, the time left and the volume; without them, as in tests that
    // leave them out, the defaults hold (the button shows, the duration, mpv's volume) and nothing is kept.
    private readonly IPlaybackDevicePreferences? _devicePreferences;
    // The downloads on this PC, which play before the server's stream does; without them, as in tests that leave them out,
    // every server title streams.
    private readonly global::Granary.Core.Downloads.DownloadPlaybacks? _downloads;
    // A seek's target counts as the position for this long, until the engine reports it: quick skips add up.
    private const long SeekTargetMilliseconds = 3000;

    private PlayRequest? _request;
    private IServerPlayback? _playback;
    private PlaybackSnapshot _engineState = PlaybackSnapshot.Idle;
    private double? _seekTarget;
    private long _seekTargetAt;
    // Counts the starts: one that waited for a download's folder goes on only while it is still the latest.
    private int _starts;

    public PlayerViewModel(
        IPlaybackEngine engine,
        IUiDispatcher dispatcher,
        INavigationService navigation,
        Func<IServerPlayback> serverPlaybacks,
        PlaybackStops stops,
        TimeProvider? time = null,
        IUpNextSource? upNext = null,
        AutoPlayStreak? streak = null,
        IProfileSettings? settings = null,
        ILogger<PlayerViewModel>? logger = null,
        Auth.AccountPermissions? permissions = null,
        global::Granary.Core.WatchParty.WatchPartySession? watchParty = null,
        IConfirmation? confirmation = null,
        EpisodeSpoilerSettings? spoilers = null,
        IPlayerButtonsLayout? buttons = null,
        AudioDelay? audioDelay = null,
        IPlaybackDevicePreferences? devicePreferences = null,
        global::Granary.Core.Downloads.DownloadPlaybacks? downloads = null,
        LibraryPageApi? shuffles = null,
        ISessionManager? session = null,
        Func<LiveTv.ChannelWatchViewModel>? channels = null)
    {
        _engine = engine;
        _dispatcher = dispatcher;
        _navigation = navigation;
        _serverPlaybacks = serverPlaybacks;
        _stops = stops;
        _time = time ?? TimeProvider.System;
        _created = _time.GetTimestamp();
        _upNext = upNext;
        _streak = streak ?? new AutoPlayStreak();
        _settings = settings;
        _logger = logger ?? (ILogger)NullLogger.Instance;
        _permissions = permissions;
        _watchParty = watchParty;
        _spoilers = spoilers;
        _audioDelay = audioDelay;
        if (_audioDelay is not null)
        {
            _audioDelay.Changed += OnAudioDelayChanged;
        }
        Party = InitializeWatchParty(confirmation);
        Look.Edited += OnLookEdited;
        InitializeMarkerEdit();
        _buttons = buttons;
        FollowButtons();
        _devicePreferences = devicePreferences;
        _downloads = downloads;
        _shuffles = shuffles;
        _shuffleSession = session;
        _channels = channels;
        ShowsTimeLeft = devicePreferences?.TimeLeft == true;
        TakeKeptVolume();
        _engine.StateChanged += OnStateChanged;
        _engine.Ended += OnEnded;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreparing), nameof(IsPlaying), nameof(IsFailed), nameof(IsEnded))]
    public partial PlayerPhase Phase { get; private set; } = PlayerPhase.Preparing;

    public bool IsPreparing => Phase == PlayerPhase.Preparing;

    public bool IsPlaying => Phase == PlayerPhase.Playing;

    public bool IsFailed => Phase == PlayerPhase.Failed;

    public bool IsEnded => Phase == PlayerPhase.Ended;

    /// <summary>The viewer left the player (<see cref="Leave"/>): nothing plays here any more, until a new start.</summary>
    [ObservableProperty]
    public partial bool HasLeft { get; private set; }

    /// <summary>The server title the player was last started with; null before a start and for a file or URL played directly.</summary>
    public string? ContentId => _request?.ContentId;

    /// <summary>The movie, or the series of an episode.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    /// <summary>"S1 · E5 — Episode title" for an episode, the year for a movie; may be empty.</summary>
    [ObservableProperty]
    public partial string Subtitle { get; private set; } = "";

    /// <summary>What Windows' media controls show for the title: its lines as Silo's apps write them there, and its picture.</summary>
    [ObservableProperty]
    public partial PlaybackMediaInfo MediaInfo { get; private set; } = PlaybackMediaInfo.None;

    [ObservableProperty]
    public partial string ErrorMessage { get; private set; } = "";

    /// <summary>Whether <see cref="RetryCommand"/> can help after a failure.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    public partial bool CanRetry { get; private set; }

    [ObservableProperty]
    public partial bool IsPaused { get; private set; }

    /// <summary>Waiting for data or for the connection to come back; show a spinner over the picture.</summary>
    [ObservableProperty]
    public partial bool IsBuffering { get; private set; }

    /// <summary>What plays has no picture of its own (<see cref="PlaybackSnapshot.IsAudioOnly"/>), so the display may sleep.</summary>
    [ObservableProperty]
    public partial bool IsAudioOnly { get; private set; }

    /// <summary>Position in the title's own time (source time), in seconds.</summary>
    [ObservableProperty]
    public partial double PositionSeconds { get; private set; }

    /// <summary>The title's length in seconds; 0 while unknown.</summary>
    [ObservableProperty]
    public partial double DurationSeconds { get; private set; }

    /// <summary>Whether the seek bar and skip buttons work right now.</summary>
    [ObservableProperty]
    public partial bool CanSeek { get; private set; }

    /// <summary>Seconds the back skip (button, Left key) jumps; the profile's <c>player.video_skip_back_seconds</c>.</summary>
    [ObservableProperty]
    public partial double SkipBackSeconds { get; private set; } = PlaybackPreferences.Default.SkipBackSeconds;

    /// <summary>Seconds the forward skip (button, Right key) jumps; the profile's <c>player.video_skip_forward_seconds</c>.</summary>
    [ObservableProperty]
    public partial double SkipForwardSeconds { get; private set; } = PlaybackPreferences.Default.SkipForwardSeconds;

    /// <summary>The rows of the audio menu, the one that plays checked; empty without a server title.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAudioTracks), nameof(CanChooseAudio))]
    public partial IReadOnlyList<AudioTrackOption> AudioTracks { get; private set; } = [];

    /// <summary>"English 5.1", which the audio button says where it has the room; empty while no track plays.</summary>
    [ObservableProperty]
    public partial string AudioLabel { get; private set; } = "";

    /// <summary>The audio button shows once there is a track; as on the web player, it opens with two or more.</summary>
    public bool HasAudioTracks => AudioTracks.Count > 0;

    public bool CanChooseAudio => AudioTracks.Count > 1;

    /// <summary>The rows of the subtitle menu, Off first, the one that shows checked; empty until a server title has a plan.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubtitleLabel))]
    public partial IReadOnlyList<SubtitleTrackOption> SubtitleTracks { get; private set; } = [];

    /// <summary>"German" or "Off", which the subtitles button says where it has the room.</summary>
    public string SubtitleLabel => SubtitleTracks.FirstOrDefault(track => track.IsSelected)?.Title ?? AppText.Get("web.subtitles.menu.off");

    /// <summary>The subtitle delay in milliseconds, positive later.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubtitleDelayText), nameof(CanDelayEarlier), nameof(CanDelayLater), nameof(CanResetSubtitleDelay))]
    public partial int SubtitleDelayMs { get; private set; }

    /// <summary>"0 ms", "+300 ms", "−1200 ms" (web: formatDelay).</summary>
    public string SubtitleDelayText => AppText.Get("web.subtitles.menu.delayValue", ("delay", DelayNumber(SubtitleDelayMs)));

    // As on the web, the delay is for a subtitle that shows.
    public bool CanDelayEarlier => IsSubtitleOn && SubtitleDelayMs > -PlaybackPreferencesReader.MaxSubtitleDelayMs;

    public bool CanDelayLater => IsSubtitleOn && SubtitleDelayMs < PlaybackPreferencesReader.MaxSubtitleDelayMs;

    public bool CanResetSubtitleDelay => IsSubtitleOn && SubtitleDelayMs != 0;

    /// <summary>Moves subtitles by <paramref name="deltaMs"/>; the menu steps by 100 ms.</summary>
    public void ChangeSubtitleDelay(int deltaMs)
    {
        if (_playback is { } playback)
        {
            playback.SetSubtitleDelay(SubtitleDelayMs + deltaMs);
            SubtitleDelayMs = playback.SubtitleDelayMs;
        }
    }

    public void ResetSubtitleDelay() => ChangeSubtitleDelay(-SubtitleDelayMs);

    /// <summary>Starts <paramref name="request"/>; the page calls it once when it is shown, Retry again.</summary>
    public Task StartAsync(PlayRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        // A title the viewer started (or retried) is the viewer's doing: the pass-out gate opens again, and a sleep timer
        // that ran out while the one before loaded does not pause it.
        _streak.Reset();
        _sleepPausePending = false;
        return PlayAsync(request);
    }

    // A start of the player's own: the next episode after a countdown.
    private async Task PlayAsync(PlayRequest request)
    {
        EndWatchParty();
        EndChannel();
        _request = request;
        int start = ++_starts;
        // A start before this one that still waits for its playback is no longer the title.
        _awaitsPlayback = false;
        BeginTitle();
        if (request.IsChannel)
        {
            StartChannel(request);
            return;
        }
        if (request.DirectSource is { } direct)
        {
            _engine.SetAudioDelay(AudioDelayMs / 1000.0);
            StartDirect(direct);
            return;
        }
        if (request.Shuffle is not null && !AttachShuffle(request))
        {
            Fail(PlaybackUnavailableException.StartedForAnotherProfile, canRetry: false);
            return;
        }
        if (await CreatePlaybackAsync(request, start) is not { } playback)
        {
            return;
        }
        TakePlayback(playback);
        BeginWatchParty(request);
        // The room was over, or had moved on, before the player bound to it: the player left already.
        if (HasLeft)
        {
            return;
        }
        await playback.StartAsync(request, CancellationToken.None);
    }

    // The player as it is before a title plays: what the one before showed is gone.
    private void BeginTitle()
    {
        // A seek on its way belongs to the title before.
        _seekTarget = null;
        ErrorMessage = "";
        CanRetry = false;
        Phase = PlayerPhase.Preparing;
        // Nothing to seek in until the new stream plays, also before the engine first reports the new load.
        CanSeek = false;
        MediaInfo = PlaybackMediaInfo.None;
        // Back only now that the title before is cleared, so what follows the player (the taskbar, Windows' media
        // controls, the Discord status) does not show that one again for a moment.
        HasLeft = false;
        _stallLogged = false;
        LeavePlayback();
        ClearPlaybackPreview();
        ShowPlaybackInfo(PlaybackStats.None);
        ResetFill();
        ResetLook();
        ResetEndsAt();
        ShowSleepTimer();
        ShowAudioDelay();
        StartWithChosenVolume();
    }

    private void TakePlayback(IServerPlayback playback)
    {
        _playback = playback;
        // Only now: until the playback is the player's, what the engine still says belongs to the title before.
        _awaitsPlayback = false;
        _playing = _stops.Playing();
        ShowSubtitleMenu(playback);
        ReadMarkerPermission();
        playback.StatusChanged += OnPlaybackStatusChanged;
        playback.TracksChanged += OnTracksChanged;
        playback.MarkersChanged += OnMarkersChanged;
        playback.ChaptersChanged += OnChaptersChanged;
        playback.TrickplayChanged += OnTrickplayChanged;
        playback.NoticeRaised += OnNoticeRaised;
        playback.PlanChangeChanged += OnPlaybackPlanChanged;
        FollowSubtitleSync(playback);
        FollowInCompanion();
    }

    // A title whose download is on this PC plays from it (DownloadPlaybacks); every other one, and a download whose folder
    // cannot be read, streams. So does a shuffle's pick: a download is one file and does not know the pick's other parts.
    // Null when the viewer left or started another title while the folder was read.
    private async Task<IServerPlayback?> CreatePlaybackAsync(PlayRequest request, int start)
    {
        if (_downloads is null || request.PinnedFileId is not null || request.Shuffle is not null)
        {
            return _serverPlaybacks();
        }
        IServerPlayback? local = null;
        _awaitsPlayback = true;
        try
        {
            local = await _downloads.TryCreateAsync(request, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Only the kind: a file error's message holds the folder, with the Windows user's name.
            _logger.LogError("Looking for the title's download failed unexpectedly ({Failure}); it streams", ex.GetType().Name);
        }
        if (start != _starts)
        {
            // A newer start waits for its own playback, or has it.
            if (local is not null)
            {
                await local.DisposeAsync();
            }
            return null;
        }
        if (!HasLeft)
        {
            // Still awaited: the caller ends the wait as it takes the playback.
            return local ?? _serverPlaybacks();
        }
        _awaitsPlayback = false;
        if (local is not null)
        {
            await local.DisposeAsync();
        }
        return null;
    }

    // A server title's playback is being made (its download's folder is read) and not yet the player's: the engine may still
    // report the title before.
    private bool _awaitsPlayback;

    // A file or URL played directly, with no playback of its own: the engine's state alone says what it does. Not while a
    // server title's playback is still being made.
    private bool PlaysDirectly => _playback is null && !_awaitsPlayback && !IsChannel;

    /// <summary>The viewer's pick in the audio menu: it plays at once and is saved for the series.</summary>
    public void SelectAudio(int ordinal) => _playback?.SelectAudio(ordinal);

    /// <summary>
    /// Keeps subtitles clear of the controls: raised by <paramref name="fraction"/> of the picture's height while they
    /// show, back down (0) when they fade.
    /// </summary>
    public void LiftSubtitles(double fraction) => _engine.SetSubtitleLift(fraction);

    /// <summary>The viewer's pick in the subtitle menu, null for Off: it shows at once and is saved for the series.</summary>
    public void SelectSubtitle(string? trackId) => _playback?.SelectSubtitle(trackId);

    /// <summary>
    /// The viewer sought (<see cref="SeekTo"/>): the seek bar, a skip, a chapter, the media keys. A game controller's seek
    /// still being made gives way to it. Not raised for the player's own seeks, such as a marked part that skips itself.
    /// </summary>
    public event EventHandler? ViewerSought;

    /// <summary>The viewer moves to <paramref name="seconds"/> of the title (the seek bar, the skips), within its length.</summary>
    public void SeekTo(double seconds)
    {
        CancelStep();
        BeginViewerSeek();
        TellCompanion(seconds);
        Seek(seconds);
    }

    private void BeginViewerSeek()
    {
        ViewerSought?.Invoke(this, EventArgs.Empty);
        _streak.Reset();
        _nextUp.Sought();
        ShowNextUp();
    }

    // A seek of the player's own, as when a marked part skips itself. In a Watch Party it is asked of the room.
    private void Seek(double seconds)
    {
        if (RequestRoomSeek(Math.Max(0, seconds)))
        {
            return;
        }
        SeekLocally(seconds);
    }

    // Moves the player itself: the viewer's seek, or the room's.
    private void SeekLocally(double seconds)
    {
        if (Channel is { IsLive: true })
        {
            // A live channel has no time of its own to go to; its timeline counts back from live.
            return;
        }
        // Nobody watches further than where a scheduled channel is.
        double target = Math.Max(0, Math.Min(seconds, SeekLimitSeconds));
        if (DurationSeconds > 0)
        {
            target = Math.Min(target, DurationSeconds);
        }
        _seekTarget = target;
        _seekTargetAt = _time.GetTimestamp();
        if (_playback is { } playback)
        {
            playback.Seek(target);
        }
        else
        {
            _engine.Seek(TimeSpan.FromSeconds(target));
        }
        RoundEndsAtAgain();
    }

    /// <summary>
    /// Ends playback without navigating: the server session gets its final position and the engine stops. The page
    /// calls it when it is left by any way (Back, Alt+Left, the mouse's back button, a shortcut); safe to repeat.
    /// </summary>
    public void Leave()
    {
        // A volume changed just before is kept, though it had no time to settle.
        SaveVolumeNow();
        if (HasLeft)
        {
            return;
        }
        HasLeft = true;
        EndWatchParty();
        EndChannel();
        LeavePlayback();
        _engine.Stop();
        // As Apple's player ends its timer with the player.
        StopSleepTimer();
    }

    // Only what plays pauses: a pause set while preparing or after a failure would hold the next load at its start.
    [RelayCommand]
    private void TogglePause()
    {
        if (Channel?.TogglePause() == true)
        {
            return;
        }
        if (IsPlaying)
        {
            _streak.Reset();
            if (RequestRoomPlayPause())
            {
                return;
            }
            if (_engine.Current.IsPaused)
            {
                _engine.SetPaused(false);
            }
            else
            {
                Pause();
            }
        }
    }

    /// <summary>
    /// A trailer opens over the page while this plays in the bar (<see cref="Detail.TrailerOverlayViewModel"/>): it pauses,
    /// so the two do not play over each other. A Watch Party's playback is the room's and goes on. True when it paused.
    /// </summary>
    public bool PauseForTrailer() => PauseForOverlay();

    // A trailer or a report can pause this viewer's title, never the room's.
    private bool PauseForOverlay()
    {
        if (IsWatchParty || !IsPlaying || _engine.Current.IsPaused)
        {
            return false;
        }
        Pause();
        return true;
    }

    private void Pause()
    {
        if (Channel?.Pause() == true)
        {
            return;
        }
        // Before the engine pauses: while it still plays, its time can be held against the player's.
        CheckFollowsEngine();
        _engine.SetPaused(true);
    }

    [RelayCommand]
    private void SkipBack()
    {
        if (Channel?.Skip(isForward: false) != true)
        {
            SeekTo((StepPreviewSeconds ?? SkipOrigin) - SkipBackSeconds);
        }
    }

    [RelayCommand]
    private void SkipForward()
    {
        if (Channel?.Skip(isForward: true) != true)
        {
            SeekTo((StepPreviewSeconds ?? SkipOrigin) + SkipForwardSeconds);
        }
    }

    // Where a skip goes from: a seek on its way, else the position.
    private double SkipOrigin => _party?.PendingSeekSeconds ?? PendingSeek ?? PositionSeconds;

    // The target of a seek of the player's own while it is on its way: until the engine reports it, for a few seconds.
    private double? PendingSeek =>
        _seekTarget is { } target && _time.GetElapsedTime(_seekTargetAt).TotalMilliseconds < SeekTargetMilliseconds ? target : null;

    [RelayCommand(CanExecute = nameof(CanRetry))]
    private Task RetryAsync()
    {
        if (_request is not { } request)
        {
            return Task.CompletedTask;
        }
        if (_playback is global::Granary.Core.Downloads.LocalPlayback { RetryPosition: { } position } && request.ContentId is { } id)
        {
            request = PlayRequest.At(id, position, request.Choice).BoundAs(request);
        }
        return StartAsync(request);
    }

    /// <summary>Stops playback and leaves the player (Exit, Esc outside full screen, the end of a movie), full or minimized.</summary>
    [RelayCommand]
    private void Close()
    {
        Leave();
        _navigation.LeavePlayer();
    }

    // Ends the server playback, if any. Its stop reads the final position before the engine stops; closing the app
    // waits for it (PlaybackStops), leaving the page does not.
    private void LeavePlayback()
    {
        CancelStep();
        ResetNextUp();
        // A file played directly too: what it held is not the next title's.
        ResetBuffered();
        if (_playback is not { } playback)
        {
            return;
        }
        _playback = null;
        _companion?.Stop();
        playback.StatusChanged -= OnPlaybackStatusChanged;
        playback.TracksChanged -= OnTracksChanged;
        playback.MarkersChanged -= OnMarkersChanged;
        playback.ChaptersChanged -= OnChaptersChanged;
        playback.TrickplayChanged -= OnTrickplayChanged;
        playback.NoticeRaised -= OnNoticeRaised;
        playback.PlanChangeChanged -= OnPlaybackPlanChanged;
        ForgetSubtitleSync(playback);
        PlanChange = PlanChange.None;
        StreamMethod = StreamMethod.None;
        ResetNotice();
        AudioTracks = [];
        AudioLabel = "";
        HasSubtitleMenu = false;
        ResetSubtitles();
        ResetMarkerEdit();
        ResetMarkers();
        ResetChapters();
        var playing = _playing;
        _playing = null;
        _stops.Track(EndAsync(playback, playing));

        // It counts as playing until its stop ended: the server's echo of its progress is this app's own.
        static async Task EndAsync(IServerPlayback playback, IDisposable? playing)
        {
            try
            {
                await playback.StopAsync();
            }
            finally
            {
                try
                {
                    await playback.DisposeAsync();
                }
                finally
                {
                    playing?.Dispose();
                }
            }
        }
    }

    private void StartDirect(string text)
    {
        text = text.Trim().Trim('"');
        // Opening a network path would make Windows sign in to that host with the user's account.
        if (text.StartsWith(@"\\", StringComparison.Ordinal) || text.StartsWith("//", StringComparison.Ordinal))
        {
            Fail(AppText.Get("granary.player.error.networkPath"), canRetry: false);
            return;
        }
        var source = Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? new MediaSource(uri, [])
            : MediaSource.Local(text);
        Title = Path.GetFileName(source.Url.IsFile ? source.Url.LocalPath : source.Url.AbsolutePath);
        Subtitle = "";
        MediaInfo = new PlaybackMediaInfo(Title, "", null);
        _engine.Load(source);
        // mpv keeps a pause across files: a file opened plays.
        _engine.SetPaused(false);
    }

    private void Fail(string message, bool canRetry)
    {
        ErrorMessage = message;
        CanRetry = canRetry;
        Phase = PlayerPhase.Failed;
        _nextUp.Interrupt();
        ShowNextUp();
    }

    private void OnPlaybackStatusChanged(object? sender, ServerPlaybackStatus status)
    {
        if (sender != _playback || _playback is not { } playback)
        {
            return;
        }
        Title = playback.Title;
        Subtitle = playback.Subtitle;
        MediaInfo = playback.MediaInfo;
        NameChannel();
        SubtitleDelayMs = playback.SubtitleDelayMs;
        SkipBackSeconds = playback.Preferences.SkipBackSeconds;
        SkipForwardSeconds = playback.Preferences.SkipForwardSeconds;
        ShowSettings();
        ShowSleepTimer();
        if (IsPlaybackInfoShown)
        {
            ShowPlaybackInfo(_engine.ReadStats());
        }
        switch (status.Phase)
        {
            case ServerPlaybackPhase.Preparing:
                Phase = PlayerPhase.Preparing;
                break;
            case ServerPlaybackPhase.Playing or ServerPlaybackPhase.Reconnecting:
                Phase = PlayerPhase.Playing;
                if (!IsChannel)
                {
                    BeginNextUp(playback);
                }
                PauseIfSleptWhileLoading();
                break;
            case ServerPlaybackPhase.Failed or ServerPlaybackPhase.Ended when IsChannel:
                // The channel has been told, and says what follows; until then the last picture stays.
                if (status.Phase == ServerPlaybackPhase.Ended && _sleepAtEnd)
                {
                    // No countdown to hold back here: the next program pauses as it starts.
                    EndSleepAtEnd();
                    _sleepPausePending = true;
                }
                break;
            case ServerPlaybackPhase.Failed:
                if (_shuffle is not null)
                {
                    ResetNextUp();
                }
                Fail(status.Message, status.CanRetry);
                break;
            case ServerPlaybackPhase.Ended:
                if (PlayNextShufflePart(playback))
                {
                    return;
                }
                Phase = PlayerPhase.Ended;
                EndSleepAtEnd();
                EndNextUp();
                break;
        }
        ShowEngineState();
        OnPropertyChanged(nameof(ReportSource));
    }

    private void OnTracksChanged(object? sender, EventArgs e)
    {
        if (sender == _playback && _playback is { } playback)
        {
            AudioTracks = AudioTrackOption.For(playback.AudioTracks, playback.AudioTrack);
            AudioLabel = AudioTrackOption.ButtonLabel(playback.AudioTracks, playback.AudioTrack);
            TakeSubtitles(playback);
            ShowMarkerEdit();
            TakeMarkers(playback);
            TakeChapters(playback);
            ShowSettings();
        }
    }

    private void OnStateChanged(object? sender, PlaybackSnapshot state) => _dispatcher.Post(() =>
    {
        // The engine raises from mpv's event thread, a timer's (its cache reads) and the caller's of a load: a snapshot
        // can arrive after a newer one, and would take the player back to a state it has left (a stopped file loaded
        // again, the position back). The marker prompts and a Watch Party's view of the player read this one too.
        if (state.Sequence < _engineState.Sequence)
        {
            return;
        }
        if (state.LoadId != _engineState.LoadId)
        {
            CancelStep();
        }
        _engineState = state;
        ShowEngineState();
        if (IsAppearanceOpen)
        {
            ShowPlayingRange();
        }
        // A direct source plays as soon as the engine does; a server playback says so itself.
        if (PlaysDirectly && state.HasStarted && Phase == PlayerPhase.Preparing)
        {
            Phase = PlayerPhase.Playing;
            PauseIfSleptWhileLoading();
        }
    });

    // Server titles are shown in their own time: the stream may start later than the title (8.6).
    private void ShowEngineState()
    {
        var state = _engineState;
        double offset = _playback?.TimelineOffsetSeconds ?? 0;
        IsPaused = state.IsPaused;
        IsBuffering = state.IsBuffering || _playback?.Status.Phase == ServerPlaybackPhase.Reconnecting;
        IsAudioOnly = state.IsAudioOnly;
        PictureAspect = state.PictureAspect;
        PositionSeconds = state.Position.TotalSeconds + offset;
        if (_seekTarget is { } target && Math.Abs(PositionSeconds - target) < 1.5)
        {
            _seekTarget = null;
        }
        bool isLive = Channel is { IsLive: true };
        DurationSeconds = isLive ? 0 : _playback?.DurationSeconds ?? (state.Duration is { } duration ? duration.TotalSeconds + offset : 0);
        ShowEngineVolume(state);
        CanSeek = !isLive && state.IsLoaded && state.HasStarted && (PlaysDirectly || _playback?.Status.Phase == ServerPlaybackPhase.Playing);
        FollowBuffered(state, offset);
        FollowMarkers(state);
        ShowMarkerEdit();
        FollowChapters();
        FollowNextUp();
        // During a plan change the spinner waits for the picture to stop.
        FollowWait();
        ShowEndsAt();
        _companion?.FollowPlayer();
        if (state.HasStarted)
        {
            Channel?.PictureMoved(PositionSeconds, DurationSeconds, isPlaying: !state.IsPaused && !IsBuffering);
        }
    }

    private void OnEnded(object? sender, PlaybackEnded ended) => _dispatcher.Post(() =>
    {
        // A server playback decides itself what an end means (a rejected token is reloaded, not shown).
        if (!PlaysDirectly)
        {
            return;
        }
        switch (ended.Reason)
        {
            case PlaybackEndReason.EndOfFile:
                Phase = PlayerPhase.Ended;
                EndSleepAtEnd();
                break;
            case PlaybackEndReason.AuthenticationFailed:
                Fail(AppText.Get("granary.player.error.credentialsRejected"), canRetry: true);
                break;
            case PlaybackEndReason.Error:
                // The player's own reason, in English as it gives it.
                Fail(AppText.Get("web.player.error.playbackError", ("message", ended.Detail)), canRetry: true);
                break;
        }
    });

    public void Dispose()
    {
        Leave();
        ResetNextUp();
        StopSleepTicks();
        StopFollowingButtons();
        StopPlaybackInfo();
        _syncFeedback?.Dispose();
        _engine.StateChanged -= OnStateChanged;
        _engine.Ended -= OnEnded;
        if (_audioDelay is not null)
        {
            _audioDelay.Changed -= OnAudioDelayChanged;
        }
        StopPlanChangeTimers();
        StopEndsAt();
    }
}
