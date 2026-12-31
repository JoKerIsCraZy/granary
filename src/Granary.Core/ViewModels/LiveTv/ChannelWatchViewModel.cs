using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.Auth;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Granary.Core.Servers;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// The player as a TV set (the web's <c>pages/tv/TVWatch.tsx</c>): the channel the viewer is on, what it shows and what follows,
/// where channel up and down go, and what is said while there is no picture. The picture itself is a library title's playback for
/// a scheduled channel and a session's stream for a live one; the player shows either.
/// </summary>
/// <remarks>Used on the UI thread. One lasts from opening a channel until the player is left, across every change of channel.</remarks>
public sealed partial class ChannelWatchViewModel : ObservableObject, IDisposable
{
    /// <summary>How often the times on screen move on.</summary>
    internal static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    /// <summary>A second that took this long was the PC asleep: what the channel plays has moved on.</summary>
    private static readonly TimeSpan AsleepFor = TimeSpan.FromSeconds(60);

    private readonly ISessionManager _session;
    private readonly LiveTvApi _api;
    private readonly LiveTvFeature _feature;
    private readonly LiveTvChanges _changes;
    private readonly LiveTvClock _clock;
    private readonly LiveTvTimeZone _timeZone;
    private readonly LiveTvScreenLogos _screenLogos;
    private readonly LastTvChannel _lastChannel;
    private readonly LiveTvChoices _choices;
    private readonly PlaybackPreferencesReader _preferencesReader;
    private readonly IChannelParts _parts;
    private readonly PlaybackStops _stops;
    private readonly ServerRecovery _recovery;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILogger<ChannelWatchViewModel> _logger;
    private readonly CancellationTokenSource _closing = new();
    private readonly WatchTimer _tick;
    private readonly WatchTimer _remember;
    private readonly WatchTimer _startWait;
    private readonly WatchTimer _keysRest;
    private IChannelPlayer? _player;
    private Uri _server = new("http://localhost/");
    private string _profileId = "";
    private ChannelTuner? _tuner;
    private ChannelLineup? _lineup;
    private ILiveSessionServer? _sessionServer;
    private LiveSessionController? _sessions;
    private Task<PlaybackPreferences>? _preferences;
    private string? _lineupRevision;
    private DateTimeOffset _tickedAt;
    private bool _isClosed;

    // The channel is the one kept from last time, not one the viewer picked: gone, the first one takes its place.
    private bool _isRestored;

    public ChannelWatchViewModel(ISessionManager session, LiveTvApi api, LiveTvFeature feature, LiveTvChanges changes, LiveTvClock clock,
        LiveTvTimeZone timeZone, LiveTvScreenLogos screenLogos, LastTvChannel lastChannel, LiveTvChoices choices, PlaybackPreferencesReader preferences,
        IChannelParts parts, PlaybackStops stops, ServerRecovery recovery, IUiDispatcher dispatcher, TimeProvider time, ILogger<ChannelWatchViewModel> logger)
    {
        _session = session;
        _api = api;
        _feature = feature;
        _changes = changes;
        _clock = clock;
        _timeZone = timeZone;
        _screenLogos = screenLogos;
        _lastChannel = lastChannel;
        _choices = choices;
        _preferencesReader = preferences;
        _parts = parts;
        _stops = stops;
        _recovery = recovery;
        _dispatcher = dispatcher;
        _time = time;
        _logger = logger;
        _tick = new WatchTimer(time, dispatcher);
        _remember = new WatchTimer(time, dispatcher);
        _startWait = new WatchTimer(time, dispatcher);
        _keysRest = new WatchTimer(time, dispatcher);
        Cover = Tuning;
    }

    /// <summary>The channel the viewer is on; empty until one is found.</summary>
    public string ChannelId { get; private set; } = "";

    /// <summary>It plays through a live session: the timeline is a channel's, not a file's.</summary>
    [ObservableProperty]
    public partial bool IsLive { get; private set; }

    private DateTimeOffset Now => _time.GetUtcNow();

