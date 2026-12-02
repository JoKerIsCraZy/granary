using Granary.Core.Api.Playback;
using Granary.Core.Texts;

namespace Granary.Core.Playback;

/// <summary>A marked part of the playing file (<see cref="WatchMarkerKinds"/>), <c>[start, end)</c> in source seconds.</summary>
public sealed record PlaybackMarker(string Kind, double StartSeconds, double EndSeconds)
{
    /// <summary>A frame of the part for the seek bar's bubble, when the server has one.</summary>
    public Uri? ThumbnailUrl { get; init; }

    /// <summary>Where the part came from, as the server recorded it for its kind; the skip pill can say so.</summary>
    public MarkerProvenance Provenance { get; init; } = MarkerProvenance.None;

    public bool Contains(double seconds) => seconds >= StartSeconds && seconds < EndSeconds;

    // The picture shows the part, it is not which part it is: a read that only renews its signed address changes nothing.
    // Where it came from is what the pill's line says, so a read that names another source is news.
    public bool Equals(PlaybackMarker? other) =>
        other is not null && Kind == other.Kind && StartSeconds.Equals(other.StartSeconds) && EndSeconds.Equals(other.EndSeconds)
        && Provenance == other.Provenance;

    public override int GetHashCode() => HashCode.Combine(Kind, StartSeconds, EndSeconds);

    /// <summary>The same part, perhaps as the server measured it again: same kind, overlapping ranges.</summary>
    public bool IsSamePart(PlaybackMarker other) =>
        other.Kind == Kind && other.StartSeconds < EndSeconds && StartSeconds < other.EndSeconds;

    /// <summary>
    /// The parts of <paramref name="version"/> the player acts on (docs/api-contract.md, 11.1): the intro from its
    /// single projection, as Android takes it, so a second intro segment is never offered; every recap, credits and
    /// preview segment, or a kind's projection when the server lists no segment of it. A part's picture is its
    /// segment's, resolved against <paramref name="server"/>; where it came from is its kind's projection's, as the web
    /// takes it (<c>watchPageMarkers.ts</c>): the server keeps one origin per kind.
    /// </summary>
    public static IReadOnlyList<PlaybackMarker> Of(WatchFileVersion version, Uri? server = null)
    {
        ArgumentNullException.ThrowIfNull(version);
        var markers = new List<PlaybackMarker>();
        PlaybackMarker FromSegment(WatchMarkerSegment s, WatchMarker? single) =>
            new(s.Kind, s.StartSeconds, s.EndSeconds) { ThumbnailUrl = Picture(s), Provenance = MarkerProvenance.Of(single) };
        Uri? Picture(WatchMarkerSegment segment) => server is null ? null : Api.Images.ArtworkUrl.Resolve(server, segment.ThumbnailUrl);
        var intro = version.Intro is { } projection
            ? new PlaybackMarker(WatchMarkerKinds.Intro, projection.StartSeconds, projection.EndSeconds)
            {
                ThumbnailUrl = version.MarkerSegments.FirstOrDefault(s => s.Kind == WatchMarkerKinds.Intro
                    && s.StartSeconds < projection.EndSeconds && projection.StartSeconds < s.EndSeconds) is { } segment ? Picture(segment) : null,
                Provenance = MarkerProvenance.Of(projection),
            }
            : version.MarkerSegments.Where(s => s.Kind == WatchMarkerKinds.Intro).Select(s => FromSegment(s, null)).FirstOrDefault();
        if (intro is not null)
        {
            markers.Add(intro);
        }
        foreach (var (kind, single) in new[]
        {
            (WatchMarkerKinds.Recap, version.Recap),
            (WatchMarkerKinds.Credits, version.Credits),
            (WatchMarkerKinds.Preview, version.Preview),
        })
        {
            var segments = version.MarkerSegments.Where(s => s.Kind == kind).ToList();
            if (segments.Count > 0)
            {
                markers.AddRange(segments.Select(s => FromSegment(s, single)));
            }
            else if (single is not null)
            {
                markers.Add(new PlaybackMarker(kind, single.StartSeconds, single.EndSeconds) { Provenance = MarkerProvenance.Of(single) });
            }
        }
        return [.. markers.Where(m => m.EndSeconds > m.StartSeconds).OrderBy(m => m.StartSeconds)];
    }
}

