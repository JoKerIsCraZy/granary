using System.Globalization;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Downloads;
using Granary.Core.Api.Playback;
using Granary.Core.Api.Settings;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Downloads;

/// <summary>
/// One playback of a download from this PC (docs/architecture.md, "Playing a download"): the media file goes straight into the
/// engine, and the title, tracks, chapters and marked parts come from the manifest kept beside it. As in Silo's apps
/// (Android's <c>PlayerViewModel.tryLocalPlayback</c>, Apple's <c>OfflinePlaybackContext</c>), it opens no playback session
/// on the server, online or not. While the server answers, it adds what only the server knows: the profile's settings, its
/// subtitle preference, where the profile left the title on another device, and the chapter pictures and seek-bar previews
/// of the file the download was made from. Without the server, the settings are the
/// ones last read on this PC (<see cref="KeptPlaybackSettings"/>) and the subtitle preference the one the title last had
/// (<see cref="DownloadRecord.SubtitlePreference"/>).
/// </summary>
/// <remarks>
/// Used on the UI thread, as a <see cref="ServerPlayback"/> is: engine events are posted there. After the stop it leaves the
/// engine alone, which may already play the next title.
/// </remarks>
public sealed partial class LocalPlayback : IServerPlayback
{
    /// <summary>How long the start waits for the server's settings and the title's state; without them, what this PC kept of them.</summary>
    public static readonly TimeSpan PreferencesBudget = TimeSpan.FromSeconds(3);

    /// <summary>How long the stop waits for the server to take the last position; a slower send goes on by itself.</summary>
    public static readonly TimeSpan StopSendBudget = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long the stop waits for the last position to be written on this PC (the download's record, the queue's file); a drive
    /// or share that does not answer gets it once it does.
    /// </summary>
    public static readonly TimeSpan StopWriteBudget = TimeSpan.FromSeconds(3);

    /// <summary>What the player says, beside Retry, when the file on this PC will not play.</summary>
    public static string CannotPlay => AppText.Get("granary.downloads.cannotPlay");

    // An end this close to the title's length is its end; an earlier one is a file that breaks off.
    private const double EndTolerance = 30;

    private readonly StoredDownload _download;
    private readonly OfflineManifest _manifest;

    // The names of the files in the download's folder as the play began: a subtitle file that never arrived is not offered.
    private readonly IReadOnlySet<string> _files;
    private readonly IPlaybackEngine _engine;
    private readonly IUiDispatcher _dispatcher;
    private readonly ISessionManager _session;
    private readonly PlaybackPreferencesReader _preferenceReader;
    private readonly WatchApi _watch;
    private readonly SettingsApi _settings;
    private readonly IPlaybackDevicePreferences _device;
    private readonly TimeProvider _time;
    private readonly ILogger<LocalPlayback> _logger;

    // The server as the title started, for what the viewer changes while it plays; null when none was signed in.
    private Uri? _server;

    // The engine load that is this playback's; 0 before it and once it ended.
    private long _loadId;
    private long _engineSequence;
    private bool _started;
    private bool _stopping;
    private double _position;
    private bool _paused;
    private double? _pendingSeek;
    private readonly IDisposable? _playingMark;

    public LocalPlayback(
        LocalMedia media,
        IPlaybackEngine engine,
        IUiDispatcher dispatcher,
        ISessionManager session,
        PlaybackPreferencesReader preferences,
        WatchApi watch,
        SettingsApi settings,
        IPlaybackDevicePreferences device,
        TimeProvider time,
        ILogger<LocalPlayback> logger,
        AudioDelay? audioDelay = null,
        DownloadStore? store = null,
        OfflineProgressQueue? progress = null,
        OfflineProgressSync? sync = null,
        PlayingDownloads? playing = null)
    {
        ArgumentNullException.ThrowIfNull(media);
        if (media.Download.MediaPath is null)
        {
            throw new ArgumentException("A download plays once its media file is whole.", nameof(media));
        }
        _download = media.Download;
        _manifest = media.Manifest;
        _files = media.Files;
        _keptPreviews = media.Previews;
        _engine = engine;
        _dispatcher = dispatcher;
        _session = session;
        _preferenceReader = preferences;
        _watch = watch;
        _settings = settings;
        _device = device;
        _time = time;
        _logger = logger;
        _audioDelay = audioDelay;
        _store = store;
        _clearsSeen = store?.ClearGeneration ?? 0;
        _progress = progress;
        _sync = sync;
        (Title, Subtitle) = Titles();
        MediaInfo = Info();
        _engine.StateChanged += OnEngineStateChanged;
        _engine.Ended += OnEngineEnded;
        // From now until it is let go, whatever deletes downloads by itself leaves this one alone.
        _playingMark = playing?.Enter(_download.Record.Scope, _download.Record.DownloadId);
    }

