using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using static Granary.Core.ViewModels.Admin.AdminInsightRow;

namespace Granary.Core.ViewModels.Admin;

public sealed record ProblemDetail(string Label, string Value);

public sealed partial class AdminInsightsViewModel
{
    private CancellationTokenSource? _sessionRead;
    private int _sessionIndex = -1;

    [ObservableProperty]
    public partial IReadOnlyList<ProblemDetail> Details { get; private set; } = [];

    [ObservableProperty]
    public partial string SessionTitle { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsSessionLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSessionError))]
    public partial string SessionError { get; private set; } = "";

    public bool HasSessionError => SessionError.Length > 0;

    public bool HasPreviousSession => _sessionIndex > 0;

    public bool HasNextSession => _sessionIndex >= 0 && _sessionIndex + 1 < Problems.Count;

    [RelayCommand]
    private Task PreviousSessionAsync() => HasPreviousSession ? OpenSessionAsync(Problems[_sessionIndex - 1]) : Task.CompletedTask;

    [RelayCommand]
    private Task NextSessionAsync() => HasNextSession ? OpenSessionAsync(Problems[_sessionIndex + 1]) : Task.CompletedTask;

    [RelayCommand]
    private Task RetrySessionAsync() => _sessionIndex >= 0 ? OpenSessionAsync(Problems[_sessionIndex]) : Task.CompletedTask;

    public void CloseSession()
    {
        _sessionRead?.Cancel();
        _sessionRead?.Dispose();
        _sessionRead = null;
        _sessionIndex = -1;
        Details = [];
        SessionTitle = "";
        SessionError = "";
        IsSessionLoading = false;
    }

    public async Task OpenSessionAsync(AdminInsightRow row)
    {
        if (_run is null || _actor is not { } actor || !StillActive(actor, _run.Token)
            || !HasReport || IsLoading || string.IsNullOrEmpty(row.SessionId) || !Problems.Contains(row))
        {
            return;
        }
        CloseSession();
        _sessionIndex = Problems.TakeWhile(item => item != row).Count();
        OnPropertyChanged(nameof(HasPreviousSession));
        OnPropertyChanged(nameof(HasNextSession));
        SessionTitle = Join(row.Title, row.Subtitle);
        IsSessionLoading = true;
        _sessionRead = CancellationTokenSource.CreateLinkedTokenSource(_run.Token);
        var token = _sessionRead.Token;
        try
        {
            var entry = await api.SessionAsync(actor, row.SessionId, token);
            if (StillActive(actor, token))
            {
                if (entry.SessionId != row.SessionId)
                {
                    SessionError = AppText.Get("web.admin.history.detail.notFound");
                    return;
                }
                Details = SessionDetails(row, entry);
            }
        }
        catch (Exception ex)
        {
            if (!StillActive(actor, token))
            {
                return;
            }
            if (ex is ProfileChangedException or SiloApiException { Status: 401 or 403 })
            {
                Denied();
                return;
            }
            SessionError = ex is SiloApiException { Status: 404 } ? AppText.Get("web.admin.history.detail.notFound")
                : AppText.Get("web.admin.history.detail.loadFailed");
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsSessionLoading = false;
            }
        }
    }

    private IReadOnlyList<ProblemDetail> SessionDetails(AdminInsightRow row, AdminProblemSession entry)
    {
        List<ProblemDetail> details = [];
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value) && value != AdminText.None)
            {
                details.Add(new(label, value));
            }
        }
        Add(row.Kind, row.Evidence);
        Add(AppText.Get("web.admin.history.detail.field.account"), entry.Username);
        Add(AppText.Get("web.admin.history.detail.field.profile"), entry.ProfileName);
        Add(AppText.Get("web.admin.history.detail.field.client"), Join(AdminText.Client(entry.ClientName, entry.ClientVersion, entry.ClientBuild),
            entry.DevicePlatform));
        Add(AppText.Get("web.admin.history.detail.field.library"), entry.LibraryName);
        Add(AppText.Get("web.admin.history.detail.field.started"), Timestamp(entry.StartedAt, _reportZone));
        Add(AppText.Get("web.admin.history.detail.field.ended"), Timestamp(entry.EndedAt, _reportZone));
        Add(AppText.Get("web.admin.history.detail.field.watched"), Duration(entry.PlayedSeconds));
        Add(AppText.Get("web.admin.history.detail.field.paused"), Duration(entry.PausedSeconds));
        Add(AppText.Get("web.admin.history.detail.field.endPosition"), Duration(entry.EndPositionSeconds));
        Add(AppText.Get("web.admin.history.detail.field.endReason"), entry.EndReason switch
        {
            "aborted" => AppText.Get("web.admin.history.endReason.aborted"),
            "expired" => AppText.Get("web.admin.history.endReason.expired"),
            "replaced" => AppText.Get("web.admin.history.endReason.replaced"),
            "stopped" => AppText.Get("web.admin.history.endReason.stopped"),
            "terminated" => AppText.Get("web.admin.history.endReason.terminated"),
            _ => entry.EndReason,
        });
        Add(AppText.Get("web.admin.history.column.method"), Join(row.Method,
            AdminText.IsSiloDirect(entry.MediaTransport) ? AppText.Get("web.player.routeBadge.siloDirect") : null));
        Add(AppText.Get("web.admin.history.detail.column.source"), Join(entry.SourceContainer, entry.SourceVideoCodec,
            entry.SourceResolution, entry.SourceAudioCodec));
        Add(AppText.Get("web.admin.history.detail.column.delivered"), Join(entry.OutputContainer, entry.TargetVideoCodec,
            entry.TargetResolution, entry.TargetAudioCodec));
        Add(AppText.Get("web.admin.history.detail.row.video"), Decision(entry.VideoDecision));
        Add(AppText.Get("web.admin.history.detail.row.audio"), Decision(entry.AudioDecision));
        Add(AppText.Get("web.admin.history.detail.section.reasons"), string.Join(", ", (entry.AdaptationReasons ?? []).Select(ReasonLabel)));
        Add(AppText.Get("web.admin.history.detail.field.sessionId"), entry.SessionId);
        return details;
    }

    private static string? Decision(string? method) => string.IsNullOrEmpty(method) ? null : AdminPlayMethod.Label(method);
}
