using System.Text.Json;

namespace Granary.Core.Api.Subtitles;

/// <summary>
/// AI subtitles (Silo's docs/subtitles-api.md). Like Android's SubtitleAiCreateV2Api, remember a lost receipt for
/// the life of the app. A new playhead, player or session does not make it safe to charge the viewer again.
/// </summary>
public sealed class SubtitleAiApi(SiloHttp http)
{
    private const string Root = "api/v2/subtitles/ai/";
    private static readonly SubtitlesJsonContext Json = SubtitlesJsonContext.Default;
    private readonly Lock _gate = new();
    private readonly HashSet<(SubtitleAiViewer, SubtitleAiRequest)> _starting = [];
    private readonly HashSet<(SubtitleAiViewer, SubtitleAiRequest)> _held = [];

    internal Task<SubtitleAiStatus> GetStatusAsync(SubtitleAiViewer viewer, CancellationToken cancellationToken) =>
        http.GetAsAccountProfileAsync(viewer.Server, Root + "status", viewer.AccountId, viewer.ProfileId, Json.SubtitleAiStatus, cancellationToken);

    internal Task<SubtitleAiQuota> GetQuotaAsync(SubtitleAiViewer viewer, CancellationToken cancellationToken) =>
        http.GetAsAccountProfileAsync(viewer.Server, Root + "quota", viewer.AccountId, viewer.ProfileId, Json.SubtitleAiQuota, cancellationToken);

    // Null while an earlier attempt is still in flight, or when it may have started a job.
    internal async Task<SubtitleAiJob?> CreateAsync(SubtitleAiViewer viewer, SubtitleAiRequest request, CancellationToken cancellationToken)
    {
        var key = (viewer, request with { StartPosition = 0 });
        lock (_gate)
        {
            if (_held.Contains(key) || !_starting.Add(key))
            {
                return null;
            }
        }
        bool uncertain = true;
        try
        {
            var answer = await http.SubmitOnceAsync(viewer.Server, Root + "translate", viewer.AccountId, viewer.ProfileId, request,
                Json.SubtitleAiRequest, Json.SubtitleAiResult, cancellationToken).ConfigureAwait(false);
            var job = Checked(answer, request.MediaFileId, request.Kind, request.SourceIndex);
            uncertain = false;
            return job;
        }
        catch (Exception ex) when (ex is ProfileChangedException or SiloApiException { Status: >= 400 and < 500 and not 408 })
        {
            // Refused before it ran. A timeout, server error or malformed receipt cannot say that.
            uncertain = false;
            throw;
        }
        finally
        {
            lock (_gate)
            {
                _starting.Remove(key);
                if (uncertain)
                {
                    _held.Add(key);
                }
            }
        }
    }

    internal bool IsHeld(SubtitleAiViewer viewer, SubtitleAiRequest request)
    {
        lock (_gate)
        {
            return _held.Contains((viewer, request with { StartPosition = 0 }));
        }
    }

    internal void DiscardHeld(SubtitleAiViewer viewer, SubtitleAiRequest request)
    {
        lock (_gate)
        {
            _held.Remove((viewer, request with { StartPosition = 0 }));
        }
    }

    internal async Task<SubtitleAiJob> GetJobAsync(SubtitleAiViewer viewer, SubtitleAiJob previous, CancellationToken cancellationToken)
    {
        var answer = await http.GetAsAccountProfileAsync(viewer.Server, JobPath(previous.Id), viewer.AccountId, viewer.ProfileId,
            Json.SubtitleAiResult, cancellationToken).ConfigureAwait(false);
        return Checked(answer, previous.MediaFileId, previous.Kind, previous.SourceIndex, previous.Id);
    }

    // A 204 acknowledges the request only. Keep reading the job until it says how it ended.
    internal Task CancelAsync(SubtitleAiViewer viewer, string id, CancellationToken cancellationToken) =>
        http.SendAsAccountProfileAsync(HttpMethod.Post, viewer.Server, JobPath(id) + "/cancel", viewer.AccountId, viewer.ProfileId, cancellationToken);

    private static string JobPath(string id) => Root + "jobs/" + SiloHttp.PathSegment(id, nameof(id));

    // The target may be canonicalized by the server. The job, file, kind and source must still be the ones requested.
    private static SubtitleAiJob Checked(SubtitleAiResult result, string file, string kind, int source, string? id = null)
    {
        if (result.Job is not { } job || !IsId(job.Id) || (id is not null && job.Id != id) || job.MediaFileId != file
            || job.Kind != kind || job.SourceIndex != source || !double.IsFinite(job.Progress) || job.Progress is < 0 or > 1
            || job.Status is not ("pending" or "running" or "completed" or "failed" or "cancelled")
            || (job.Status == "completed" && !IsId(job.ResultSubtitleId)))
        {
            throw new JsonException("Invalid subtitle job.");
        }
        return job;
    }

    private static bool IsId(string? value) => value is { Length: > 0 } && value[0] != '0' && value.All(char.IsAsciiDigit);
}
