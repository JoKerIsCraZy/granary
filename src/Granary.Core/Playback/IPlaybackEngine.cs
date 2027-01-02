namespace Granary.Core.Playback;

/// <summary>What to play: a URL plus the HTTP headers every request for it must carry.</summary>
/// <param name="AudioStream">The audio stream to play, counted from 1 in the file's order; null leaves it to the player.</param>
/// <param name="SubtitleStream">
/// The subtitle stream to show, counted from 1 in the file's order; 0 shows none, null leaves it to the player.
/// </param>
public sealed record MediaSource(
    Uri Url,
    IReadOnlyList<KeyValuePair<string, string>> Headers,
    TimeSpan? Start = null,
    int? AudioStream = null,
    int? SubtitleStream = null)
{
    /// <summary>Estimated rate of the delivered stream. Zero when no rate was reported.</summary>
    public long BitrateKbps { get; init; }

    /// <summary>The server applied a limit after buffering on this connection.</summary>
    public bool IsBandwidthLimited { get; init; }

    /// <summary>
    /// A live playlist: how many segments before its end to start, or 0 to start where the playlist itself says. Null for
    /// everything else.
    /// </summary>
    public int? LiveSegmentsFromEnd { get; init; }

    public static MediaSource Local(string path, TimeSpan? start = null) => new(new Uri(Path.GetFullPath(path)), [], start);
}

/// <summary>
/// A subtitle track of the loaded file as the player lists it: one the file carries itself, or a file read in beside it
/// (<see cref="IsExternal"/>). A download played from this PC shows the file's own tracks from this list, since no plan names
/// them.
/// </summary>
/// <param name="Stream">The subtitle stream <see cref="IPlaybackEngine.SetSubtitleStream"/> takes, counted from 1.</param>
/// <param name="Codec">The player's name of the format, such as <c>subrip</c>, <c>ass</c> or <c>hdmv_pgs_subtitle</c>.</param>
public sealed record EngineSubtitleTrack(int Stream, string? Language, string? Title, string? Codec, bool IsForced, bool IsExternal)
{
    /// <summary>The file marks it for the hearing impaired.</summary>
    public bool IsHearingImpaired { get; init; }

    /// <summary>The file marks it as its default.</summary>
    public bool IsDefault { get; init; }
}

/// <summary>What the player measures of the picture and sound it plays, for the playback info; 0 and -1 where it cannot say.</summary>
/// <param name="HardwareDecoder">mpv's <c>hwdec-current</c>: <c>d3d11va</c>, or <c>no</c> while decoding in software.</param>
public sealed record PlaybackStats(int VideoWidth, int VideoHeight, long DroppedFrames, long DecoderDroppedFrames, string? HardwareDecoder)
{
    public static PlaybackStats None { get; } = new(0, 0, -1, -1, null);

    /// <summary>The codec that goes to the sound system undecoded, such as <c>eac3</c>; null while the sound is decoded here.</summary>
    public string? PassthroughCodec { get; init; }
}

/// <summary>A consistent view of the player state at one moment.</summary>
/// <param name="HasStarted">Playback began after the last load: the first frame is out (or the first audio for audio only).</param>
/// <param name="IsBuffering">Paused by the player itself until enough data arrived.</param>
/// <param name="Volume">0 to 100; kept across loads.</param>
/// <param name="IsAtEnd">
/// The player reached the end of what it could read and holds there, paused. A stream that broke off (a 401 mid-stream
/// among others) ends this way too, so its position then is the end of the data, not necessarily the viewer's.
/// </param>
/// <param name="LoadId">
/// The load this state belongs to, as <see cref="IPlaybackEngine.Load"/> returned it; 0 before the first. Events reach
/// their consumers on another thread, so one raised just before a load can arrive after it.
/// </param>
/// <param name="IsAudioOnly">
/// The loaded file has no picture of its own: sound alone, or with an audio file's cover. Unknown until the file is open,
/// which counts as a picture.
/// </param>
public sealed record PlaybackSnapshot(
    bool IsLoaded,
    bool IsPaused,
    TimeSpan Position,
    TimeSpan? Duration,
    string? HardwareDecoder,
    bool HasStarted = false,
    bool IsBuffering = false,
    double Volume = 100,
    bool IsMuted = false,
    bool IsAtEnd = false,
    long LoadId = 0,
    bool IsAudioOnly = false)
{
    public static PlaybackSnapshot Idle { get; } = new(false, false, TimeSpan.Zero, null, null);

    /// <summary>
    /// What the player holds of the loaded file, in the time of <see cref="Position"/>: mpv's cache of a network stream,
    /// none for a local file. Empty from a load until the new file is open. While keep-open holds the file at its end, its
    /// ranges stay; they clear when the file ends: a stop, a failure, or mpv's own end of the file. They change at most
    /// four times a second, raised from a timer's thread (see <see cref="Sequence"/>).
    /// </summary>
    public BufferedRanges Buffered { get; init; } = BufferedRanges.None;

    /// <summary>
    /// The dynamic range the picture goes out in, which picks the subtitle brightness
    /// (<see cref="IPlaybackEngine.SetSubtitleBrightness"/>): HDR while the engine outputs HDR, SDR otherwise. A change of
    /// it raises a snapshot of its own, also while the title is paused.
    /// </summary>
    public SubtitleDynamicRange SubtitleRange { get; init; }

    /// <summary>
    /// The picture's width over its height as it is shown; 0 while there is none, and until the first one is out.
    /// A change of it raises a snapshot of its own.
    /// </summary>
    public double PictureAspect { get; init; }

    /// <summary>
    /// The order the engine made its snapshots in: each one it raises is numbered above every one before it (the
    /// <see cref="Idle"/> template is 0). The engine raises from more than one thread, so a consumer can get one after a
    /// newer one: a snapshot numbered below the newest it has seen is stale. The numbers belong to one engine, so only
    /// numbers from the same engine compare.
    /// </summary>
    public long Sequence { get; init; }
}

