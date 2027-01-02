using Granary.Core.Api.Playback;
using Granary.Core.Playback;

namespace Granary.Tests.Fakes;

/// <summary>Records what the player asks of a server playback; the test sets its title, timeline and status.</summary>
internal sealed class FakeServerPlayback : IServerPlayback
{
    public event EventHandler<ServerPlaybackStatus>? StatusChanged;

    public event EventHandler<PlaybackNotice>? NoticeRaised;

    /// <summary>A notice the control lane brought.</summary>
    public void RaiseNotice(PlaybackNotice notice) => NoticeRaised?.Invoke(this, notice);

    public event EventHandler? TracksChanged;

    public event EventHandler? MarkersChanged;

    public ServerPlaybackStatus Status { get; private set; } = new(ServerPlaybackPhase.Preparing);

    public string Title { get; set; } = "";

    public string Subtitle { get; set; } = "";

    public PlaybackMediaInfo MediaInfo { get; set; } = PlaybackMediaInfo.None;

    public PlaybackLocalFile? LocalFile { get; set; }

    public double TimelineOffsetSeconds { get; set; }

    public double? DurationSeconds { get; set; }

    public PlaybackPreferences Preferences { get; set; } = PlaybackPreferences.Default;

    public PlayingEpisode? Episode { get; set; }

    /// <summary>Every auto-play switch the player passed on, in order.</summary>
    public List<bool> AutoPlaySwitches { get; } = [];

    public void SetAutoPlayNext(bool enabled)
    {
        AutoPlaySwitches.Add(enabled);
        Preferences = Preferences with { Markers = Preferences.Markers with { AutoPlayNext = enabled } };
    }

    public IReadOnlyList<WatchAudioTrack> AudioTracks { get; set; } = [];

    public int? AudioTrack { get; set; }

    /// <summary>Every audio pick the player passed on, in order.</summary>
    public List<int> AudioPicks { get; } = [];

    public PlayRequest? Started { get; private set; }

    public List<double> Seeks { get; } = [];

    public int Stops { get; private set; }

    /// <summary>What <see cref="StopAsync"/> returns: a pending task keeps the stop on its way.</summary>
    public Task StopResult { get; set; } = Task.CompletedTask;

    public bool Disposed { get; private set; }

    public Task StartAsync(PlayRequest request, CancellationToken cancellationToken)
    {
        Started = request;
        return Task.CompletedTask;
    }

    public void Seek(double sourceSeconds) => Seeks.Add(sourceSeconds);

    public string? SessionId { get; set; } = "sess-1";

    /// <summary>The attempt the Watch Companion asks in; null, as for a download, unless the test sets it.</summary>
    public string? AttemptId { get; set; }

    public event EventHandler<PlaybackPause>? PauseChanged;

    public event EventHandler<AcceptedReport>? ReportAccepted;

    public void RaisePause(int number, bool isPaused = true) => PauseChanged?.Invoke(this, new PlaybackPause(number, isPaused));

    /// <summary>The server took a sample: of the pause <paramref name="pause"/>, or of playing for 0.</summary>
    public void RaiseReport(double position, int pause = 0) =>
        ReportAccepted?.Invoke(this, new AcceptedReport(SessionId ?? "", position, pause > 0, pause));

    /// <summary>What <see cref="ReportNowAsync"/> answers; null is a report the server did not take.</summary>
    public Func<Task<AcceptedReport?>> ReportNow { get; set; } = () => Task.FromResult<AcceptedReport?>(null);

    public int ReportsAsked { get; private set; }

    public Task<AcceptedReport?> ReportNowAsync()
    {
        ReportsAsked++;
        return ReportNow();
    }

    public PlaybackReportSource? ReportSource { get; set; }

    /// <summary>Whether a seek stays in the stream; the test sets it.</summary>
    public bool ReachesInPlace { get; set; } = true;

    public bool CanReachInPlace(double sourceSeconds) => ReachesInPlace;

    public void SelectAudio(int ordinal) => AudioPicks.Add(ordinal);

    public IReadOnlyList<SubtitleInventoryItem> SubtitleTracks { get; set; } = [];

    public string? SubtitleTrack { get; set; }

    /// <summary>Every subtitle pick the player passed on, in order; null is off.</summary>
    public List<string?> SubtitlePicks { get; } = [];

    public void SelectSubtitle(string? trackId) => SubtitlePicks.Add(trackId);

    /// <summary>Every stored subtitle the player said was added, in order.</summary>
    public List<string> AddedSubtitles { get; } = [];

    public void ShowAddedSubtitle(string storedSubtitleId) => AddedSubtitles.Add(storedSubtitleId);

    /// <summary>Every marker save the player asked for, in order.</summary>
    public List<IReadOnlyDictionary<string, WatchMarker?>> MarkerSaves { get; } = [];

    /// <summary>What a marker save does: a pending task keeps it on its way, a faulted one refuses it.</summary>
    public Func<IReadOnlyDictionary<string, WatchMarker?>, Task> SaveMarkers { get; set; } = _ => Task.CompletedTask;

    public Task SaveMarkersAsync(IReadOnlyDictionary<string, WatchMarker?> changes, CancellationToken cancellationToken = default)
    {
        MarkerSaves.Add(changes);
        return SaveMarkers(changes);
    }

    public SubtitleSyncTracker? SubtitleSync { get; set; }

    public string? SubtitleSyncKey { get; set; }

    public event EventHandler<string>? SubtitleTimingChanged;

    public event EventHandler<string>? SubtitleCuesReloaded;

