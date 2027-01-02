using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Companion;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Realtime;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>The companion's sections, in the order of its tabs.</summary>
public enum CompanionTab
{
    Previously,
    SoFar,
    JustSaid,
    Ask,
}

/// <summary>
/// Silo's Watch Companion in the player (docs/api-contract.md, 9.10), as the web's <c>player/companion</c>: a panel beside the
/// picture with what was just said, recaps of the story and questions about it. It is there when the server offers it to the
/// viewer; the recaps and questions also need the title's library to allow them. Opening it never changes what plays.
/// </summary>
public sealed partial class WatchCompanionViewModel(WatchCompanionApi api, ISessionManager session, IUiDispatcher dispatcher, TimeProvider time,
    RealtimeEvents? events = null) : ObservableObject
{
    private IServerPlayback? _playback;
    private ICompanionPlayer? _player;
    private CompanionViewer? _viewer;
    private string? _serverId;

    // What follows one file of the title; another file is another timeline and starts over.
    private CancellationTokenSource? _lifetime;
    private CompanionFile? _file;
    private CompanionScope? _scope;
    private CompanionQuery<CompanionCapability>? _capability;
    private CompanionQuery<CompanionRead>? _recaps;
    private RecapStarts? _starts;
    private PausePoint? _pause;
    private string? _attempt;
    private bool _hasPlayed;
    private bool _isLibraryOn;
    private bool _isMovie;

    // The place "Just said" is for. It goes back with the playhead: its lines would be ones to come.
    private int _saidAt;
    private CompanionPlayhead _saidPlayhead;
    private CompanionTab _chosen = CompanionTab.JustSaid;
    private CompanionTab? _onScreen;

    /// <summary>The server offers the companion for this title: its button is there.</summary>
    [ObservableProperty]
    public partial bool IsOffered { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial bool IsOpen { get; private set; }

    /// <summary>The player is minimized: the panel waits, and a pause there asks for nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial bool IsCompact { get; set; }

    public bool IsVisible => IsOpen && !IsCompact;

    /// <summary>The section on screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial CompanionTab Tab { get; private set; } = CompanionTab.JustSaid;

    /// <summary>The title's library allows recaps.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreviously), nameof(HasTabs))]
    public partial bool HasRecaps { get; private set; }

    /// <summary>The title's library allows questions.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTabs))]
    public partial bool HasAsk { get; private set; }

    /// <summary>A movie has no earlier episodes.</summary>
    public bool HasPreviously => HasRecaps && !_isMovie;

    /// <summary>With "Just said" alone there is nothing to choose from.</summary>
    public bool HasTabs => HasRecaps || HasAsk;

    public string Title => LabelOf(Tab);

    [ObservableProperty]
    public partial JustSaidViewModel? JustSaid { get; private set; }

    [ObservableProperty]
    public partial PreviouslyViewModel? Previously { get; private set; }

    [ObservableProperty]
    public partial SoFarViewModel? SoFar { get; private set; }

    [ObservableProperty]
    public partial AskViewModel? Ask { get; private set; }

    public static string LabelOf(CompanionTab tab) => AppText.Get(tab switch
    {
        CompanionTab.Previously => "web.player.companion.tabs.previously",
        CompanionTab.SoFar => "web.player.companion.tabs.soFar",
        CompanionTab.Ask => "web.player.companion.tabs.ask",
        _ => "web.player.companion.tabs.justSaid",
    });

    /// <summary>Follows <paramref name="playback"/> until <see cref="Stop"/>, while its viewer stays the one signed in.</summary>
    internal void Follow(IServerPlayback playback, ICompanionPlayer player)
    {
        Stop();
        if (session.State != SessionState.Ready || session.ActiveServer is not { } server
            || session.Account?.Id is not { Length: > 0 } account || session.ProfileId is not { Length: > 0 } profile)
        {
            return;
        }
        _playback = playback;
        _player = player;
        _serverId = server.Id;
        _viewer = new CompanionViewer(server.BaseUri, account, profile);
        session.Changed += OnViewerChanged;
        playback.TracksChanged += OnTracksChanged;
        playback.StatusChanged += OnStatusChanged;
        playback.PauseChanged += OnPauseChanged;
        playback.ReportAccepted += OnReportAccepted;
        if (events is not null)
        {
            events.AccessChanged += OnAccessChanged;
        }
        TakeFile();
    }

    internal void Stop()
    {
        if (_playback is not { } playback)
        {
            return;
        }
        session.Changed -= OnViewerChanged;
        playback.TracksChanged -= OnTracksChanged;
        playback.StatusChanged -= OnStatusChanged;
        playback.PauseChanged -= OnPauseChanged;
        playback.ReportAccepted -= OnReportAccepted;
        if (events is not null)
        {
            events.AccessChanged -= OnAccessChanged;
        }
        _playback = null;
        _player = null;
        _viewer = null;
        _chosen = CompanionTab.JustSaid;
        ResetFile();
    }

    /// <summary>The player moved, ended or went on: what the panel tells of things to come goes.</summary>
    internal void FollowPlayer()
    {
        if (_player is not { } player || _pause is not { } pause)
        {
            return;
        }
        if (player.IsEnded)
        {
            pause.End();
        }
        if (IsCompact || player.IsRoomWaiting)
        {
            pause.Suspend();
        }
        if (player.IsInRoom)
        {
            pause.Moved(player.Position);
            _saidPlayhead = _saidPlayhead.Moved(player.Position, _saidAt, out bool isBehind);
            TakeSaid(isBehind);
        }
        Ask?.Follow();
    }

    /// <summary>The viewer sought to <paramref name="seconds"/>.</summary>
    internal void Sought(double seconds) => Sought(seconds, isReplay: false);

    /// <summary>What the viewer may do in the Watch Party changed.</summary>
    internal void FollowRoom()
    {
        JustSaid?.Update();
        SoFar?.Update();
        Ask?.Refresh();
        FollowPlayer();
    }

    [RelayCommand]
    private void Toggle()
    {
        if (IsOpen)
        {
            Close();
            return;
        }
        if (!IsOffered)
        {
            return;
        }
        SetSaid();
        // A first read that failed left the panel with "Just said" alone.
        if (_recaps is { HasFailed: true } recaps)
        {
            _ = recaps.RefreshAsync();
        }
        IsOpen = true;
        ShowSection();
    }

    [RelayCommand]
    private void Close()
    {
        IsOpen = false;
        ShowSection();
    }

    [RelayCommand]
    private void Select(CompanionTab tab)
    {
        if (tab == CompanionTab.JustSaid && _chosen != CompanionTab.JustSaid)
        {
            SetSaid();
        }
        _chosen = tab;
        ShowSection();
    }

    partial void OnIsCompactChanged(bool value)
    {
        ShowSection();
        FollowPlayer();
        StartRecaps();
    }

    private bool OwnsPlayback => _viewer is { } viewer && session.State == SessionState.Ready
        && session.ActiveServer is { } server && server.Id == _serverId && server.BaseUri == viewer.Server
        && session.Account?.Id == viewer.AccountId && session.ProfileId == viewer.ProfileId;

    private void OnViewerChanged(object? sender, EventArgs e)
    {
        if (_playback is { } playback && !OwnsPlayback)
        {
            dispatcher.Post(() =>
            {
                if (_playback == playback)
                {
                    Stop();
                }
            });
        }
    }

    private void OnAccessChanged(object? sender, EventArgs e) => dispatcher.Post(DropTexts);

    /// <summary>
    /// What the account may see changed: recaps, lines and answers may quote an episode the viewer may no longer open. All of
    /// it goes and is read again, so a read the server refuses now leaves none of it (the web's
    /// <c>resetWatchCompanionText</c>). An open panel stays open.
    /// </summary>
    internal void DropTexts()
    {
        Ask?.Withdraw();
        JustSaid?.Reset(_onScreen == CompanionTab.JustSaid);
        // A read on its way asked for the access before, so its answer goes too.
        _recaps?.Clear();
        SoFar?.Reset();
        Previously?.Reset();
        ReadRecaps();
    }

    private void OnStatusChanged(object? sender, ServerPlaybackStatus status)
    {
        if (sender != _playback)
        {
            return;
        }
        if (status.Phase is ServerPlaybackPhase.Failed or ServerPlaybackPhase.Ended)
        {
            Stop();
            return;
        }
        TakeFile();
    }

    private void OnTracksChanged(object? sender, EventArgs e)
    {
        if (sender == _playback)
        {
            TakeFile();
            if (_onScreen == CompanionTab.JustSaid)
            {
                ShowSaid();
            }
        }
    }

    private void OnPauseChanged(object? sender, PlaybackPause pause)
    {
        if (sender != _playback || _player is not { } player)
        {
            return;
        }
        if (!pause.IsPaused)
        {
            _pause?.End();
        }
        else if (!IsCompact && !player.IsRoomWaiting && !player.IsEnded)
        {
            _pause?.Begin(pause.Number, player.Position);
        }
    }

    private void OnReportAccepted(object? sender, AcceptedReport report)
    {
        if (sender != _playback || report.SessionId != _playback?.SessionId)
        {
            return;
        }
        if (report.IsPaused)
        {
            _pause?.Accept(report);
        }
        else if (!_hasPlayed)
        {
            _hasPlayed = true;
            StartRecaps();
        }
    }

    private void TakeFile()
    {
        if (_playback is not { } playback || _player is not { } player || _viewer is not { } viewer)
        {
            return;
        }
        var file = player.ContentId is { Length: > 0 } content && playback.PlayingFileId is { Length: > 0 } id ? new CompanionFile(content, id) : null;
        string? attempt = playback.AttemptId;
        if (_scope is { } scope && file == _file)
        {
            TakeAttempt(scope, attempt);
            return;
        }
        ResetFile();
        // A download and a channel have no attempt, and so no companion.
        if (file is not null && attempt is not null && OwnsPlayback)
        {
            Begin(playback, player, viewer, file, attempt);
        }
    }

    // A new attempt plays the same file (another quality, a restart): what was asked in the name of the one before is over.
    private void TakeAttempt(CompanionScope scope, string? attempt)
    {
        scope.AttemptId = attempt;
        if (attempt is null || attempt == _attempt)
        {
            return;
        }
        _attempt = attempt;
        _hasPlayed = false;
        Ask?.Clear();
        SoFar?.OnRead();
        Previously?.Update();
    }

    private void Begin(IServerPlayback playback, ICompanionPlayer player, CompanionViewer viewer, CompanionFile file, string attempt)
    {
        _lifetime = new CancellationTokenSource();
        _file = file;
        _attempt = attempt;
        var scope = new CompanionScope(api, viewer, file, time, _lifetime.Token) { AttemptId = attempt };
        _scope = scope;
        _capability = scope.Capability(OnCapability);
        _recaps = scope.Recaps(OnRecaps);
        _starts = new RecapStarts(scope, _recaps, ShowRecaps);
        _pause = new PausePoint(time, _lifetime.Token, OnPausePoint);
        var version = playback.Versions.FirstOrDefault(v => v.FileId == file.FileId);
        bool isSplitFilm = version?.IsMultiPart == true;
        JustSaid = new JustSaidViewModel(scope, player, (to, line) => Seek(to, line));
        Previously = new PreviouslyViewModel(scope, _recaps, _starts);
        SoFar = new SoFarViewModel(scope, player, isSplitFilm, (to, line) => Seek(to, line));
        Ask = new AskViewModel(scope, player, playback, isSplitFilm && version!.PresentationPartIndex > 1, Seek);
        _ = _capability.RefreshAsync();
    }

    private void ResetFile()
    {
        _lifetime?.Cancel();
        _lifetime?.Dispose();
        _lifetime = null;
        _file = null;
        _scope = null;
        _capability = null;
        _recaps = null;
        _starts = null;
        _pause = null;
        _attempt = null;
        _hasPlayed = false;
        _isLibraryOn = false;
        _isMovie = false;
        _onScreen = null;
        IsOpen = false;
        IsOffered = false;
        HasRecaps = false;
        HasAsk = false;
        JustSaid = null;
        Previously = null;
        SoFar = null;
        Ask = null;
        Tab = CompanionTab.JustSaid;
    }

    private void OnCapability()
    {
        if (_capability?.Data is not { IsAvailable: true })
        {
            return;
        }
        IsOffered = true;
        ReadRecaps();
    }

    // Recaps and questions both wait for the read: the library may be off for them, and the server would refuse what is asked there.
    private void ReadRecaps()
    {
        if (_capability?.Data is { IsAvailable: true } capability && (capability.Recaps || capability.Ask))
        {
            _ = _recaps!.RefreshAsync();
        }
    }

    // The last answer decides: a later read that fails leaves the sections as they were.
    private void OnRecaps()
    {
        if (_recaps is { HasFailed: false, Data: { } read })
        {
            _isLibraryOn = !read.IsOff;
            if (read.IsMovie != _isMovie)
            {
                _isMovie = read.IsMovie;
                OnPropertyChanged(nameof(HasPreviously));
            }
        }
        HasRecaps = _isLibraryOn && _capability?.Data?.Recaps == true;
        HasAsk = _isLibraryOn && _capability?.Data?.Ask == true;
        Ask?.Take(_isMovie);
        if (HasRecaps)
        {
            SoFar?.Take(_pause?.Point);
        }
        else
        {
            SoFar?.Stop();
        }
        StartRecaps();
        ShowRecaps();
        ShowSection();
    }

    private void ShowRecaps() => Previously?.Update();

    private void OnPausePoint()
    {
        if (HasRecaps)
        {
            SoFar?.Take(_pause?.Point);
        }
    }

    private void StartRecaps()
    {
        if (HasRecaps && _hasPlayed && !IsCompact)
        {
            _starts?.Start();
        }
    }

    private bool Seek(double to, double? line)
    {
        if (_player?.Replay(to, line ?? to) != true)
        {
            return false;
        }
        Sought(to, isReplay: true);
        return true;
    }

    private void Sought(double to, bool isReplay)
    {
        if (_pause is not { } pause)
        {
            return;
        }
        pause.Sought(to, isReplay);
        _saidPlayhead = _saidPlayhead.Sought(to, isReplay, _saidAt, out bool isBehind);
        TakeSaid(isBehind);
        Ask?.Sought(to);
    }

    private void SetSaid()
    {
        _saidAt = (int)Math.Floor(Math.Max(0, _player?.Position ?? 0));
        _saidPlayhead = new CompanionPlayhead(_saidAt);
        SoFar?.Open(_saidAt);
    }

    private void TakeSaid(bool isBehind)
    {
        if (!isBehind)
        {
            return;
        }
        _saidAt = (int)Math.Floor(Math.Max(0, _saidPlayhead.Seen));
        SoFar?.Open(_saidAt);
        if (_onScreen == CompanionTab.JustSaid)
        {
            ShowSaid();
        }
    }

    private void ShowSaid() => JustSaid?.Show(_saidAt, SubtitleLanguage);

    // The language of the subtitles on screen; without any the server takes the profile's.
    private string? SubtitleLanguage => _playback?.SubtitleTrack is { } track
        ? TrackLanguages.Tag(_playback.SubtitleTracks.FirstOrDefault(t => t.TrackId == track)?.Language)
        : null;

    // Only the section on screen reads; a tab that is gone gives way to "Just said".
    private void ShowSection()
    {
        Tab = _chosen switch
        {
            CompanionTab.Previously when !HasPreviously => CompanionTab.JustSaid,
            CompanionTab.SoFar when !HasRecaps => CompanionTab.JustSaid,
            CompanionTab.Ask when !HasAsk => CompanionTab.JustSaid,
            _ => _chosen,
        };
        CompanionTab? next = IsVisible ? Tab : null;
        if (next == _onScreen)
        {
            if (next == CompanionTab.JustSaid)
            {
                ShowSaid();
            }
            return;
        }
        var before = _onScreen;
        _onScreen = next;
        Hide(before);
        switch (next)
        {
            case CompanionTab.JustSaid:
                ShowSaid();
                break;
            case CompanionTab.Previously:
                Previously?.Show();
                break;
            case CompanionTab.SoFar:
                SoFar?.Show();
                break;
            case CompanionTab.Ask:
                Ask?.Show(true);
                break;
        }
    }

    private void Hide(CompanionTab? tab)
    {
        switch (tab)
        {
            case CompanionTab.JustSaid:
                JustSaid?.Hide();
                break;
            case CompanionTab.Previously:
                Previously?.Hide();
                break;
            case CompanionTab.SoFar:
                SoFar?.Hide();
                break;
            case CompanionTab.Ask:
                Ask?.Show(false);
                break;
        }
    }
}