public enum PlaybackEndReason
{
    /// <summary>The media really ended.</summary>
    EndOfFile,

    /// <summary>Stopped or replaced on request.</summary>
    Stopped,

    /// <summary>The server rejected the credentials (HTTP 401/403); refresh the token and reload.</summary>
    AuthenticationFailed,

    /// <summary>Any other load or playback failure.</summary>
    Error,
}

/// <param name="LoadId">The load that ended, as in <see cref="PlaybackSnapshot.LoadId"/>.</param>
public sealed record PlaybackEnded(PlaybackEndReason Reason, string? Detail, long LoadId = 0);

/// <summary>
/// The playback engine as the view models see it. Events are raised on a background thread;
/// consumers marshal to the UI thread themselves.
/// </summary>
public interface IPlaybackEngine : IDisposable
{
    PlaybackSnapshot Current { get; }

    event EventHandler<PlaybackSnapshot>? StateChanged;

    event EventHandler<PlaybackEnded>? Ended;

    /// <summary>
    /// Replaces what plays with <paramref name="source"/>; returns the new load's id (1, 2, ...) at once, and the source
    /// reaches the player off the caller's thread, loads in the order they came. A pause asked for meanwhile holds for it.
    /// </summary>
    long Load(MediaSource source);

    void SetPaused(bool paused);

    /// <summary>
    /// The latest <see cref="SetPaused"/> asked for a pause: what the viewer, a Watch Party's room or the server's control
    /// lane wants. The player's own pauses are never asked, such as mpv's at the end of the data it had (keep-open), so
    /// this can differ from <see cref="PlaybackSnapshot.IsPaused"/>. False until anything is asked; it holds across loads.
    /// </summary>
    bool IsPauseAsked { get; }

    /// <summary>
    /// Pauses or plays as last asked (<see cref="IsPauseAsked"/>), in one step with the asks: a pause or play asked at the
    /// same moment is never undone by the older ask. A load's pause waits for its file, as with <see cref="SetPaused"/>.
    /// </summary>
    void ApplyAskedPause();

    void Seek(TimeSpan position);

    /// <summary>Sets the volume in percent; values outside 0 to 100 are clamped.</summary>
    void SetVolume(double percent);

    void SetMuted(bool muted);

    /// <summary>Plays at <paramref name="speed"/> times the normal rate, keeping the pitch; it holds across loads.</summary>
    void SetSpeed(double speed);

    /// <summary>
    /// Fills the picture's area, cutting off what does not fit, instead of showing the whole picture with bars (the
    /// web player's Fill screen); it holds across loads.
    /// </summary>
    void SetFill(bool fill);

    /// <summary>
    /// Plays the sound this much later than the picture, negative earlier (<see cref="AudioDelay"/>); subtitles keep to the
    /// picture. It holds across loads.
    /// </summary>
    void SetAudioDelay(double seconds);

    /// <summary>Reads what the player measures now; safe from any thread.</summary>
    PlaybackStats ReadStats();

    /// <summary>
    /// Switches what plays to its audio stream <paramref name="stream"/>, counted from 1 in the file's order. False
    /// when the switch did not take, for one when the file has no such stream.
    /// </summary>
    bool SetAudioStream(int stream);

    /// <summary>
    /// Reads the subtitle file at <paramref name="url"/> into load <paramref name="loadId"/> without showing it. Answers
    /// its subtitle stream for <see cref="SetSubtitleStream"/>, or null when it could not be read or another load plays
    /// by now. Reading may take a while (the server can extract the track first), so it runs off the caller's thread.
    /// </summary>
    Task<int?> AddSubtitleAsync(Uri url, long loadId);

    /// <summary>Takes subtitle stream <paramref name="stream"/>, read in by <see cref="AddSubtitleAsync"/>, out of the load again.</summary>
    void RemoveSubtitle(int stream);

    /// <summary>The subtitle stream that is the file's FFmpeg stream <paramref name="ffmpegIndex"/>; null when there is none.</summary>
    int? SubtitleStreamOf(int ffmpegIndex);

    /// <summary>The subtitle tracks of what is loaded now, in the player's order; empty until a file is open.</summary>
    IReadOnlyList<EngineSubtitleTrack> ReadSubtitleTracks();

    /// <summary>Shows subtitle stream <paramref name="stream"/>, counted from 1; 0 shows none. False when it did not take.</summary>
    bool SetSubtitleStream(int stream);

    /// <summary>Shows subtitles this much later (negative: earlier) than their own times say.</summary>
    void SetSubtitleDelay(double seconds);

    /// <summary>Styles text subtitles from now on; image subtitles and styled ASS keep their own look.</summary>
    void SetSubtitleLook(SubtitleAppearance look);

    /// <summary>
    /// Dims subtitles from now on to the percentage <paramref name="brightness"/> has for the dynamic range the picture
    /// goes out in (<see cref="PlaybackSnapshot.SubtitleRange"/>), and again whenever that range changes: text subtitles
    /// in every range, image subtitles while the picture goes out in HDR. Styled ASS keeps its own colours.
    /// </summary>
    void SetSubtitleBrightness(SubtitleBrightness brightness);

    /// <summary>
    /// Raises subtitles at the bottom by <paramref name="fraction"/> of the picture's height, 0 to 0.5, so they clear
    /// controls drawn over it; 0 puts them back.
    /// </summary>
    void SetSubtitleLift(double fraction);

    void Stop();
}