/// <summary>The stream that plays as the playback info shows it: the plan, where it comes from, and the files.</summary>
/// <param name="Url">The stream's address on the server (or a node), not the player's loopback.</param>
/// <param name="Requested">The file asked for; another than <paramref name="Playing"/> after an edition fallback.</param>
/// <param name="AudioOrdinal">The audio track that plays, as an ordinal into the file's tracks.</param>
public sealed record PlaybackStreamInfo(
    Api.Playback.PlaybackPlan Plan, Uri Url, Api.Playback.WatchFileVersion? Playing, Api.Playback.WatchFileVersion? Requested, int? AudioOrdinal);

/// <summary>
/// A file that plays from this PC, as the playback info shows it: a download, with what its manifest says of the file.
/// </summary>
/// <param name="FileSize">The media file's length in bytes; 0 when not known.</param>
/// <param name="AudioCodec">The codec of the audio track that plays.</param>
/// <param name="AudioChannels">That track's channels; 0 when not known.</param>
public sealed record PlaybackLocalFile(string? Container, long FileSize, string? VideoCodec, bool Hdr, string? AudioCodec, int AudioChannels);

/// <summary>
/// A chapter of the playing file, in source seconds, with its picture when the server has one and the picture's blur
/// (<paramref name="Thumbhash"/>), shown behind it and in its place while it loads or when there is none.
/// </summary>
public sealed record PlaybackChapter(string Title, double StartSeconds, double EndSeconds, Uri? ThumbnailUrl, string? Thumbhash = null)
{
    public bool Contains(double seconds) => seconds >= StartSeconds && seconds < EndSeconds;
}

/// <summary>The profile's settings for marked parts and what follows the title (docs/api-contract.md, 10.7 and 11.2).</summary>
/// <param name="IntroSkipMode"><c>never</c>, <c>ask</c> or <c>always</c>.</param>
/// <param name="NextUpPromptSeconds">Without a credits marker, the next episode is offered this long before the end; 0 only at the end.</param>
public sealed record MarkerSettings(string IntroSkipMode, bool AutoSkipCredits, bool AutoSkipRecap, bool AutoPlayNext, int NextUpPromptSeconds)
{
    public const string Never = "never";
    public const string Ask = "ask";
    public const string Always = "always";

    public static MarkerSettings Default { get; } = new(Ask, false, false, true, 30);

    /// <summary><c>playback.auto_play_next_preview</c>: the next episode is offered from the preview teaser on, not the credits.</summary>
    public bool AutoPlayNextPreview { get; init; }

    /// <summary><c>playback.show_marker_confidence</c>: the skip pill says how confident the marker's source is.</summary>
    public bool ShowMarkerConfidence { get; init; }

    /// <summary><c>playback.show_marker_source</c>: the skip pill says where the marker came from.</summary>
    public bool ShowMarkerSource { get; init; }

    /// <summary>
    /// Where the next episode is offered, as Silo's web player finds it (resolveAutoplayMarker): from the end back, the
    /// credits, and with <see cref="AutoPlayNextPreview"/> the preview, that run on to the end, taken together; null
    /// when none ends the title. Without a length, the last credits' start.
    /// </summary>
    public double? AutoplayStart(IReadOnlyList<PlaybackMarker> markers, double durationSeconds)
    {
        ArgumentNullException.ThrowIfNull(markers);
        if (durationSeconds <= 0)
        {
            return markers.LastOrDefault(m => m.Kind == Api.Playback.WatchMarkerKinds.Credits)?.StartSeconds;
        }
        double start = durationSeconds;
        foreach (var marker in markers.OrderBy(m => m.StartSeconds).Reverse())
        {
            bool ends = marker.Kind == Api.Playback.WatchMarkerKinds.Credits
                || (AutoPlayNextPreview && marker.Kind == Api.Playback.WatchMarkerKinds.Preview);
            // A second of rounding at the end, but never across a gap of story.
            if (ends && marker.EndSeconds >= start - 1)
            {
                start = Math.Min(start, marker.StartSeconds);
            }
        }
        return start < durationSeconds ? start : null;
    }
}

