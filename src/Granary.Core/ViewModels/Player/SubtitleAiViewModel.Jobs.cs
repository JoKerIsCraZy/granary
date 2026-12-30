using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Subtitles;
using Granary.Core.Playback;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player;

// Follow the persisted job, as Android does. Closing the panel leaves the poll running. A different file, session
// or viewer stops it, including a request in flight. None of those actions cancels a server job.
public sealed partial class SubtitleAiViewModel
{
    private const int MaxFailures = 3;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1.5);
    private SubtitleAiJob? _job;

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial bool IsStarting { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelJobCommand))]
    public partial bool CanCancelJob { get; private set; }

    [ObservableProperty]
    public partial double Progress { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    [ObservableProperty]
    public partial bool HasHeldRequest { get; private set; }

    [ObservableProperty]
    public partial bool CanResumePolling { get; private set; }

    private void ResetJob()
    {
        _job = null;
        IsBusy = IsStarting = CanCancelJob = CanResumePolling = HasHeldRequest = false;
        IsAvailable = _subtitles.Count > 0 || _audio.Count > 0;
        Progress = 0;
        Error = StatusText = "";
    }

    private SubtitleAiRequest? Request()
    {
        if (_fileId is not { } file || Source is not { } source || !(FromAudio ? _audio : _subtitles).Contains(source)
            || (ShowsTarget && (Target is null || !Languages.Contains(Target))))
        {
            return null;
        }
        bool plain = FromAudio && (!ShowsTarget || source.Language == Target?.Value);
        string kind = !FromAudio ? "translate" : plain ? "transcribe" : "transcribe_translate";
        double position = _position!();
        return new SubtitleAiRequest(file, kind, source.Index, source.Language, plain ? "" : Target!.Value,
            double.IsFinite(position) && position > 0 ? position : 0);
    }

    private void CheckSubmission()
    {
        bool ready = IsVisible && !IsBusy && _lifetime is { } lifetime && Current(lifetime.Token);
        var request = ready ? Request() : null;
        bool held = request is not null && api.IsHeld(_viewer!, request);
        if (held || HasHeldRequest)
        {
            HasHeldRequest = held;
            Error = held ? AppText.Get("granary.player.aiSubtitles.held") : "";
        }
        CanSubmit = request is not null && !held && !QuotaExhausted && !(FromAudio && _readingQuota);
    }

    [RelayCommand]
    private void DiscardHeld()
    {
        if (HasHeldRequest && _viewer is { } viewer && Request() is { } request)
        {
            api.DiscardHeld(viewer, request);
            CheckSubmission();
        }
    }

    [RelayCommand(CanExecute = nameof(CanSubmit), AllowConcurrentExecutions = true)]
    private async Task SubmitAsync()
    {
        if (!CanSubmit || _viewer is not { } viewer || _lifetime is not { } lifetime || !Current(lifetime.Token) || Request() is not { } request)
        {
            return;
        }
        var token = lifetime.Token;
        ResetJob();
        IsStarting = IsBusy = true;
        StatusText = AppText.Get("web.subtitles.translate.starting");
        CanSubmit = false;
        SubtitleAiJob? job;
        try
        {
            job = await api.CreateAsync(viewer, request, token);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            if (Follows(token))
            {
                if (ex is SiloApiException { Status: 429 } && _audio.Count > 0 && IsOpen)
                {
                    await RefreshQuotaAsync(viewer, token);
                }
                if (Follows(token))
                {
                    Fail(ex switch
                    {
                        JsonException => AppText.Get("web.subtitles.translate.invalidJob"),
                        SiloApiException { Problem.Detail: { Length: > 0 } detail } => detail,
                        SiloApiException => FromAudio ? AppText.Get("web.subtitles.translate.generationFailed")
                            : AppText.Get("web.subtitles.translate.translationFailed"),
                        _ => LibraryErrors.Describe(ex),
                    });
                }
            }
            return;
        }
        if (!Follows(token))
        {
            return;
        }
        if (job is null)
        {
            Fail(AppText.Get("granary.player.aiSubtitles.held"));
            return;
        }
        IsStarting = false;
        // During a version change the next read takes it, once its file plays again.
        _job = job;
        if (!Current(token) || TakeJob(job, reused: true))
        {
            CanCancelJob = true;
            await PollAsync(viewer, token);
        }
    }

    // A few temporary failures are common on a long job. After that, Retry reads this job again, never creates one.
    private async Task PollAsync(SubtitleAiViewer viewer, CancellationToken token)
    {
        int failures = 0;
        while (Follows(token) && _job is { } previous)
        {
            try
            {
                await Task.Delay(PollInterval * (1 << failures), time, token);
                if (!Current(token))
                {
                    continue;
                }
                var job = await api.GetJobAsync(viewer, previous, token);
                if (!Current(token))
                {
                    continue;
                }
                if (!TakeJob(job, reused: false))
                {
                    return;
                }
                failures = 0;
            }
            catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
            {
                if (!Follows(token))
                {
                    return;
                }
                if (ex is JsonException or HttpRequestException { HttpRequestError: HttpRequestError.InvalidResponse })
                {
                    CanResumePolling = true;
                    ShowError(AppText.Get("web.subtitles.translate.invalidJob"));
                    return;
                }
                if (ex is ProfileChangedException or SiloApiException { Status: 401 or 403 or 404 })
                {
                    Fail(LibraryErrors.Describe(ex));
                    return;
                }
                if (++failures > MaxFailures)
                {
                    CanResumePolling = true;
                    ShowError(LibraryErrors.Describe(ex));
                    return;
                }
            }
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ResumePollingAsync()
    {
        if (CanResumePolling && _viewer is { } viewer && _lifetime is { } lifetime && Current(lifetime.Token))
        {
            CanResumePolling = false;
            Error = "";
            await PollAsync(viewer, lifetime.Token);
        }
    }

    // True while the job needs another read. A completed receipt already has the stored id.
    private bool TakeJob(SubtitleAiJob job, bool reused)
    {
        switch (job.Status)
        {
            case "completed":
                ResetJob();
                Close();
                _playback!.ShowAddedSubtitle(job.ResultSubtitleId!);
                _notify?.Invoke(new PlaybackNotice(Title, reused ? AppText.Get("web.subtitles.translate.alreadyCreated")
                    : AppText.Get("granary.player.aiSubtitles.ready")));
                return false;
            case "cancelled":
                ResetJob();
                CloseOnOldSources();
                CheckSubmission();
                StatusText = AppText.Get("web.requests.status.cancelled");
                RefreshAudioQuota();
                return false;
            case "failed":
                Fail(!string.IsNullOrWhiteSpace(job.ErrorMessage) ? job.ErrorMessage : AppText.Get("web.player.subtitles.processingFailed"));
                RefreshAudioQuota();
                return false;
            default:
                _job = job;
                Progress = Math.Floor(job.Progress * 100);
                string percent = AppText.Get("web.subtitles.sync.percent", ("percent", Progress));
                string message = !string.IsNullOrWhiteSpace(job.ProgressMessage) ? job.ProgressMessage : AppText.Get("web.subtitles.translate.underway");
                StatusText = percent + " — " + message;
                return true;
        }
    }

    // Even a cancelled transcription can use a slot if work had started.
    private void RefreshAudioQuota()
    {
        if (FromAudio && IsOpen && _viewer is { } viewer && _lifetime is { } lifetime && Current(lifetime.Token))
        {
            _ = RefreshQuotaAsync(viewer, lifetime.Token);
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelJob), AllowConcurrentExecutions = true)]
    private async Task CancelJobAsync()
    {
        if (!CanCancelJob || _job is not { } job || _viewer is not { } viewer || _lifetime is not { } lifetime || !Current(lifetime.Token))
        {
            return;
        }
        CanCancelJob = false;
        var token = lifetime.Token;
        try
        {
            await api.CancelAsync(viewer, job.Id, token);
            if (Current(token) && _job?.Id == job.Id && CanResumePolling)
            {
                await ResumePollingAsync();
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            if (Current(token) && _job?.Id == job.Id)
            {
                CanCancelJob = true;
                ShowError(LibraryErrors.Describe(ex));
            }
        }
    }

    private void Fail(string message)
    {
        ResetJob();
        CloseOnOldSources();
        CheckSubmission();
        ShowError(HasHeldRequest ? AppText.Get("granary.player.aiSubtitles.held") : message);
    }

    private void ShowError(string message)
    {
        Error = message;
        if (!IsOpen)
        {
            _notify?.Invoke(new PlaybackNotice(Title, message, IsWarning: true));
        }
    }
}