    public event EventHandler<ServerPlaybackStatus>? StatusChanged;

#pragma warning disable CS0067 // No server session: nobody sends this player a message or replaces its stream.
    public event EventHandler<PlaybackNotice>? NoticeRaised;

    public event EventHandler? MarkersChanged;

    public event EventHandler? ChaptersChanged;

    public event EventHandler? PlanChangeChanged;

    public event EventHandler<string>? SubtitleTimingChanged;

    public event EventHandler<string>? SubtitleCuesReloaded;
#pragma warning restore CS0067

    public ServerPlaybackStatus Status { get; private set; } = new(ServerPlaybackPhase.Preparing);

    // Before the first frame Retry repeats the original request. After it, the last position is known
    // even while the disk and the server still hold an older one.
    internal double? RetryPosition => _played && double.IsFinite(_position) && _position >= 0 ? _position : null;

    public string Title { get; }

    public string Subtitle { get; }

    public PlaybackMediaInfo MediaInfo { get; }

    /// <summary>The file is the title: its time is the title's own.</summary>
    public double TimelineOffsetSeconds => 0;

    public double? DurationSeconds => _manifest.DurationSeconds is > 0 and var seconds && double.IsFinite(seconds) ? seconds : null;

    public PlayingEpisode? Episode => IsEpisode && SeriesId is { Length: > 0 } series && SeasonNumber is { } season && EpisodeNumber is { } episode
        ? new PlayingEpisode(_download.Record.MediaItemId, series, _manifest.SeriesTitle ?? _download.Record.SeriesTitle ?? "", season, episode)
        : null;

    /// <summary>None: nothing of a local play is the server's.</summary>
    public string? SessionId => null;

    public PlaybackStreamInfo? StreamInfo => null;

    /// <summary>What the manifest says of the file, with the audio track that plays now.</summary>
    public PlaybackLocalFile? LocalFile
    {
        get
        {
            var audio = AudioTrack is { } ordinal && ordinal >= 0 && ordinal < _manifest.AudioTracks.Count ? _manifest.AudioTracks[ordinal] : null;
            return new PlaybackLocalFile(_manifest.Container, _manifest.FileSize > 0 ? _manifest.FileSize : _download.Record.ExpectedBytes,
                _manifest.CodecVideo, _manifest.Hdr, audio?.Codec ?? _manifest.CodecAudio, audio?.Channels ?? 0);
        }
    }

    public PlanChange PlanChange => PlanChange.None;

    // What the title is, from the manifest and, where an older one leaves it out, the download's own record.
    private bool IsEpisode => _manifest.Type == WatchItemTypes.Episode || (_manifest.Type is null && _download.Record.SeriesId is not null);

    private string? SeriesId => _download.Record.SeriesId ?? _manifest.SeriesId;

    private int? SeasonNumber => _manifest.SeasonNumber ?? _download.Record.SeasonNumber;

    private int? EpisodeNumber => _manifest.EpisodeNumber ?? _download.Record.EpisodeNumber;

    private string OwnTitle => _manifest.Title is { Length: > 0 } title ? title : _download.Record.Title;

    // The server, account and profile the download belongs to are the active ones.
    private bool IsOwnScope => DownloadScope.Of(_session) == _download.Record.Scope;