/// <summary>The pill the player shows over the picture: its label, a confirmation above it, and how far its time has run.</summary>
/// <param name="Progress">0 to 1 for a timed pill, which goes away after 10 s; null for one back with the controls.</param>
public sealed record SkipPrompt(string Label, string? Caption, double? Progress)
{
    /// <summary>
    /// The line above the caption: how confident the marker's source is and where it came from, as far as the profile
    /// asks (<see cref="MarkerProvenance.Line"/>); null for none.
    /// </summary>
    public string? Provenance { get; init; }

    /// <summary>
    /// A skip pill back with the controls after its time ran out: no time of its own, it shows and hides with them,
    /// takes no focus and answers a key only while it has focus (the design's untimed <c>ask</c> offer).
    /// </summary>
    public bool WithControls { get; init; }
}

/// <summary>What the player is doing, as the pills' clocks see it.</summary>
public enum MarkerActivity
{
    Playing,

    /// <summary>Loading or buffering: shorter than 1.5 s it counts as playing, longer as a pause.</summary>
    Stalled,

    /// <summary>Paused, or the pills are covered (the next episode's card): their clocks stand.</summary>
    Paused,
}

/// <summary>
/// What the player offers inside a marked part, as Silo's design for intro skipping lays it down
/// (docs/api-contract.md, 11.2; its 2026-11-23 amendment for recap and credits) and Silo's apps run it:
/// <list type="bullet">
/// <item><c>ask</c>: entering the intro shows "Skip Intro" for 10 s of playing time; skipping seeks to its end and
/// resolves it, the time running out only hides it, so seeking back in offers it again. Until playback leaves the intro
/// it comes back without a timer while the controls show (<see cref="FollowControls"/>).</item>
/// <item><c>always</c>: entering the intro skips it at once and offers "Watch Intro" for 10 s, which seeks back to
/// its start (from before it, nowhere); either way it is resolved.</item>
/// <item>Recap, credits and preview ("Skip Credits") follow the <c>ask</c> rules whatever the intro mode, as Silo's apps
/// time them (silo-apple 69925d9f, silo-android bf1c795d7, silo-roku 9b1bccc): a 10 s pill that skips in one press, hides
/// unresolved when its time runs out and comes back without a timer with the controls; Esc on the timed pill resolves the
/// part. A part pill waits behind the intro's, with its time standing, and starts its full time when it first shows. Parts
/// the profile skips skip themselves once, as Apple's player does.</item>
/// <item>A resolved part is never offered again: picked, turned away, timed out as the undo, or skipped by itself.</item>
/// <item>Where the profile asks, a line above a pill says how confident its marker's source is and where it came from
/// ("20% · Detected", <see cref="MarkerProvenance"/>).</item>
/// </list>
/// A clock starts once playback runs; a pause stops it, a stall only after 1.5 s. A part counts as the one before when
/// the server measures it again (a later read of the markers). Positions are the title's own seconds.
/// </summary>
public sealed class MarkerPrompts
{
    // Silo's apps' current constant for every skip pill (IntroSkipPrompt.promptSeconds, DEFAULT_COUNTDOWN_SECONDS, Roku's
    // PROMPT_MS): 10 s since the amendment, where the design on silo-server's main and the web still say 5.
    private static readonly TimeSpan PromptTime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StallGrace = TimeSpan.FromSeconds(1.5);

    private readonly HashSet<PlaybackMarker> _resolved = [];
    private IReadOnlyList<PlaybackMarker> _markers = [];
    private MarkerSettings _settings = MarkerSettings.Default;

    // The intro prompt that shows: its intro, whether it is the undo of an automatic skip, and how long it has shown.
    private PlaybackMarker? _intro;
    private bool _undo;
    private TimeSpan _shown;
    private bool _clockStarted;

