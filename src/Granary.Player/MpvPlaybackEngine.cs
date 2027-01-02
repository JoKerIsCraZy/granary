using System.Globalization;
using Granary.Core.Playback;
using Granary.Player.Interop;
using Microsoft.Extensions.Logging;

namespace Granary.Player;

/// <summary>
/// <see cref="IPlaybackEngine"/> on libmpv. Video goes through mpv's d3d11 composition mode
/// (spike/README.md); a XAML host takes the swap chain via <see cref="ICompositionVideoOutput"/>. How mpv starts, with the
/// viewer's own mpv.conf or without, is in MpvPlaybackEngine.Start.cs.
/// </summary>
public sealed partial class MpvPlaybackEngine : IPlaybackEngine, ICompositionVideoOutput
{
    private static readonly TimeSpan PositionThrottle = TimeSpan.FromMilliseconds(250);

    // What the cache holds reaches the seek bar at most this often.
    private static readonly TimeSpan BufferedThrottle = TimeSpan.FromMilliseconds(250);

    private const string CacheStateProperty = "demuxer-cache-state";

    // The video track that plays; mpv says it may have changed whenever the tracks or their choice change.
    private const string VideoTrackProperty = "current-tracks/video";

    // The shape the picture is shown in, after its pixels' own and any filter; not available without a picture.
    private const string PictureAspectProperty = "video-out-params/aspect";

    private const string AudioDelayOption = "audio-delay";

    private const string PassthroughPrefix = "spdif-";

    private readonly ILogger<MpvPlaybackEngine> _logger;
    private readonly MpvEngineOptions _options;
    private readonly IPlaybackDevicePreferences? _device;
    private readonly INetworkLink? _network;
    private readonly TrailingThrottle _bufferedReads;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private PlaybackSnapshot _current = PlaybackSnapshot.Idle;
    private TimeSpan? _lastReportedPosition;
    private long _loads;

    // The number of the last snapshot raised (PlaybackSnapshot.Sequence).
    private long _sequence;

    // The audio stream the latest load asked for; checked once mpv opened the file.
    private int? _loadAudio;

    // The latest pause or play asked (IsPauseAsked); mpv's own pauses leave it.
    private bool _pauseAsked;

    // Held from a pause's ask, or from reading the asks, until mpv has it: a newer ask is never overtaken by an older one.
    // Taken before _gate, never inside it; mpv's event thread never takes it.
    private readonly Lock _pauseGate = new();

    private SubtitlePosition _subtitlePosition = SubtitlePosition.Bottom;
    private double _subtitleLift;

    // Set once the server refused a request of the current load. mpv then runs to the end of what it had read and
    // pauses there (keep-open), well before it says the file ended: positions and pauses from then on are not the
    // viewer's, so the snapshot keeps the last real ones until the next load, and the end is the refusal's.
    private bool _rejected;
    private (int Width, int Height) _outputSize;
    private nint _swapChain;

    /// <param name="status">Where the engine says how the viewer's mpv.conf fared, for Settings.</param>
    /// <param name="device">This PC's playback choices: the read-ahead buffer, read as each title opens, and the sound output. Without them, the defaults.</param>
    public MpvPlaybackEngine(MpvEngineOptions options, ILogger<MpvPlaybackEngine> logger, TimeProvider? time = null, IMpvConfigStatus? status = null,
        IPlaybackDevicePreferences? device = null, INetworkLink? network = null)
        : this(options, logger, time, ReadConfigText, status, device)
    {
        _network = network;
    }

    /// <param name="readConfig">Reads a config file Granary checks before mpv does: its text, or null when it is missing.</param>
    internal MpvPlaybackEngine(MpvEngineOptions options, ILogger<MpvPlaybackEngine> logger, TimeProvider? time, Func<string, string?> readConfig,
        IMpvConfigStatus? status = null, IPlaybackDevicePreferences? device = null)
    {
        _options = options;
        _device = device;
        _logger = logger;
        _readConfig = readConfig;
        _status = status ?? new MpvConfigStatus();
        _outputSize = options.InitialOutputSize;
        _time = time ?? TimeProvider.System;
        _bufferedReads = new TrailingThrottle(BufferedThrottle, _time, ReadBuffered,
            ex => _logger.LogError(ex, "Reporting what mpv's cache holds failed"));
        _core = MpvOwnOptions.Core(options.VideoOutput, _outputSize);
        // A restart without the file (FailClosed) waits until the engine is made.
        lock (_restartGate)
        {
            // Before mpv reads: a file that changes between the two is compared again at the next load.
            _triedConfig = ReadConfigFingerprint();
            Start();
            _logger.LogInformation("libmpv {Version} initialized ({Output})", _mpv.GetString("mpv-version"), options.VideoOutput);
        }
        RefreshSwapChain();
        if (_device is not null)
        {
            _device.SoundChanged += OnSoundChanged;
        }
    }