    public async Task StartAsync(PlayRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        SetStatus(new ServerPlaybackStatus(ServerPlaybackPhase.Preparing));
        try
        {
            await PrepareAndLoadAsync(request);
        }
        catch (PlaybackUnavailableException ex)
        {
            SetStatus(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, ex.Message, ex.CanRetry));
        }
        catch (Exception ex)
        {
            // Only the kind: a file error's message holds the folder, with the Windows user's name.
            _logger.LogError("Playing download {DownloadId} failed unexpectedly ({Failure})", _download.Record.DownloadId, DownloadLog.Failure(ex));
            Fail();
        }
    }

    private async Task PrepareAndLoadAsync(PlayRequest request)
    {
        // Before the settings are read: a save of the audio delay done while they are is newer than what they say.
        long audioDelayRead = _audioDelay?.StartRead() ?? 0;
        // Only while the download's own server, account and profile are the active ones: another profile's settings are not this
        // download's, and account and profile ids are each server's, so another server's may carry the same.
        _server = IsOwnScope && _session.ActiveServer is { } active ? active.BaseUri : null;
        PlaybackStarter.RequireSignIn(request, _session.ActiveServer?.Id, _session.ProfileId);
        var explicitStart = PlaybackStarter.ExplicitStart(request, DurationSeconds ?? 0);
        var (preferences, detail, serverPosition) = await ReadFromServerAsync(resuming: explicitStart is null);
        if (_stopping)
        {
            return;
        }
        PlaybackStarter.RequireSignIn(request, _session.ActiveServer?.Id, _session.ProfileId);
        if (!IsOwnScope)
        {
            // Another profile became the active one while they were read: they answered as that one (the title's state did not,
            // it is bound to the download's profile).
            _logger.LogInformation("Another profile became the active one as download {DownloadId} started; it plays with the default settings",
                _download.Record.DownloadId);
            preferences = PlaybackPreferences.Default;
        }
        KeepSubtitlePreference(detail);
        Preferences = preferences;
        _engine.SetSubtitleLook(preferences.Subtitles);
        _engine.SetSubtitleBrightness(preferences.SubtitleBrightness ?? SubtitleBrightness.Default);
        _subtitleDelayMs = preferences.SubtitleDelayMs;
        _engine.SetSubtitleDelay(_subtitleDelayMs / 1000.0);
        _speed = preferences.Speed;
        _engine.SetSpeed(_speed);
        StartAudioDelay(preferences, audioDelayRead);
        TakeStartTracks(request, detail);
        SetStatus(Status);
        TracksChanged?.Invoke(this, EventArgs.Empty);
        ReadTrickplay();
        double start = explicitStart ?? ResumeSeconds(request, serverPosition);
        _position = start;
        _logger.LogInformation("Playing download {DownloadId} from this PC at {Start:F1} s (audio track {Audio})", _download.Record.DownloadId, start,
            AudioTrack?.ToString(CultureInfo.InvariantCulture) ?? "as the file has it");
        // Subtitles are this playback's to choose; left to itself, mpv would show one the file marks as default.
        _loadId = _engine.Load(MediaSource.Local(_download.MediaPath!, TimeSpan.FromSeconds(start)) with
        {
            AudioStream = AudioTrack is { } audio ? audio + 1 : null,
            SubtitleStream = 0,
        });
        // The title plays, however the one before was left: mpv keeps a pause across files.
        _engine.SetPaused(false);
    }

    // The profile's settings and the title as the server has it, each within the budget, or neither: a download plays without,
    // with the settings this PC last read for the profile.
    private async Task<(PlaybackPreferences Preferences, WatchDetail? Detail, double? ServerPosition)> ReadFromServerAsync(bool resuming)
    {
        if (_server is not { } server)
        {
            return (PlaybackPreferences.Default, null, null);
        }
        using var budget = new CancellationTokenSource(PreferencesBudget, _time);
        var preferences = ReadPreferencesAsync(server, budget.Token);
        bool pending = resuming && HasUnsentProgress;
        var detail = await ReadDetailAsync(server, budget.Token);
        var settings = await preferences;
        // Android's tryLocalPlayback: an answer prepared before a send can arrive after it. Read once more
        // within the original budget. If that fails, keep the track choices but resume from this PC.
        bool pendingAfter = resuming && HasUnsentProgress;
        if (pending && detail is not null && !pendingAfter)
        {
            if (_stopping || !IsOwnScope || budget.IsCancellationRequested || await ReadDetailAsync(server, budget.Token) is not { } fresh)
            {
                return (settings, detail, null);
            }
            detail = fresh;
            pendingAfter = HasUnsentProgress;
        }
        double? position = !resuming || detail is null || pendingAfter ? null : detail.UserData?.PositionSeconds ?? 0;
        return (settings, detail, position);
    }

    private async Task<PlaybackPreferences> ReadPreferencesAsync(Uri server, CancellationToken cancellationToken)
    {
        try
        {
            return await _preferenceReader.ReadOrKeptAsync(server, cancellationToken);
        }
        catch (Exception ex) when (ex is OperationCanceledException || ApiFailureText.IsRequestFailure(ex))
        {
            // Nothing was ever kept for this profile either.
            _logger.LogInformation("The playback settings did not come in time ({Failure}); the download plays with the defaults", ApiFailureText.Describe(ex));
            return PlaybackPreferences.Default;
        }
    }

    // As the download's account and profile only, as its settings are saved: the resume point and the subtitle preference that
    // come back go into this download, so another profile's, or another account's whose profile has the same id, never do.
    private async Task<WatchDetail?> ReadDetailAsync(Uri server, CancellationToken cancellationToken)
    {
        var owner = _download.Record.Scope;
        try
        {
            return await _watch.GetWatchAsAccountProfileAsync(server, owner.AccountId, owner.ProfileId, _download.Record.MediaItemId, cancellationToken);
        }
        catch (ProfileChangedException)
        {
            _logger.LogInformation("The title's state was not read: the server acts for another profile now; the download plays with what this PC knows");
            return null;
        }
        catch (Exception ex) when (ex is OperationCanceledException or ArgumentException || ApiFailureText.IsRequestFailure(ex))
        {
            _logger.LogInformation("The title's state on the server did not come ({Failure}); the download plays with what this PC knows",
                ApiFailureText.Describe(ex));
            return null;
        }
    }

    /// <summary>
    /// Where the profile left the title, rewound by this PC's Rewind on resume
    /// (<see cref="ResumeRewind"/>) unless the request suppresses it, as a stream starts. The point is the server's while it
    /// answers; this PC's own when it does not, or when this PC recorded one the server has not answered for yet
    /// (<see cref="HasUnsentProgress"/>): that one is the newer. One at the title's very end starts over (the Apple app's
    /// <c>resolvedResumePosition</c>).
    /// </summary>
    private double ResumeSeconds(PlayRequest request, double? serverPosition)
    {
        var record = _download.Record;
        double position = serverPosition ?? (_store?.Find(record.Scope, record.DownloadId)?.Record.ResumeMs ?? record.ResumeMs ?? 0) / 1000.0;
        if (position <= 0 || !double.IsFinite(position) || (DurationSeconds is { } duration && position >= duration - EndMargin))
        {
            return 0;
        }
        return request.SuppressesResumeRewind ? position : ResumeRewind.Apply(position, _device.ResumeRewindSeconds);
    }

    // A resume point within this of the end is the end.
    private const double EndMargin = 5;

    public bool CanReachInPlace(double sourceSeconds) => _started && !_stopping;

    public void Seek(double sourceSeconds)
    {
        if (_stopping || Status.Phase != ServerPlaybackPhase.Playing)
        {
            if (!_stopping && Status.Phase == ServerPlaybackPhase.Preparing)
            {
                // The file has not started: the seek waits for it.
                _pendingSeek = sourceSeconds;
            }
            return;
        }
        // The target is where the viewer is from now on, also before the engine gets there.
        _position = Math.Max(0, sourceSeconds);
        _engine.Seek(TimeSpan.FromSeconds(_position));
    }

    public Task StopAsync()
    {
        if (_stopping)
        {
            return Task.CompletedTask;
        }
        // Read now: the engine stops right after this call, and its idle state would read as position 0.
        RecordProgress(isFinal: true);
        _stopping = true;
        StopProgress();
        StopAudioDelay();
        StopTrickplay();
        SaveSettingsNow();
        return EndStopAsync();
    }

    // Closing the app waits for the stop: the last position is in the queue's file and the download's record by then, unless
    // the drive did not answer within StopWriteBudget. While the server answers, it has the position by then too, as after a
    // stream's stop: the pages that reload when a playback stops (ViewerStateChanges) read where the viewer left off, not where
    // they were before. Without the server the send fails at once and the position waits; a send slower than the budget goes
    // on by itself, and tells the pages when it is through (OfflineProgressSync). The settings' saves go beside it, within
    // StopSendBudget too, and never hold the position's send back.
    private async Task EndStopAsync()
    {
        var saves = WaitForSavesAsync();
        await WaitForWritesAsync().ConfigureAwait(false);
        if (_sync is { } sync && _played)
        {
            using var budget = new CancellationTokenSource(StopSendBudget, _time);
            try
            {
                await sync.FlushAsync(readBack: true, budget.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("The last position of download {DownloadId} was not sent within {Seconds} s; the send goes on by itself",
                    _download.Record.DownloadId, StopSendBudget.TotalSeconds);
            }
        }
        await saves.ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        // Also one let go without a stop: nothing of it acts on the engine or records a position from here on.
        _stopping = true;
        _engine.StateChanged -= OnEngineStateChanged;
        _engine.Ended -= OnEngineEnded;
        StopAudioDelay();
        StopProgress();
        StopTrickplay();
        _speedSave?.Dispose();
        _subtitleDelaySave?.Dispose();
        _playingMark?.Dispose();
        await Task.WhenAll(WaitForSavesAsync(), WaitForWritesAsync()).ConfigureAwait(false);
    }

    private void OnEngineStateChanged(object? sender, PlaybackSnapshot state) => _dispatcher.Post(() => ShowEngineState(state));

    private void ShowEngineState(PlaybackSnapshot state)
    {
        // The engine raises from more than one thread: one made before a newer one can arrive after it.
        if (state.Sequence < _engineSequence)
        {
            return;
        }
        _engineSequence = state.Sequence;
        if (_stopping || _loadId == 0 || state.LoadId != _loadId)
        {
            return;
        }
        if (state is not { IsLoaded: true, HasStarted: true })
        {
            return;
        }
        _position = state.Position.TotalSeconds;
        _paused = state.IsPaused;
        _engineDuration = state.Duration?.TotalSeconds;
        if (_started)
        {
            return;
        }
        _started = true;
        _played = true;
        StartProgress();
        SetStatus(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        if (_pendingSeek is { } target)
        {
            _pendingSeek = null;
            Seek(target);
        }
        ShowStartSubtitle();
    }

    private void OnEngineEnded(object? sender, PlaybackEnded ended) => _dispatcher.Post(() =>
    {
        if (_stopping || _loadId == 0 || ended.LoadId != _loadId || ended.Reason == PlaybackEndReason.Stopped)
        {
            return;
        }
        _loadId = 0;
        if (ended.Reason != PlaybackEndReason.EndOfFile)
        {
            _logger.LogWarning("Download {DownloadId} did not play", _download.Record.DownloadId);
            Fail();
            return;
        }
        // The longer of the file's own length as the player read it and the manifest's. The file's alone would let a file that
        // is not the title pass: one put in its place, or cut with a length of its own, plays through to an end the manifest
        // knows to be long before the title's. Without either, an end can only be taken for the end.
        double? length = _engineDuration is { } read && DurationSeconds is { } named ? Math.Max(read, named) : _engineDuration ?? DurationSeconds;
        if (length is { } whole && _position < whole - EndTolerance)
        {
            // The file breaks off long before its length: a damaged copy, not the title's end. As Silo's Apple app, the
            // title is not watched and nothing plays next ("The downloaded video file ends early.").
            _logger.LogWarning("Download {DownloadId} ended {Seconds:F0} s before its length", _download.Record.DownloadId, whole - _position);
            Fail();
            return;
        }
        // Played to its end: that is where the viewer is, whatever the last position read said.
        _position = length ?? _position;
        RecordProgress(isFinal: true, playedToTheEnd: true);
        StopProgress();
        _started = false;
        SetStatus(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));
    });

    // The file on this PC will not play. Nothing streams in its place: as in Silo's apps, the viewer hears it, and Retry
    // tries the file again.
    private void Fail()
    {
        if (_stopping)
        {
            return;
        }
        // Where the viewer got to before the file broke off is kept, also past nine tenths: Retry goes on from there, not
        // from the start as after a title that was left near its end.
        RecordProgress(isFinal: true, brokeOff: true);
        StopProgress();
        _loadId = 0;
        _started = false;
        _engine.Stop();
        SetStatus(new ServerPlaybackStatus(ServerPlaybackPhase.Failed, CannotPlay, CanRetry: true));
    }

    private void SetStatus(ServerPlaybackStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(this, status);
    }

    // The player's two lines, as a stream's (PlaybackStarter.Titles).
    private (string Title, string Subtitle) Titles() => IsEpisode
        ? PlaybackStarter.EpisodeTitles(OwnTitle, _manifest.SeriesTitle ?? _download.Record.SeriesTitle, SeasonNumber, EpisodeNumber)
        : (OwnTitle, _manifest.Year?.ToString(CultureInfo.InvariantCulture) ?? "");

    // Windows' media controls and the Discord status, as a stream fills them. The picture is the one kept with the download
    // (the Apple app's posterFileURL): the film's poster or the episode's still, else the backdrop.
    private PlaybackMediaInfo Info()
    {
        var artwork = ArtworkFile("poster") ?? ArtworkFile("backdrop");
        return IsEpisode
            ? PlaybackMediaInfo.OfEpisode(_manifest.Title ?? _download.Record.Title, _manifest.SeriesTitle ?? _download.Record.SeriesTitle,
                SeasonNumber, EpisodeNumber, _manifest.Year, SeriesId, artwork)
            : PlaybackMediaInfo.OfTitle(OwnTitle, _manifest.Year, isMovie: true, _download.Record.MediaItemId, artwork);
    }

    private Uri? ArtworkFile(string kind) =>
        _download.Record.ArtworkFiles.TryGetValue(kind, out string? name) ? new Uri(Path.Combine(_download.Folder, name)) : null;
}