    // The recap's, credits' or preview's timed pill, and its own clock, which stands while the intro's pill covers it.
    private PlaybackMarker? _part;
    private TimeSpan _partShown;
    private bool _partClockStarted;

    private TimeSpan? _lastTick;

    // What the player did since the last tick: it reports changes, not a pause going on, so the time up to a tick is
    // the time of the activity the tick before reported.
    private MarkerActivity _lastActivity = MarkerActivity.Paused;
    private TimeSpan? _stalledSince;

    // A pill whose time ran out: until the viewer leaves its part it comes back only with the controls.
    private PlaybackMarker? _timedOut;
    private PlaybackMarker? _partTimedOut;
    private bool _controlsShown;
    private Shown _showing;

    private enum Shown
    {
        None,
        Intro,
        IntroOffer,
        Part,
        PartOffer,
    }

    public SkipPrompt? Prompt { get; private set; }

    public IReadOnlyList<PlaybackMarker> Markers => _markers;

    /// <summary>
    /// Takes the parts of the file that plays now; what was resolved stays resolved, and a prompt whose part is still
    /// there goes on as it was. Skip Intro and a recap's, credits' or preview's pill go on only while their part, as
    /// measured now, holds <paramref name="position"/>, where playback is now (a seek on its way included): a pick
    /// seeks to its end and must not pass over what is no longer marked. The next update offers it again where it is.
    /// The undo pill goes on regardless, as it only goes back.
    /// </summary>
    public void Reset(IReadOnlyList<PlaybackMarker> markers, MarkerSettings settings, double position)
    {
        ArgumentNullException.ThrowIfNull(markers);
        ArgumentNullException.ThrowIfNull(settings);
        _markers = markers;
        _settings = settings;
        _intro = _intro is { } intro ? markers.FirstOrDefault(m => intro.IsSamePart(m) && (_undo || m.Contains(position))) : null;
        _timedOut = _timedOut is { } timedOut ? markers.FirstOrDefault(m => timedOut.IsSamePart(m) && m.Contains(position)) : null;
        // A part that now skips itself loses its pill too: the next update settles that.
        _part = StillHere(_part, position);
        _partTimedOut = StillHere(_partTimedOut, position);
        ShowPrompt();
    }

    private PlaybackMarker? StillHere(PlaybackMarker? part, double position) =>
        part is not null && _markers.FirstOrDefault(m => part.IsSamePart(m) && m.Contains(position)) is { } same && !SkipsItself(same)
            ? same
            : null;

    /// <summary>Playback cannot go on for now (a reconnect, a new plan): the prompts' clocks stop until the next update.</summary>
    public void Suspend(TimeSpan now) => Tick(MarkerActivity.Paused, now);

    /// <summary>
    /// The player's controls showed or hid: a pill whose time ran out comes back with them, without a timer, while
    /// playback is still in its part, and goes with them (<see cref="SkipPrompt.WithControls"/>).
    /// </summary>
    public void FollowControls(bool shown)
    {
        _controlsShown = shown;
        ShowPrompt();
    }

    /// <summary>Follows the position; answers where to seek when a part skips itself.</summary>
    public double? Update(double position, MarkerActivity activity, TimeSpan now)
    {
        Tick(activity, now);
        double? seek = FollowIntro(position, activity);
        if (FollowPart(position, activity) is { } skip)
        {
            seek = skip;
        }
        ShowPrompt();
        return seek;
    }

    private double? FollowIntro(double position, MarkerActivity activity)
    {
        var intro = _settings.IntroSkipMode is MarkerSettings.Ask or MarkerSettings.Always
            ? _markers.FirstOrDefault(m => m.Kind == WatchMarkerKinds.Intro && m.Contains(position))
            : null;
        if (_intro is { } shown)
        {
            if (_shown >= PromptTime)
            {
                // The undo's time out settles it; an ask prompt only goes away.
                if (_undo)
                {
                    _resolved.Add(shown);
                }
                else
                {
                    _timedOut = shown;
                }
                _intro = null;
            }
            else if (!_undo && intro != shown)
            {
                _intro = null;
            }
        }
        if (intro is null || intro != _timedOut)
        {
            _timedOut = null;
        }
        if (_intro is not null || intro is null || _resolved.Any(intro.IsSamePart) || _timedOut is not null)
        {
            return null;
        }
        _intro = intro;
        _undo = _settings.IntroSkipMode == MarkerSettings.Always;
        _shown = TimeSpan.Zero;
        // A prompt that comes up while playback runs starts its clock at once; one during loading, once it runs.
        _clockStarted = activity == MarkerActivity.Playing;
        return _undo ? intro.EndSeconds : null;
    }