    /// <summary>Watches <paramref name="channelId"/>, or the channel watched last; the page closes when there is none to watch.</summary>
    public async void Open(string? channelId, IChannelPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        _player = player;
        if (_session is not { ActiveServer: { } server, ProfileId: { } profile })
        {
            player.Close();
            return;
        }
        _server = server.BaseUri;
        _profileId = profile;
        _preferences = _preferencesReader.ReadOrKeptAsync(_server, _closing.Token);
        _sessionServer = _parts.Sessions(_server, profile, async () => (await _preferences).MaxBitrateKbps);
        _sessions = new LiveSessionController(_sessionServer, _dispatcher, _time);
        _tuner = new ChannelTuner(TuneAsync, static ex => ex is SiloApiException { Status: 404 }, OnTuneFailed, _dispatcher, _time);
        _lineup = new ChannelLineup(_api, _server, _dispatcher, _time, ex => _logger.LogWarning(ex, "Could not read the channels beside the one on screen"));
        _sessions.Changed += OnSessionChanged;
        _tuner.Changed += OnTuned;
        _lineup.Changed += OnLineupChanged;
        _changes.Changed += OnGuideChanged;
        _changes.SessionEnded += OnSessionEnded;
        _recovery.Recovered += OnServerBack;
        _timeZone.PropertyChanged += OnTimeZoneChanged;
        _screenLogos.PropertyChanged += OnScreenLogosChanged;
        _tickedAt = Now;
        _tick.Set(TickInterval, Tick);
        _ = _timeZone.RefreshAsync(_closing.Token);
        _ = _screenLogos.RefreshAsync(_closing.Token);
        try
        {
            if (!_feature.IsKnown)
            {
                await _feature.RefreshAsync(cancellationToken: _closing.Token);
            }
            if (_feature is { IsKnown: true, IsAvailable: false })
            {
                Close();
                return;
            }
            if (channelId is null && !_isClosed)
            {
                channelId = await _lastChannel.ReadAsync(_closing.Token);
                if (_isClosed)
                {
                    return;
                }
                _isRestored = channelId is not null;
                channelId ??= (await _api.ListChannelsAtAsync(_server, 0, 1, _closing.Token)).Items.FirstOrDefault()?.Id;
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ProfileChangedException || LibraryErrors.IsExpected(ex))
        {
            _logger.LogWarning(ex, "Could not find a channel to watch");
        }
        if (channelId is null)
        {
            // Live TV's page says why.
            Close();
        }
        else if (!_isClosed)
        {
            GoTo(channelId, Arrival.Picked);
        }
    }

    public void Dispose()
    {
        if (_isClosed)
        {
            return;
        }
        _isClosed = true;
        _changes.Changed -= OnGuideChanged;
        _changes.SessionEnded -= OnSessionEnded;
        _recovery.Recovered -= OnServerBack;
        _timeZone.PropertyChanged -= OnTimeZoneChanged;
        _screenLogos.PropertyChanged -= OnScreenLogosChanged;
        foreach (var timer in new[] { _tick, _remember, _startWait, _keysRest })
        {
            timer.Dispose();
        }
        CloseList();
        LetGoOfPicture();
        _tuner?.Dispose();
        _lineup?.Dispose();
        if (_sessions is not null)
        {
            _sessions.Changed -= OnSessionChanged;
            _sessions.Dispose();
            _stops.Track(_sessionServer!.Stopping);
        }
        _closing.Cancel();
        _closing.Dispose();
    }

    private void Close()
    {
        if (!_isClosed)
        {
            _player?.Close();
        }
    }

    // How the viewer came to a channel.
    private enum Arrival
    {
        /// <summary>Opened, or picked from a list.</summary>
        Picked,

        /// <summary>With channel up or down.</summary>
        Stepped,

        /// <summary>Back from one that did not start.</summary>
        Returned,
    }

    /// <summary>Goes to a channel picked outside the player: in the guide, while this one plays as the bar.</summary>
    public void Pick(string channelId) => GoTo(channelId, Arrival.Picked);

    private void GoTo(string channelId, Arrival by)
    {
        if (_isClosed || channelId == ChannelId)
        {
            return;
        }
        if (by == Arrival.Picked)
        {
            _steps.Clear();
            ForgetRefusedStep();
        }
        _arrival = by;
        CloseList();
        StopPicture();
        _remember.Clear();
        _failure = null;
        _failures = 0;
        _startWait.Clear();
        _onNow = null;
        _arrivalShownUntil = null;
        ChannelId = channelId;
        Channel = Known(channelId);
        _lineup!.From(_refusedStep is { } step && step.From == channelId ? step.To : channelId);
        // Presses that waited for the lineup go on from here, and a refusal goes back: only the channel the viewer ends on is tuned.
        if (channelId != ChannelId)
        {
            return;
        }
        _tuner!.Start(channelId);
        if (channelId == ChannelId)
        {
            ReadOnNow();
            Refresh();
        }
    }

    private async Task<TvTune> TuneAsync(string channelId, CancellationToken cancellationToken)
    {
        var tune = await _api.TuneAsync(_server, channelId, cancellationToken);
        _clock.Note(tune.ServerTime);
        NoteLineup(tune.LineupRevision);
        return tune;
    }

    private void OnTuneFailed(Exception error) => _logger.LogWarning(error, "Could not ask what the channel plays");

    private void OnTuned(object? sender, ChannelTune state)
    {
        if (_isClosed)
        {
            return;
        }
        switch (state)
        {
            case ChannelTune.Tuning or ChannelTune.Failed:
                _sessions!.Unsettled(state.ChannelId);
                break;
            case ChannelTune.Live:
                _sessions!.Watch(state.ChannelId);
                break;
            default:
                _sessions!.Leave();
                break;
        }
        // A refusal the session already knew may have sent the viewer back to another channel.
        if (state != _tuner!.State)
        {
            return;
        }
        if (state is ChannelTune.OnAir or ChannelTune.Live)
        {
            _isRestored = false;
            _pictureOn ??= state is ChannelTune.OnAir ? ChannelId : null;
            Remember();
        }
        IsLive = state is ChannelTune.Live;
        FollowProgram();
        FollowLive();
        if (Tuned is { } program && !Holds(program.Id))
        {
            ReadOnNow();
        }
        if (state is ChannelTune.NotFound && FallBack())
        {
            return;
        }
        Refresh();
    }

    // The kept channel left the profile's lineup: the first one takes its place, once it is known.
    private bool FallBack()
    {
        if (!_isRestored || _tuner!.State is not ChannelTune.NotFound || _lineup!.First is not { } first || first.Id == ChannelId)
        {
            return false;
        }
        _isRestored = false;
        GoTo(first.Id, Arrival.Picked);
        return true;
    }

    // The channel the viewer stays on is where Live TV goes on next time.
    private void Remember()
    {
        if (!_remember.IsWaiting && _remembered != ChannelId)
        {
            string channelId = ChannelId;
            _remember.Set(DwellTime, () =>
            {
                _remembered = channelId;
                _ = _lastChannel.SaveAsync(channelId, CancellationToken.None);
            });
        }
    }

    private void NoteLineup(string? revision)
    {
        if (revision is null || revision == _lineupRevision)
        {
            return;
        }
        bool isNews = _lineupRevision is not null;
        _lineupRevision = revision;
        if (isNews)
        {
            _lineup?.ReadAgain();
        }
    }

    private void OnGuideChanged(object? sender, LiveTvChange change)
    {
        if (ChannelId.Length == 0)
        {
            return;
        }
        bool isLineup = change.LineupRevision is null || change.LineupRevision != _lineupRevision;
        if (isLineup)
        {
            _lineupRevision = change.LineupRevision;
            _lineup!.ReadAgain();
        }
        if (isLineup || change.IsSchedule)
        {
            _tuner!.ScheduleMayHaveChanged(isLineup);
            ReadOnNow();
        }
    }

    private void OnSessionEnded(object? sender, LiveSessionEnd end) => _sessions!.SessionEnded(end.SessionId, end.Reason);

    // Raised on any thread.
    private void OnServerBack(object? sender, EventArgs e) => _dispatcher.Post(LookAgain);

    private void OnTimeZoneChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Refresh();

    // The server is back, or the PC woke up: what is on may be another program by now.
    private void LookAgain()
    {
        if (!_isClosed && ChannelId.Length > 0)
        {
            _sessions!.NetworkBack();
            _tuner!.Verify();
            ReadOnNow();
        }
    }

    private void Tick()
    {
        var now = Now;
        bool slept = now - _tickedAt > AsleepFor;
        _tickedAt = now;
        _tick.Set(TickInterval, Tick);
        if (slept)
        {
            LookAgain();
        }
        else if (IsRunningOut)
        {
            ReadOnNow();
        }
        FollowClock();
        Refresh();
    }
}