    public PlaybackSnapshot Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public nint SwapChain => _swapChain;

    public event EventHandler<PlaybackSnapshot>? StateChanged;

    public event EventHandler<PlaybackEnded>? Ended;

    public event EventHandler? SwapChainChanged;

    public long Load(MediaSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        foreach (var (name, value) in source.Headers)
        {
            if (!IsSafeHeader(name, value))
            {
                throw new ArgumentException($"Header '{name}' cannot be passed to mpv safely.", nameof(source));
            }
        }
        long loadId;
        lock (_gate)
        {
            loadId = ++_loads;
            _activeLoad = loadId;
            _fileBefore = true;
            _pauseWaits = true;
            _pauseOnOpen = null;
            _loadAudio = source.AudioStream;
            _switchedAudio = null;
            _lastReportedPosition = null;
            _rejected = false;
        }
        // The file before is still loaded until mpv replaces it: nothing of it may read as the new one's start, nor its
        // cache as the new one's. A read of it still waiting is dropped, and one under way finds another load.
        _bufferedReads.Reset();
        Update(s => s with
        {
            LoadId = loadId, IsLoaded = false, HasStarted = false, IsAtEnd = false, IsAudioOnly = false, Buffered = BufferedRanges.None,
        }, force: true);
        // The values, not the option string: whatever is added to it later never reaches the log by accident.
        _logger.LogInformation("Loading {Target} with {HeaderCount} header(s) at {Start} s, audio stream {Audio}, subtitle stream {Subtitle}",
            Describe(source.Url), source.Headers.Count, source.Start?.TotalSeconds ?? 0, source.AudioStream?.ToString(CultureInfo.InvariantCulture) ?? "auto",
            source.SubtitleStream?.ToString(CultureInfo.InvariantCulture) ?? "auto");
        // Off this thread, often the UI's: the disk can be slow, and mpv takes a moment when it starts again (Open). In turn,
        // so titles reach mpv in the order they were loaded.
        lock (_gate)
        {
            _opens = _opens.ContinueWith(_ => Open(source, loadId), CancellationToken.None, TaskContinuationOptions.DenyChildAttach, TaskScheduler.Default);
        }
        return loadId;
    }

    // Options for this file only: the next load starts from mpv's defaults again. The audio stream is always named:
    // a switch during a file set without one (SetAudioStream) would otherwise carry over to the next.
    internal static IEnumerable<string> PerFileOptions(MediaSource source)
    {
        if (source.Start is { } start)
        {
            yield return "start=" + start.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
        }
        yield return "aid=" + (source.AudioStream is { } audio ? audio.ToString(CultureInfo.InvariantCulture) : "auto");
        if (source.SubtitleStream is { } subtitle)
        {
            yield return "sid=" + (subtitle > 0 ? subtitle.ToString(CultureInfo.InvariantCulture) : "no");
        }
        if (source.LiveSegmentsFromEnd is { } fromEnd)
        {
            // FFmpeg's HLS reader: it starts three segments before the end, and heeds the playlist's own start only when told.
            yield return "demuxer-lavf-o=" + (fromEnd > 0 ? "live_start_index=-" + fromEnd.ToString(CultureInfo.InvariantCulture) : "prefer_x_start=1");
        }
    }

    /// <summary>
    /// mpv reads <c>http-header-fields</c> as a list: commas split it, a backslash escapes, and an item starting with a
    /// quote, a bracket or <c>%n%</c> is read as a quoted or counted string. Names must be HTTP tokens and values
    /// printable ASCII without any of these, so no header can split, merge or smuggle another.
    /// </summary>
    internal static bool IsSafeHeader(string name, string value) =>
        name.Length > 0 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
        && value.All(c => c is >= ' ' and <= '~' and not ',' and not '\\')
        && (value.Length == 0 || value[0] is not ('"' or '\'' or '[' or '{' or '%'));

    public bool IsPauseAsked
    {
        get
        {
            lock (_gate)
            {
                return _pauseAsked;
            }
        }
    }

    public void SetPaused(bool paused) => ApplyPause(paused);