    // The recap's, credits' or preview's pill, on the intro's ask rules. Any other part, or none, takes the time-out's mark
    // away, so a seek from one part straight into another offers that one with its full time.
    private double? FollowPart(double position, MarkerActivity activity)
    {
        var part = _markers.FirstOrDefault(m => m.Kind != WatchMarkerKinds.Intro && m.Contains(position));
        if (_part is { } shown)
        {
            if (_partShown >= PromptTime)
            {
                _partTimedOut = shown;
                _part = null;
            }
            else if (part != shown)
            {
                _part = null;
            }
        }
        if (part is null || part != _partTimedOut)
        {
            _partTimedOut = null;
        }
        if (_part is not null || part is null || _partTimedOut is not null || _resolved.Any(part.IsSamePart))
        {
            return null;
        }
        if (SkipsItself(part))
        {
            // Not under the intro's pill; once that goes, the next update skips it. Passed once, back in it the viewer
            // means to watch it.
            if (_intro is not null)
            {
                return null;
            }
            _resolved.Add(part);
            return part.EndSeconds;
        }
        _part = part;
        _partShown = TimeSpan.Zero;
        _partClockStarted = activity == MarkerActivity.Playing;
        return null;
    }

    /// <summary>
    /// The viewer pressed the pill at <paramref name="position"/>, where playback is now (a seek on its way included):
    /// the pill goes, and the answer is where to seek, or null when nothing shows or the pill no longer fits the
    /// position. A skip pill skips only from inside its part, so a seek out of it that no update has seen yet never makes it
    /// pass over what is not marked; the next update offers it again inside. Watch Intro goes back to the intro's start
    /// only from there on: from before it, playback reaches the intro, which then plays.
    /// </summary>
    public double? Select(double position)
    {
        var showing = _showing;
        Prompt = null;
        _showing = Shown.None;
        switch (showing)
        {
            case Shown.Intro when _intro is { } intro:
                _intro = null;
                if (_undo)
                {
                    _resolved.Add(intro);
                    return position >= intro.StartSeconds ? intro.StartSeconds : null;
                }
                return Skip(intro, position);
            case Shown.IntroOffer when _timedOut is { } expired:
                _timedOut = null;
                return Skip(expired, position);
            case Shown.Part when _part is { } part:
                _part = null;
                return Skip(part, position);
            case Shown.PartOffer when _partTimedOut is { } expired:
                _partTimedOut = null;
                return Skip(expired, position);
            default:
                return null;
        }
    }

    private double? Skip(PlaybackMarker part, double position)
    {
        if (!part.Contains(position))
        {
            return null;
        }
        _resolved.Add(part);
        return part.EndSeconds;
    }

    /// <summary>
    /// The viewer turned the timed pill away (Esc): it goes and its part is not offered again. False when none shows, or
    /// only a pill back with the controls, which claims no Esc.
    /// </summary>
    public bool Dismiss()
    {
        PlaybackMarker? marker;
        switch (_showing)
        {
            case Shown.Intro:
                marker = _intro;
                _intro = null;
                break;
            case Shown.Part:
                marker = _part;
                _part = null;
                break;
            default:
                return false;
        }
        _resolved.Add(marker!);
        Prompt = null;
        _showing = Shown.None;
        return true;
    }

