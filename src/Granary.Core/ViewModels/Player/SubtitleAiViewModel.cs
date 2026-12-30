using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Subtitles;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;

namespace Granary.Core.ViewModels.Player;

/// <summary>
/// The web player's SubtitleTranslateModal. As in Android's AiTranslateSheet, the player owns the job while the
/// dialog opens and closes. Only the server file, playback session and viewer that started it may take its result.
/// </summary>
public sealed partial class SubtitleAiViewModel(SubtitleAiApi api, ISessionManager session, IUiDispatcher dispatcher, TimeProvider time)
    : ObservableObject
{
    private IServerPlayback? _playback;
    private Func<double>? _position;
    private Action<PlaybackNotice>? _notify;
    private SubtitleAiViewer? _viewer;
    private string? _serverId;
    private string? _sessionId;
    private string? _fileId;
    private CancellationTokenSource? _lifetime;
    private SubtitleAiStatus? _status;
    private SubtitleAiQuota? _quota;
    private int _quotaRead;
    private bool _readingQuota;
    private IReadOnlyList<SubtitleAiSource> _subtitles = [];
    private IReadOnlyList<SubtitleAiSource> _audio = [];

    [ObservableProperty]
    public partial bool IsAvailable { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial bool IsCompact { get; set; }

    // The mini view and the docked bar hide the panel without losing its choices or stopping the job.
    // Only the visible panel takes the player's keys, focus and controller.
    public bool IsVisible => IsOpen && !IsCompact;

    partial void OnIsCompactChanged(bool value) => CheckSubmission();

    [ObservableProperty]
    public partial string MenuLabel { get; private set; } = "";

    [ObservableProperty]
    public partial bool HasModes { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(SourceLabel), nameof(TargetLabel), nameof(Note), nameof(SubmitLabel))]
    [NotifyPropertyChangedFor(nameof(ShowsTarget), nameof(QuotaText), nameof(QuotaExhausted))]
    public partial bool FromAudio { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<SubtitleAiSource> Sources { get; private set; } = [];

    [ObservableProperty]
    public partial SubtitleAiSource? Source { get; set; }

    public IReadOnlyList<SettingChoice> Languages { get; } =
        [.. AddSubtitlesViewModel.CommonLanguages.Select(code => new SettingChoice(code, TrackText.LanguageName(code)))
            .OrderBy(c => c.Label, StringComparer.CurrentCulture)];

    [ObservableProperty]
    public partial SettingChoice? Target { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    public partial bool CanSubmit { get; private set; }

    public string Title => FromAudio ? AppText.Get("web.subtitles.translate.titleGenerate") : AppText.Get("web.subtitles.translate.titleTranslate");

    public string SourceLabel => FromAudio ? AppText.Get("web.subtitles.translate.audioTrack") : AppText.Get("web.subtitles.translate.translateFrom");

    public string TargetLabel => FromAudio ? AppText.Get("web.subtitles.translate.subtitleLanguage") : AppText.Get("web.subtitles.translate.translateTo");

    public string SubmitLabel => FromAudio ? AppText.Get("web.subtitles.translate.generate") : AppText.Get("web.subtitles.translate.translate");

    public bool ShowsTarget => !FromAudio || _status?.Enabled == true;

    // The web's noteSubtitles promises live cues and a pause. This player follows the saved track.
    public string Note => !FromAudio ? AppText.Get("granary.player.aiSubtitles.note")
        : ShowsTarget ? AppText.Get("web.subtitles.translate.noteAudioTranslate") : AppText.Get("web.subtitles.translate.noteAudio");

    public bool QuotaExhausted => FromAudio && _quota is { Limited: true, Remaining: <= 0 };

    public string QuotaText
    {
        get
        {
            if (!FromAudio || _quota is not { Limited: true } quota)
            {
                return "";
            }
            string period = quota.Period switch
            {
                "day" => AppText.Get("web.subtitles.quotaWindow.day", ("hours", 24)),
                "week" => AppText.Get("web.subtitles.quotaWindow.week", ("days", 7)),
                "month" => AppText.Get("web.subtitles.quotaWindow.month", ("days", 30)),
                _ => quota.Period,
            };
            return QuotaExhausted
                ? AppText.Get("web.subtitles.translate.quotaExhausted", ("limit", quota.Limit), ("limit_text", quota.Limit), ("period", period))
                : AppText.Get("web.subtitles.translate.quotaRemaining", ("limit", quota.Limit), ("limit_text", quota.Limit),
                    ("remaining", quota.Remaining), ("period", period));
        }
    }

    internal void Follow(IServerPlayback playback, Func<double> position, Action<PlaybackNotice> notify)
    {
        Stop();
        if (session.State != SessionState.Ready || session.ActiveServer is not { } server
            || session.Account?.Id is not { Length: > 0 } account || session.ProfileId is not { Length: > 0 } profile)
        {
            return;
        }
        _playback = playback;
        _position = position;
        _notify = notify;
        _serverId = server.Id;
        _viewer = new SubtitleAiViewer(server.BaseUri, account, profile);
        session.Changed += OnViewerChanged;
        playback.TracksChanged += OnTracksChanged;
        playback.StatusChanged += OnStatusChanged;
        TakeFile(playback);
    }

    internal void Stop()
    {
        if (_playback is { } playback)
        {
            session.Changed -= OnViewerChanged;
            playback.TracksChanged -= OnTracksChanged;
            playback.StatusChanged -= OnStatusChanged;
            _playback = null;
            _viewer = null;
            _position = null;
            _notify = null;
            ResetFile();
        }
    }

    private bool OwnsPlayback => _viewer is { } viewer && session.State == SessionState.Ready
        && session.ActiveServer is { } server && server.Id == _serverId && server.BaseUri == viewer.Server
        && session.Account?.Id == viewer.AccountId && session.ProfileId == viewer.ProfileId;

    private bool Current(CancellationToken token) => Follows(token) && _playback!.PlayingFileId == _fileId && _playback.SessionId == _sessionId;

    // A job's reads go on while only the file or session differs: a version change names the other file before the server has
    // started it, and this one again when it does not. A change that takes place cancels the token (TakeFile).
    private bool Follows(CancellationToken token) => !token.IsCancellationRequested && OwnsPlayback
        && _playback is { Status.Phase: not (ServerPlaybackPhase.Failed or ServerPlaybackPhase.Ended) };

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

    private void OnStatusChanged(object? sender, ServerPlaybackStatus status)
    {
        if (sender == _playback && status.Phase is ServerPlaybackPhase.Failed or ServerPlaybackPhase.Ended)
        {
            Stop();
        }
    }

    private void OnTracksChanged(object? sender, EventArgs e)
    {
        if (sender == _playback && _playback is { } playback)
        {
            TakeFile(playback);
        }
    }

    private void TakeFile(IServerPlayback playback)
    {
        if (_sessionId != playback.SessionId || _fileId != playback.PlayingFileId)
        {
            ResetFile();
            if (playback.PlayingFileId is not { Length: > 0 } file || playback.SessionId is not { Length: > 0 } id || !OwnsPlayback)
            {
                return;
            }
            _fileId = file;
            _sessionId = id;
            _lifetime = new CancellationTokenSource();
            _ = ReadStatusAsync(_viewer!, _lifetime.Token);
        }
        else if (_status is not null)
        {
            TakeSources(playback, _status);
        }
    }

    private void ResetFile()
    {
        _lifetime?.Cancel();
        _lifetime?.Dispose();
        _lifetime = null;
        _fileId = _sessionId = null;
        _status = null;
        Close();
        _subtitles = _audio = Sources = [];
        Source = null;
        Target = null;
        IsAvailable = HasModes = FromAudio = false;
        MenuLabel = "";
        ResetJob();
    }

    // A server that is busy or away for a moment is asked again a few times. An older server or a refusal leaves the menu as
    // it was.
    private async Task ReadStatusAsync(SubtitleAiViewer viewer, CancellationToken token)
    {
        for (int failures = 0; Current(token);)
        {
            try
            {
                if (failures > 0)
                {
                    await Task.Delay(PollInterval * (1 << failures), time, token);
                }
                var status = await api.GetStatusAsync(viewer, token);
                if (Current(token))
                {
                    _status = status;
                    TakeSources(_playback!, status);
                }
                return;
            }
            catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
            {
                if (!PlaybackProgress.IsTransient(ex) || ++failures > MaxFailures)
                {
                    return;
                }
            }
        }
    }

    private void TakeSources(IServerPlayback playback, SubtitleAiStatus status)
    {
        _subtitles = status.Enabled ? SubtitleAiSource.Subtitles(playback.SubtitleTracks) : [];
        _audio = status.TranscribeEnabled ? SubtitleAiSource.Audio(playback.AudioTracks) : [];
        HasModes = _subtitles.Count > 0 && _audio.Count > 0;
        IsAvailable = _subtitles.Count > 0 || _audio.Count > 0 || IsBusy;
        MenuLabel = _subtitles.Count > 0 ? AppText.Get("web.subtitles.menu.translateWithAi") : AppText.Get("web.subtitles.menu.generateWithAi");
        CloseOnOldSources();
    }

    // The chosen ordinal may now name another track. Reopen on the new list. A running job keeps the panel; its end asks again.
    private void CloseOnOldSources()
    {
        if (IsOpen && !IsBusy && !Sources.SequenceEqual(FromAudio ? _audio : _subtitles))
        {
            Close();
        }
    }

    public Task OpenAsync()
    {
        if (!IsAvailable || _lifetime is not { } lifetime || !Current(lifetime.Token))
        {
            return Task.CompletedTask;
        }
        if (!IsBusy)
        {
            FromAudio = _subtitles.Count == 0;
            ChooseSource();
            string? language = TrackLanguages.Key(_playback!.PreferredSubtitleLanguage);
            Target = Languages.FirstOrDefault(l => l.Value == language) ?? Languages.First(l => l.Value == "en");
        }
        IsOpen = true;
        CheckSubmission();
        return _audio.Count > 0 ? RefreshQuotaAsync(_viewer!, lifetime.Token) : Task.CompletedTask;
    }

    [RelayCommand]
    private void Close()
    {
        IsOpen = false;
        _quotaRead++;
        SetQuota(null, reading: false);
    }

    private async Task RefreshQuotaAsync(SubtitleAiViewer viewer, CancellationToken token)
    {
        int read = ++_quotaRead;
        SetQuota(null, reading: true);
        SubtitleAiQuota? quota = null;
        try
        {
            quota = await api.GetQuotaAsync(viewer, token);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            // The quota is a hint. The server still enforces the limit.
        }
        if (read == _quotaRead && Current(token))
        {
            SetQuota(quota, reading: false);
        }
    }

    private void SetQuota(SubtitleAiQuota? quota, bool reading)
    {
        _quota = quota;
        _readingQuota = reading;
        OnPropertyChanged(nameof(QuotaText));
        OnPropertyChanged(nameof(QuotaExhausted));
        CheckSubmission();
    }

    partial void OnFromAudioChanged(bool value) => ChooseSource();

    private void ChooseSource()
    {
        Sources = FromAudio ? _audio : _subtitles;
        Source = FromAudio
            ? Sources.FirstOrDefault(s => s.Index == _playback?.AudioTrack)
                ?? Sources.FirstOrDefault(s => _playback?.AudioTracks[s.Index].Default == true) ?? Sources.FirstOrDefault()
            : Sources.FirstOrDefault();
        CheckSubmission();
    }

    partial void OnSourceChanged(SubtitleAiSource? value) => SelectionChanged();

    partial void OnTargetChanged(SettingChoice? value) => SelectionChanged();

    private void SelectionChanged()
    {
        if (!IsBusy)
        {
            Error = StatusText = "";
            CheckSubmission();
        }
    }
}