    public void ApplyAskedPause() => ApplyPause(asked: null);

    // Under _pauseGate from the ask to mpv: the latest ask is the one mpv keeps. A load's pause waits for its file.
    private void ApplyPause(bool? asked)
    {
        lock (_pauseGate)
        {
            bool paused;
            lock (_gate)
            {
                _pauseAsked = asked ?? _pauseAsked;
                paused = _pauseAsked;
                if (_pauseWaits)
                {
                    _pauseOnOpen = paused;
                    return;
                }
            }
            _mpv.SetProperty("pause", paused ? "yes" : "no");
        }
    }

    public void Seek(TimeSpan position) =>
        _mpv.Command("seek", position.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture), "absolute");

    public void SetVolume(double percent) =>
        SetGlobal(VolumeOption, Math.Clamp(percent, 0, 100).ToString("0.##", CultureInfo.InvariantCulture));

    public void SetMuted(bool muted) => SetGlobal(MuteOption, muted ? "yes" : "no");

    // A global option: it stays for the next file. mpv keeps the pitch (audio-pitch-correction).
    public void SetSpeed(double speed)
    {
        speed = Math.Clamp(speed, 0.25, 4);
        SetGlobal("speed", speed.ToString("0.##", CultureInfo.InvariantCulture));
        FollowSoundSpeed(speed);
    }

    // panscan 1 scales the picture up until it fills the area on both sides, as object-fit: cover does on the web.
    public void SetFill(bool fill) => SetGlobal("panscan", fill ? "1" : "0");

    // mpv's audio-delay is positive for later sound, as player.audio_sync_ms is; it takes a change while a file plays. A 0
    // before any other value leaves an audio-delay of the viewer's own mpv.conf alone; once Granary set one, 0 is its own.
    public void SetAudioDelay(double seconds)
    {
        lock (_globalsGate)
        {
            if (seconds == 0 && !_globals.ContainsKey(AudioDelayOption))
            {
                return;
            }
            SetGlobal(AudioDelayOption, seconds.ToString("0.###", CultureInfo.InvariantCulture));
        }
    }

    // width and height are the picture as decoded, the drops counted since the file was loaded. mpv names an undecoded sound
    // by its format, such as spdif-eac3.
    public PlaybackStats ReadStats() => new(
        (int)(_mpv.GetInt64("width") ?? 0),
        (int)(_mpv.GetInt64("height") ?? 0),
        _mpv.GetInt64("frame-drop-count") ?? -1,
        _mpv.GetInt64("decoder-frame-drop-count") ?? -1,
        _mpv.GetString("hwdec-current"))
    {
        PassthroughCodec = _mpv.GetString("audio-out-params/format") is { } format && format.StartsWith(PassthroughPrefix, StringComparison.Ordinal)
            ? format[PassthroughPrefix.Length..]
            : null,
    };

    // mpv takes any id and plays on without sound when the file lacks it: the switch took once that stream plays,
    // and one that did not puts the track before back.
    public bool SetAudioStream(int stream)
    {
        if (stream <= 0)
        {
            return false;
        }
        string id = stream.ToString(CultureInfo.InvariantCulture);
        lock (_audioTrackGate)
        {
            string previous = _mpv.GetString("aid") ?? "auto";
            if (_mpv.SetProperty("aid", id) >= 0 && _mpv.GetString("current-tracks/audio/id") == id)
            {
                lock (_gate)
                {
                    _switchedAudio = _fileBefore ? null : stream;
                }
                return true;
            }
            _mpv.SetProperty("aid", previous);
            return false;
        }
    }

    /// <summary>The audio stream that plays, counted from 1; null without one.</summary>
    internal string? PlayingAudioStream => _mpv.GetString("current-tracks/audio/id");

    /// <summary>An mpv option's value as mpv gives it, for tests.</summary>
    internal string? Option(string name) => _mpv.GetString(name);

    /// <summary>An mpv command on the mpv that runs now, for tests.</summary>
    internal int Command(params string[] args) => _mpv.Command(args);

    // sub-add reads the whole file before it returns; "auto" adds it without selecting it, so a file that arrives after
    // another load cannot take over that one's subtitles. Its stream number is read back from the track list: the track of
    // that file that was not there before, as a file read again (its timing changed) is a track beside the old one.
    public Task<int?> AddSubtitleAsync(Uri url, long loadId)
    {
        ArgumentNullException.ThrowIfNull(url);
        string target = url.IsFile ? ExtendedPath(url.LocalPath) : url.OriginalString;
        return Task.Run(() =>
        {
            if (!IsCurrentLoad(loadId))
            {
                return null;
            }
            var before = SubtitleTracksOf(target);
            if (_mpv.Command("sub-add", target, "auto") < 0 || !IsCurrentLoad(loadId))
            {
                return null;
            }
            var after = SubtitleTracksOf(target);
            int? added = after.Where(id => !before.Contains(id)).Select(id => (int?)id).Max();
            return added ?? (after.Count > 0 ? after.Max() : null);
        });
    }

    /// <summary>
    /// A local path as <c>sub-add</c> can open it. mpv puts a long path of the file it plays into Windows' extended form
    /// itself, but opens a subtitle file as given, and Windows refuses a plain path of 260 characters or more unless both the
    /// system and the app allow long paths. So such a path goes in the extended form (<c>\\?\</c>, <c>\\?\UNC\</c> for a
    /// share), as a download's folder under a deep downloads folder needs (docs/architecture.md, "Long paths"); a shorter one,
    /// and one already in that form, stays as it is.
    /// </summary>
    internal static string ExtendedPath(string path)
    {
        const int MaxPlainPath = 260;
        if (path.Length < MaxPlainPath || path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return path;
        }
        return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
    }

    // The ids of the subtitle tracks read in from target.
    private List<int> SubtitleTracksOf(string target)
    {
        var ids = new List<int>();
        long count = _mpv.GetInt64("track-list/count") ?? 0;
        for (long i = 0; i < count; i++)
        {
            if (_mpv.GetString($"track-list/{i}/type") == "sub" && _mpv.GetString($"track-list/{i}/external-filename") == target
                && _mpv.GetInt64($"track-list/{i}/id") is { } id)
            {
                ids.Add((int)id);
            }
        }
        return ids;
    }

    public void RemoveSubtitle(int stream)
    {
        if (stream > 0)
        {
            _mpv.Command("sub-remove", stream.ToString(CultureInfo.InvariantCulture));
        }
    }

    public int? SubtitleStreamOf(int ffmpegIndex)
    {
        long count = _mpv.GetInt64("track-list/count") ?? 0;
        for (long i = 0; i < count; i++)
        {
            if (_mpv.GetString($"track-list/{i}/type") == "sub" && _mpv.GetInt64($"track-list/{i}/ff-index") == ffmpegIndex
                && _mpv.GetString($"track-list/{i}/external") != "yes")
            {
                return (int?)_mpv.GetInt64($"track-list/{i}/id");
            }
        }
        return null;
    }

    // mpv's track-list entries of type sub. Read while a file loads or ends, an entry can be gone between its fields: one
    // without an id is left out.
    public IReadOnlyList<EngineSubtitleTrack> ReadSubtitleTracks()
    {
        var tracks = new List<EngineSubtitleTrack>();
        long count = _mpv.GetInt64("track-list/count") ?? 0;
        for (long i = 0; i < count; i++)
        {
            if (_mpv.GetString($"track-list/{i}/type") != "sub" || _mpv.GetInt64($"track-list/{i}/id") is not { } id)
            {
                continue;
            }
            tracks.Add(new EngineSubtitleTrack((int)id, _mpv.GetString($"track-list/{i}/lang"), _mpv.GetString($"track-list/{i}/title"),
                _mpv.GetString($"track-list/{i}/codec"), Flag(i, "forced"), Flag(i, "external"))
            {
                IsHearingImpaired = Flag(i, "hearing-impaired"),
                IsDefault = Flag(i, "default"),
            });
        }
        return tracks;

        bool Flag(long index, string name) => _mpv.GetString($"track-list/{index}/{name}") == "yes";
    }

    public bool SetSubtitleStream(int stream)
    {
        if (stream <= 0)
        {
            return _mpv.SetProperty("sid", "no") >= 0;
        }
        string id = stream.ToString(CultureInfo.InvariantCulture);
        return _mpv.SetProperty("sid", id) >= 0 && _mpv.GetString("current-tracks/sub/id") == id;
    }

    public void SetSubtitleDelay(double seconds) =>
        SetGlobal("sub-delay", seconds.ToString("0.###", CultureInfo.InvariantCulture));

    public void SetSubtitleLook(SubtitleAppearance look)
    {
        ArgumentNullException.ThrowIfNull(look);
        // With the brightness for the picture on screen, under the lock a change of either holds.
        lock (_hdrGate)
        {
            _look = look;
            _colourPercent = _brightness.For(Range);
            foreach (var (name, value) in SubtitleOptions(look, _colourPercent))
            {
                SetGlobal(name, value);
            }
        }
        lock (_gate)
        {
            _subtitlePosition = look.Position;
        }
        ApplySubtitlePosition();
    }

    public void SetSubtitleLift(double fraction)
    {
        lock (_gate)
        {
            _subtitleLift = Math.Clamp(fraction, 0, 0.5);
        }
        ApplySubtitlePosition();
    }

    // The clients' look in libass terms (Android's caption style, Apple's render style): sizes are scaled pixels at a
    // window height of 720 where the clients count at 1080 lines; shadow and outline take the outline colour; a box
    // gets an eighth of the text size as its margin, as Android pads it. Below 100, brightness scales the red, green and
    // blue of every colour and keeps its alpha, as the clients dim a caption (Android's withSubtitleBrightness, the web's
    // brightness() filter): darker, never more see-through.
    internal static IEnumerable<(string Name, string Value)> SubtitleOptions(SubtitleAppearance look, int brightness = SubtitleBrightness.Max)
    {
        const double Scale = 720.0 / 1080;
        const double Outline = 1.65;
        double size = look.FontSize * Scale;
        yield return ("sub-font-size", Number(size));
        yield return ("sub-font", look.FontFamily switch
        {
            SubtitleAppearance.Serif => "Times New Roman",
            SubtitleAppearance.Monospace => "Consolas",
            var family => family,
        });
        yield return ("sub-color", Color(look.FontColor, look.TextOpacity));
        yield return ("sub-outline-color", Color(look.TextOutlineColor, 100));
        double outline = look.TextOutline ? Outline : 0;
        switch (look.Background)
        {
            case SubtitleBackground.Box:
                yield return ("sub-border-style", "background-box");
                yield return ("sub-back-color", Color(look.BackgroundColor, look.BackgroundOpacity));
                yield return ("sub-shadow-offset", Number(size / 8));
                break;
            case SubtitleBackground.Shadow:
                yield return ("sub-border-style", "outline-and-shadow");
                yield return ("sub-back-color", Color(look.TextOutlineColor, 100));
                yield return ("sub-shadow-offset", "2");
                break;
            case SubtitleBackground.Outline:
                yield return ("sub-border-style", "outline-and-shadow");
                yield return ("sub-shadow-offset", "0");
                outline = Outline;
                break;
            default:
                yield return ("sub-border-style", "outline-and-shadow");
                yield return ("sub-shadow-offset", "0");
                break;
        }
        yield return ("sub-outline-size", Number(outline));
        yield return ("sub-align-y", look.Position == SubtitlePosition.Top ? "top" : "bottom");

        static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        // #AARRGGBB, the alpha from a percentage.
        string Color(string rgb, int opacity) =>
            "#" + ((int)Math.Round(Math.Clamp(opacity, 0, 100) * 255 / 100.0)).ToString("X2", CultureInfo.InvariantCulture) + Dimmed(rgb.TrimStart('#'));

        string Dimmed(string rgb) => brightness < SubtitleBrightness.Max
            && int.TryParse(rgb, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int colour) && rgb.Length == 6
                ? string.Concat(new[] { colour >> 16, colour >> 8, colour }.Select(part =>
                    ((int)Math.Round((part & 0xFF) * Math.Max(brightness, 0) / 100.0, MidpointRounding.AwayFromZero)).ToString("X2", CultureInfo.InvariantCulture)))
                : rgb.ToUpperInvariant();
    }

    // sub-pos counts in percent of the picture's height from the top, 100 being the usual bottom place. Lower third
    // sits at 70 (Android's position for it); top aligns to the top edge, which a lift leaves alone. The lift moves
    // every kind of subtitle, styled ASS and images too.
    private void ApplySubtitlePosition()
    {
        SubtitlePosition position;
        double lift;
        lock (_gate)
        {
            position = _subtitlePosition;
            lift = _subtitleLift;
        }
        double pos = position switch
        {
            SubtitlePosition.LowerThird => 70 - lift * 100,
            SubtitlePosition.Top => 100,
            _ => 100 - lift * 100,
        };
        SetGlobal("sub-pos", Math.Max(0, pos).ToString("0.#", CultureInfo.InvariantCulture));
    }

    private bool IsCurrentLoad(long loadId)
    {
        lock (_gate)
        {
            return _loads == loadId;
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            ForgetOpening();
        }
        _mpv.Command("stop");
    }

    public void Resize(int widthPixels, int heightPixels)
    {
        if (_options.VideoOutput != VideoOutputKind.D3D11Composition || widthPixels < 1 || heightPixels < 1)
        {
            return;
        }
        var size = (widthPixels, heightPixels);
        lock (_globalsGate)
        {
            if (size == _outputSize)
            {
                return;
            }
            _outputSize = size;
            _mpv.SetProperty("d3d11-composition-size", SizeText(size));
        }
        RefreshSwapChain();
    }

    private void RefreshSwapChain()
    {
        if (_options.VideoOutput != VideoOutputKind.D3D11Composition)
        {
            return;
        }
        nint pointer = (nint)(_mpv.GetInt64("display-swapchain") ?? 0);
        if (pointer != 0 && pointer != _swapChain)
        {
            _swapChain = pointer;
            _logger.LogInformation("Composition swap chain ready ({Width}x{Height})", _outputSize.Width, _outputSize.Height);
            SwapChainChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnLifecycleEvent(int eventId)
    {
        if (eventId is LibMpv.EventVideoReconfig or LibMpv.EventFileLoaded or LibMpv.EventPlaybackRestart)
        {
            RefreshSwapChain();
        }
        if (eventId is LibMpv.EventVideoReconfig or LibMpv.EventPlaybackRestart)
        {
            // Its notices name only a change of value: from one HDR title to the next there may be none.
            FollowHdrTitle();
        }
        if (PlayingLoad is not { } loadId)
        {
            return;
        }
        if (eventId == LibMpv.EventFileLoaded)
        {
            KeepLoadedAudio();
            bool audioOnly = !HasPicture();
            Update(s => Opened(s, loadId, audioOnly), force: true);
        }
        // mpv restarts playback after the load and after every seek; the first one is the start.
        if (eventId == LibMpv.EventPlaybackRestart && !Current.HasStarted)
        {
            Update(s => Started(s, loadId), force: true);
        }
    }

    // The load of the file mpv plays, or null while that is still the file before a new title (FileBeforePlays). Taken in
    // one look, so a load that comes after it is seen as another load.
    private long? PlayingLoad
    {
        get
        {
            lock (_gate)
            {
                return _fileBefore ? null : _current.LoadId;
            }
        }
    }

    /// <summary>
    /// The state once mpv opened the file of load <paramref name="loadId"/>: loaded, with or without a picture. The event
    /// and the file's tracks are read outside the gate, so a newer load may have begun meanwhile; that one's file is not
    /// open yet, and its state stays as it is.
    /// </summary>
    internal static PlaybackSnapshot Opened(PlaybackSnapshot state, long loadId, bool audioOnly) =>
        state.LoadId == loadId ? state with { IsLoaded = true, IsAudioOnly = audioOnly } : state;

    /// <summary>The state once the file of load <paramref name="loadId"/> began to play; a newer load's stays as it is.</summary>
    internal static PlaybackSnapshot Started(PlaybackSnapshot state, long loadId) =>
        state.LoadId == loadId ? state with { HasStarted = true } : state;

    /// <summary>
    /// The state once the video track of load <paramref name="loadId"/> changed after its file opened: a stream that names
    /// its picture late, or a track switched on or off. Before the file is open the tracks are still the last file's, on
    /// their way out, and a newer load's are its own, so either state stays as it is.
    /// </summary>
    internal static PlaybackSnapshot Retracked(PlaybackSnapshot state, long loadId, bool audioOnly) =>
        state.LoadId == loadId && state.IsLoaded ? state with { IsAudioOnly = audioOnly } : state;

    // On mpv's event thread, whenever its tracks or their choice changed: raised only when that changes the picture.
    private void FollowVideoTrack()
    {
        if (PlayingLoad is not { } loadId)
        {
            return;
        }
        bool audioOnly = !HasPicture();
        if (Retracked(Current, loadId, audioOnly) != Current)
        {
            Update(s => Retracked(s, loadId, audioOnly), force: true);
        }
    }

    // A video track is selected, and it is not an audio file's cover, which mpv shows as a one-picture track (albumart).
    private bool HasPicture() =>
        _mpv.GetString("current-tracks/video/id") is not null && _mpv.GetString("current-tracks/video/albumart") != "yes";

    // mpv was seen to play a server stream's default audio track although the load named another one (aid), now and
    // then after other playbacks in the same run; it could not be reproduced here. The track is checked once the file
    // is open, before the first sound, and selected again if needed.
    private void KeepLoadedAudio()
    {
        int? wanted;
        lock (_gate)
        {
            wanted = _loadAudio;
        }
        if (wanted is not { } stream)
        {
            return;
        }
        string id = stream.ToString(CultureInfo.InvariantCulture);
        string? playing = _mpv.GetString("current-tracks/audio/id");
        if (playing != id)
        {
            _logger.LogWarning("mpv opened the file with audio stream {Playing} instead of {Wanted}; selecting it", playing ?? "none", id);
            _mpv.SetProperty("aid", id);
        }
    }

    private void OnPropertyChanged(string name, object? value)
    {
        CountSoundNotice(name);
        if (KeepsOwn(name, value) || KeepsViewersSound(name, value) || (name is "time-pos" or "eof-reached" && FileBeforePlays))
        {
            return;
        }
        switch (name)
        {
            case "time-pos" when !IsRejected:
                Update(s => s with { Position = TimeSpan.FromSeconds(value as double? ?? 0) }, force: false);
                break;
            case "duration":
                Update(s => s with { Duration = value is double d ? TimeSpan.FromSeconds(d) : null }, force: true);
                break;
            case "pause" when !IsRejected:
                Update(s => s with { IsPaused = value as bool? ?? false }, force: true);
                break;
            case "hwdec-current":
                Update(s => s with { HardwareDecoder = value as string }, force: true);
                break;
            case "paused-for-cache":
                Update(s => s with { IsBuffering = value as bool? ?? false }, force: true);
                break;
            case "volume" when value is double volume:
                Update(s => s with { Volume = volume }, force: true);
                break;
            case "mute":
                Update(s => s with { IsMuted = value as bool? ?? false }, force: true);
                break;
            case "eof-reached" when value is true:
                // keep-open=yes pauses at the end instead of ending the file.
                var atEnd = Update(s => s with { IsAtEnd = true }, force: true);
                Ended?.Invoke(this, new PlaybackEnded(
                    IsRejected ? PlaybackEndReason.AuthenticationFailed : PlaybackEndReason.EndOfFile, null, atEnd.LoadId));
                break;
            case "eof-reached":
                Update(s => s with { IsAtEnd = false }, force: true);
                break;
            case CacheStateProperty:
                _bufferedReads.Signal();
                break;
            case PictureAspectProperty:
                Update(s => s with { PictureAspect = value as double? ?? 0 }, force: true);
                break;
            case VideoTrackProperty:
                FollowVideoTrack();
                break;
            case TitleGammaProperty or TitleMatrixProperty:
                FollowHdrTitle();
                break;
            case TargetGammaProperty:
                FollowHdrTarget(value);
                break;
        }
    }

    // What mpv's cache holds, reported when it changed. The throttle calls this at most every 250 ms on a timer's thread,
    // so mpv's event thread, which carries the position, pause and end, never waits for the read; it logs a failure. A
    // snapshot raised here can reach a consumer after a newer one from another thread: its number tells.
    private void ReadBuffered()
    {
        if (TakeBuffered() is { } next)
        {
            StateChanged?.Invoke(this, next);
        }
    }

    // The cache's ranges of the file that plays, when they differ from the snapshot's. mpv gives them in the time of
    // time-pos already: demux.c adds the same offset (rebase-start-time) to both.
    private PlaybackSnapshot? TakeBuffered()
    {
        long loadId;
        lock (_gate)
        {
            if (!_current.IsLoaded)
            {
                return null;
            }
            loadId = _current.LoadId;
        }
        var ranges = MpvCacheState.SeekableRanges(_mpv.GetString(CacheStateProperty));
        lock (_gate)
        {
            // A load, a stop or a failure since: these ranges are of a file that is gone.
            if (_current.LoadId != loadId || !_current.IsLoaded || _current.Buffered.Equals(ranges))
            {
                return null;
            }
            return Number(_current with { Buffered = ranges });
        }
    }

    private void OnFileEnded(int reason, int error, long entry)
    {
        if (Volatile.Read(ref _failingClosed) != 0 || FileBeforePlays)
        {
            // Granary stopped the file itself (FailClosed), which says how it ended once mpv runs again; or it is the file
            // before, while a new title waits for its turn: that title goes on.
            return;
        }
        if (IsOfFileBefore(entry))
        {
            // However it ended, the new load replaces it.
            reason = LibMpv.EndFileStop;
        }
        if (reason is LibMpv.EndFileError or LibMpv.EndFileEof)
        {
            if (reason == LibMpv.EndFileError && error == LibMpv.ErrorAudioOutput)
            {
                Interlocked.Exchange(ref _nextFallsBack, 1);
            }
            // A stop is Granary's own (Stop), or the end of the file a new load replaces, whose load goes on.
            lock (_gate)
            {
                _activeLoad = 0;
            }
        }
        // mpv keeps its pause, volume and mute across files, and says nothing of them for the next one.
        var idle = Update(s => PlaybackSnapshot.Idle with { IsPaused = s.IsPaused, Volume = s.Volume, IsMuted = s.IsMuted, LoadId = s.LoadId }, force: true);
        var ended = reason switch
        {
            LibMpv.EndFileError when IsRejected => new PlaybackEnded(PlaybackEndReason.AuthenticationFailed, LibMpv.Error(error)),
            LibMpv.EndFileError => new PlaybackEnded(PlaybackEndReason.Error, LibMpv.Error(error)),
            LibMpv.EndFileEof => new PlaybackEnded(PlaybackEndReason.EndOfFile, null),
            _ => new PlaybackEnded(PlaybackEndReason.Stopped, null),
        };
        Ended?.Invoke(this, ended with { LoadId = idle.LoadId });
    }

    private void OnLogMessage(string prefix, string level, string text)
    {
        var failure = MpvLogClassifier.Classify(prefix, text);
        if (failure is MpvNetworkFailure.Unauthorized or MpvNetworkFailure.Forbidden)
        {
            lock (_gate)
            {
                // Not of the file before, while a new title waits for its turn.
                _rejected |= !_fileBefore;
            }
        }
        if (MpvSound.IsSilence(prefix, text))
        {
            OnSilence();
        }
        string safe = MpvLogClassifier.Redact(text);
        var logLevel = level switch
        {
            _ when IsExpectedCompositionNoise(prefix, text) => LogLevel.Debug,
            "fatal" or "error" => LogLevel.Error,
            "warn" => LogLevel.Warning,
            "info" => LogLevel.Information,
            _ => LogLevel.Debug,
        };
        _logger.Log(logLevel, "mpv {Prefix}: {Text}", prefix, safe);
    }

    // In composition mode there is no window, so mpv cannot query the output and says so at error level.
    private bool IsExpectedCompositionNoise(string prefix, string text) =>
        _options.VideoOutput == VideoOutputKind.D3D11Composition
        && prefix.EndsWith("/d3d11", StringComparison.Ordinal)
        && text.StartsWith("Failed to query swap chain's output information", StringComparison.Ordinal);

    private bool IsRejected
    {
        get
        {
            lock (_gate)
            {
                return _rejected;
            }
        }
    }

    private PlaybackSnapshot Update(Func<PlaybackSnapshot, PlaybackSnapshot> change, bool force)
    {
        PlaybackSnapshot next;
        lock (_gate)
        {
            next = change(_current);
            if (!force && _lastReportedPosition is { } last && (next.Position - last).Duration() < PositionThrottle)
            {
                // Not raised, so not numbered: it carries the number of the last one raised.
                _current = next;
                return next;
            }
            next = Number(next);
        }
        StateChanged?.Invoke(this, next);
        return next;
    }

    // Under the gate: the snapshot that holds from now on and is raised, numbered above every one raised before it. It is
    // raised once the gate is open, from mpv's event thread, a timer's or the caller's of Load, so another thread's newer
    // one can overtake it on the way: the number lets a consumer tell.
    private PlaybackSnapshot Number(PlaybackSnapshot next)
    {
        _current = next with { Sequence = ++_sequence, SubtitleRange = _hdrGoesOut ? SubtitleDynamicRange.Hdr : SubtitleDynamicRange.Sdr };
        _lastReportedPosition = _current.Position;
        return _current;
    }

    internal static string SizeText((int Width, int Height) size) =>
        string.Create(CultureInfo.InvariantCulture, $"{size.Width}x{size.Height}");

    private static string Describe(Uri url) =>
        url.IsFile ? "local file" : url.GetLeftPart(UriPartial.Path);

    public void Dispose()
    {
        // First: a read waiting on its timer must not reach mpv once it is gone.
        _bufferedReads.Dispose();
        if (_device is not null)
        {
            _device.SoundChanged -= OnSoundChanged;
        }
        lock (_hdrGate)
        {
            _hdrClosed = true;
            _hdrCheck?.Dispose();
            _hdrCheck = null;
        }
        lock (_restartGate)
        {
            _disposed = true;
            Close();
        }
    }
}
