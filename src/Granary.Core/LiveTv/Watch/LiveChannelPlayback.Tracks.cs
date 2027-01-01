using System.Globalization;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;

namespace Granary.Core.LiveTv.Watch;

// The captions the stream carries, and what a live channel has none of: a length, versions, marked parts, a server session.
public sealed partial class LiveChannelPlayback
{
    private const string StreamPrefix = "stream:";

    private List<SubtitleInventoryItem> _captions = [];
    private bool _wantsCaptions;
    // The captions the viewer picked: found again after another load, or when they were gone for a moment.
    private SubtitleInventoryItem? _picked;
    // The engine starts every load without captions.
    private bool _isNewLoad;

    public event EventHandler<ServerPlaybackStatus>? StatusChanged;

    public event EventHandler<PlaybackNotice>? NoticeRaised;

    public event EventHandler? TracksChanged;

    public ServerPlaybackStatus Status { get; private set; } = new(ServerPlaybackPhase.Preparing);

    public string Title => _source.Title;

    public string Subtitle => _source.Subtitle;

    public PlaybackMediaInfo MediaInfo => new(_source.Title, _source.Subtitle, null);

    public PlaybackPreferences Preferences => _source.Preferences;

    public double TimelineOffsetSeconds => 0;

    /// <summary>0: a live channel has no length.</summary>
    public double? DurationSeconds => 0;

    /// <summary>The viewer has captions on, whether or not the channel has any now.</summary>
    public bool ShowsCaptions => _wantsCaptions;

    public IReadOnlyList<SubtitleInventoryItem> SubtitleTracks => _captions;

    public string? SubtitleTrack { get; private set; }

    public void SelectSubtitle(string? trackId)
    {
        _wantsCaptions = trackId is not null;
        _picked = _captions.FirstOrDefault(c => c.TrackId == trackId);
        ShowCaptions(trackId);
        TracksChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ReadTracks()
    {
        List<SubtitleInventoryItem> captions =
        [
            .. _engine.ReadSubtitleTracks().Where(track => !track.IsExternal).Select((track, index) => new SubtitleInventoryItem
            {
                TrackId = StreamPrefix + track.Stream.ToString(CultureInfo.InvariantCulture),
                CombinedIndex = index,
                Source = SubtitleSources.Embedded,
                Codec = track.Codec,
                Language = track.Language,
                Label = track.Title,
                Forced = track.IsForced,
                Default = track.IsDefault,
                HearingImpaired = track.IsHearingImpaired,
                Delivery = SubtitleDeliveries.Sidecar,
            }),
        ];
        string? wanted = _wantsCaptions ? Wanted(captions)?.TrackId : null;
        bool isChanged = wanted != SubtitleTrack || !captions.SequenceEqual(_captions);
        _captions = captions;
        if (_isNewLoad || wanted != SubtitleTrack)
        {
            _isNewLoad = false;
            ShowCaptions(wanted);
        }
        if (isChanged)
        {
            TracksChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // The ones the viewer picked, else others in their language, else the first.
    private SubtitleInventoryItem? Wanted(List<SubtitleInventoryItem> captions) =>
        captions.FirstOrDefault(c => c.TrackId == _picked?.TrackId && c.Language == _picked.Language)
        ?? captions.FirstOrDefault(c => _picked?.Language is { Length: > 0 } language && c.Language == language)
        ?? captions.FirstOrDefault();

    private void ShowCaptions(string? trackId)
    {
        SubtitleTrack = trackId is not null && _captions.Any(c => c.TrackId == trackId) ? trackId : null;
        _engine.SetSubtitleStream(SubtitleTrack is { } shown ? int.Parse(shown.AsSpan(StreamPrefix.Length), CultureInfo.InvariantCulture) : 0);
    }

    // The list stays as it was until the new load's is read, so the menu does not empty for a moment.
    private void ForgetTracks()
    {
        _isNewLoad = true;
        _tracksAt = double.NegativeInfinity;
    }

    public PlayingEpisode? Episode => null;

    public void SetAutoPlayNext(bool enabled)
    {
    }

    public IReadOnlyList<WatchAudioTrack> AudioTracks => [];

    public int? AudioTrack => null;

    public void SelectAudio(int ordinal)
    {
    }

    public void ShowAddedSubtitle(string storedSubtitleId)
    {
    }

    public SubtitleSyncTracker? SubtitleSync => null;

    public string? SubtitleSyncKey => null;

    event EventHandler<string>? IServerPlayback.SubtitleTimingChanged
    {
        add { }
        remove { }
    }

    event EventHandler<string>? IServerPlayback.SubtitleCuesReloaded
    {
        add { }
        remove { }
    }

    public int SubtitleDelayMs => 0;

    public void SetSubtitleDelay(int milliseconds)
    {
    }

    public IReadOnlyList<PlaybackMarker> Markers => [];

    event EventHandler? IServerPlayback.MarkersChanged
    {
        add { }
        remove { }
    }

    public Task SaveMarkersAsync(IReadOnlyDictionary<string, WatchMarker?> changes, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public IReadOnlyList<PlaybackChapter> Chapters => [];

    event EventHandler? IServerPlayback.ChaptersChanged
    {
        add { }
        remove { }
    }

    public PlayerTrickplay? Trickplay => null;

    event EventHandler? IServerPlayback.TrickplayChanged
    {
        add { }
        remove { }
    }

    public PlaybackStreamInfo? StreamInfo => null;

    public IReadOnlyList<AvailableQuality> Qualities => [];

    public string QualityPreference => "";

    public string? ActiveQuality => null;

    public bool IsBandwidthLimited => false;

    public void SelectQuality(string preference)
    {
    }

    public IReadOnlyList<WatchFileVersion> Versions => [];

    public string? PlayingFileId => null;

    public string? RequestedFileId => null;

    public string? PreferredSubtitleLanguage => null;

    public void SelectVersion(string fileId)
    {
    }

    /// <summary>Always the normal speed for the viewer: what keeps the picture at live is no choice of theirs.</summary>
    public double Speed => 1;

    void IServerPlayback.SetSpeed(double speed)
    {
    }

    public void SetSleepTimerDefault(int minutes)
    {
    }

    /// <summary>None: the live session is not a playback session.</summary>
    public string? SessionId => null;

    public bool CanReachInPlace(double sourceSeconds) => true;

    /// <summary>Nothing: a live channel is moved along behind live (<see cref="GoBehind"/>).</summary>
    public void Seek(double sourceSeconds)
    {
    }

    public PlanChange PlanChange => PlanChange.None;

    event EventHandler? IServerPlayback.PlanChangeChanged
    {
        add { }
        remove { }
    }
}