    /// <summary>As the playback does when a subtitle's timing changed: the cues of <paramref name="key"/> are read again.</summary>
    public void RaiseSubtitleTimingChanged(string key) => SubtitleTimingChanged?.Invoke(this, key);

    /// <summary>As the playback does once the subtitle that shows reads with its new timing.</summary>
    public void RaiseSubtitleCuesReloaded(string key) => SubtitleCuesReloaded?.Invoke(this, key);

    public int SubtitleDelayMs { get; set; }

    /// <summary>Every subtitle delay the player asked for, in order, before this fake keeps it within its limits.</summary>
    public List<int> SubtitleDelayRequests { get; } = [];

    public void SetSubtitleDelay(int milliseconds)
    {
        SubtitleDelayRequests.Add(milliseconds);
        SubtitleDelayMs = Math.Clamp(milliseconds, -10_000, 10_000);
    }

    /// <summary>Every speed the player asked for, in order.</summary>
    public List<double> SpeedRequests { get; } = [];

    /// <summary>Lists <paramref name="tracks"/> with <paramref name="selected"/> showing, as a newly taken plan does.</summary>
    public void RaiseSubtitles(IReadOnlyList<SubtitleInventoryItem> tracks, string? selected)
    {
        SubtitleTracks = tracks;
        SubtitleTrack = selected;
        TracksChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Plays <paramref name="tracks"/> with <paramref name="selected"/>, as a newly taken plan does.</summary>
    public void RaiseTracks(IReadOnlyList<WatchAudioTrack> tracks, int? selected)
    {
        AudioTracks = tracks;
        AudioTrack = selected;
        TracksChanged?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<PlaybackChapter> Chapters { get; set; } = [];

    public PlaybackStreamInfo? StreamInfo { get; set; }

    private PlaybackStreamInfo? _taken;

    /// <summary>
    /// Takes the server's new plan for <paramref name="stream"/>, as TracksChanged reports it; until its stream loads,
    /// <see cref="StreamInfo"/> stays the stream that plays.
    /// </summary>
    public void TakePlan(PlaybackStreamInfo stream)
    {
        _taken = stream;
        TracksChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The plan taken last loads its stream, which shows its first frame: the playback says Playing again.</summary>
    public void PlayStream()
    {
        StreamInfo = _taken;
        Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
    }

    public PlayerTrickplay? Trickplay { get; set; }

    public event EventHandler? TrickplayChanged;

    public void RaiseTrickplay(PlayerTrickplay? trickplay)
    {
        Trickplay = trickplay;
        TrickplayChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Plays a file with <paramref name="chapters"/>, as a newly taken plan does.</summary>
    public void RaiseChapters(IReadOnlyList<PlaybackChapter> chapters)
    {
        Chapters = chapters;
        TracksChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? ChaptersChanged;

    /// <summary>The server took pictures of the playing file's chapters.</summary>
    public void RaiseChapterPictures(IReadOnlyList<PlaybackChapter> chapters)
    {
        Chapters = chapters;
        ChaptersChanged?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<AvailableQuality> Qualities { get; set; } = [];

    public string QualityPreference { get; set; } = "auto";

    public string? ActiveQuality { get; set; }

    public bool IsBandwidthLimited { get; set; }

    /// <summary>Every quality the player asked for, in order.</summary>
    public List<string> QualityPicks { get; } = [];

    public void SelectQuality(string preference) => QualityPicks.Add(preference);

    public IReadOnlyList<WatchFileVersion> Versions { get; set; } = [];

    public string? PlayingFileId { get; set; }

    public string? RequestedFileId { get; set; }

    public string? PreferredSubtitleLanguage { get; set; }

    /// <summary>Every file the player switched to, in order.</summary>
    public List<string> VersionPicks { get; } = [];

    public void SelectVersion(string fileId) => VersionPicks.Add(fileId);

    public double Speed { get; set; } = 1;

    public void SetSpeed(double speed)
    {
        SpeedRequests.Add(speed);
        Speed = speed;
    }

    /// <summary>Every sleep timer duration the player saved as this device's, in order.</summary>
    public List<int> SleepTimerDefaults { get; } = [];

    public void SetSleepTimerDefault(int minutes)
    {
        SleepTimerDefaults.Add(minutes);
        Preferences = Preferences with { SleepTimerMinutes = minutes };
    }

    /// <summary>Takes a new plan's menu, as TracksChanged reports it.</summary>
    public void RaisePlan(IReadOnlyList<AvailableQuality> qualities, string preference, string? active)
    {
        Qualities = qualities;
        QualityPreference = preference;
        ActiveQuality = active;
        TracksChanged?.Invoke(this, EventArgs.Empty);
    }

    public PlanChange PlanChange { get; private set; }

    public event EventHandler? PlanChangeChanged;

    /// <summary>A plan change starts or ends, as a pick that replans and its new stream's first frame make it.</summary>
    public void RaisePlanChange(PlanChange change)
    {
        PlanChange = change;
        PlanChangeChanged?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<PlaybackMarker> Markers { get; set; } = [];

    /// <summary>Names <paramref name="markers"/> for the playing file, as a read that found more does.</summary>
    public void RaiseMarkers(IReadOnlyList<PlaybackMarker> markers)
    {
        Markers = markers;
        MarkersChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task StopAsync()
    {
        Stops++;
        Stopping?.Invoke();
        return StopResult;
    }

    /// <summary>Runs as the stop is asked for: the moment the real playback reads its final position.</summary>
    public Action? Stopping { get; set; }

    public void Raise(ServerPlaybackStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(this, status);
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}