    // A pill's 10 s are playing time: from the first moment playback runs, through the first 1.5 s of a stall. The time
    // since the last tick is counted as what the player was doing then; a part's pill under the intro's counts none of it.
    private void Tick(MarkerActivity activity, TimeSpan now)
    {
        var last = _lastTick ?? now;
        var during = _lastActivity;
        _lastTick = now;
        _lastActivity = activity;
        if (now > last)
        {
            if (_intro is not null)
            {
                Count(ref _shown, ref _clockStarted, during, last, now);
            }
            if (_part is not null && !PartCovered)
            {
                Count(ref _partShown, ref _partClockStarted, during, last, now);
            }
        }
        _stalledSince = activity == MarkerActivity.Stalled ? _stalledSince ?? now : null;
    }

    private void Count(ref TimeSpan shown, ref bool started, MarkerActivity during, TimeSpan last, TimeSpan now)
    {
        if (during == MarkerActivity.Playing)
        {
            started = true;
            shown += now - last;
        }
        else if (during == MarkerActivity.Stalled && started && _stalledSince is { } since && since + StallGrace > last)
        {
            var graceEnd = since + StallGrace;
            shown += (now < graceEnd ? now : graceEnd) - last;
        }
    }

    // The intro's pill, timed or back with the controls, covers a part's: one pill at a time, the intro's first.
    private bool PartCovered => _intro is not null || IntroOffer is not null;

    private bool SkipsItself(PlaybackMarker part) => part.Kind switch
    {
        WatchMarkerKinds.Credits => _settings.AutoSkipCredits,
        WatchMarkerKinds.Recap => _settings.AutoSkipRecap,
        _ => false,
    };

    // The undo pill keeps its intro's line too, as the web's (activeIntro stays the intro just skipped).
    private void ShowPrompt()
    {
        if (_intro is { } intro)
        {
            double progress = Math.Clamp(_shown / PromptTime, 0, 1);
            var prompt = _undo
                ? new SkipPrompt(AppText.Get("introSkip.pill.undo"), AppText.Get("introSkip.pill.undoCaption"), progress)
                : new SkipPrompt(AppText.Get("introSkip.pill.skip"), null, progress);
            Show(Shown.Intro, prompt with { Provenance = LineOf(intro) });
            return;
        }
        if (IntroOffer is { } expired)
        {
            // The same pill without its fill.
            Show(Shown.IntroOffer, new SkipPrompt(AppText.Get("introSkip.pill.skip"), null, null) { Provenance = LineOf(expired), WithControls = true });
            return;
        }
        if (_part is { } part && PartLabel(part.Kind) is { } label)
        {
            Show(Shown.Part, new SkipPrompt(label, null, Math.Clamp(_partShown / PromptTime, 0, 1)) { Provenance = LineOf(part) });
            return;
        }
        if (PartOffer is { } expiredPart && PartLabel(expiredPart.Kind) is { } offerLabel)
        {
            Show(Shown.PartOffer, new SkipPrompt(offerLabel, null, null) { Provenance = LineOf(expiredPart), WithControls = true });
            return;
        }
        Show(Shown.None, null);
    }

    private void Show(Shown showing, SkipPrompt? prompt)
    {
        _showing = showing;
        Prompt = prompt;
    }

    // The ask prompt whose time ran out, back while the controls show; null when none is.
    private PlaybackMarker? IntroOffer =>
        _controlsShown && _settings.IntroSkipMode == MarkerSettings.Ask && _timedOut is { } expired && !_resolved.Any(expired.IsSamePart)
            ? expired
            : null;

    // A part's pill whose time ran out, back while the controls show; null when none is.
    private PlaybackMarker? PartOffer =>
        _controlsShown && _partTimedOut is { } expired && !_resolved.Any(expired.IsSamePart) && !SkipsItself(expired) ? expired : null;

    private static string? PartLabel(string kind) => kind switch
    {
        WatchMarkerKinds.Recap => AppText.Get("marker.skipRecap"),
        WatchMarkerKinds.Credits => AppText.Get("marker.skipCredits"),
        WatchMarkerKinds.Preview => AppText.Get("web.player.skip.preview"),
        _ => null,
    };

    private string? LineOf(PlaybackMarker marker) => marker.Provenance.Line(_settings.ShowMarkerConfidence, _settings.ShowMarkerSource);
}
