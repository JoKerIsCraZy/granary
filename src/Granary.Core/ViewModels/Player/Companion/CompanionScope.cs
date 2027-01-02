using Granary.Core.Api.Companion;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>The file that plays, as the companion asks about it: for whom, in which playback attempt, and until when.</summary>
internal sealed class CompanionScope(WatchCompanionApi api, CompanionViewer viewer, CompanionFile file, TimeProvider time, CancellationToken lifetime)
{
    private readonly HashSet<string> _claimed = [];

    /// <summary>The playback attempt requests go out in; null while another is being started.</summary>
    public string? AttemptId { get; set; }

    public string FileId => file.FileId;

    /// <summary>How many reads have answered: it tells an answer from before a request from one after it.</summary>
    public int Reads { get; private set; }

    public TimeProvider Time => time;

    /// <summary>Ends with the file, the title or the viewer.</summary>
    public CancellationToken Lifetime => lifetime;

    /// <summary>True the first time <paramref name="request"/> is named: what costs the server work is asked for once.</summary>
    public bool Claim(string request) => _claimed.Add(request);

    public CompanionQuery<CompanionCapability> Capability(Action changed) =>
        Query(token => api.GetCapabilityAsync(viewer, token), _ => false, changed);

    public CompanionQuery<DialogueLines> Lines(int at, string? language, Action changed) =>
        Query(token => api.GetLinesAsync(viewer, file, at, language, token), lines => lines.State == CompanionStates.Preparing, changed);

    public CompanionQuery<CompanionRead> Recaps(Action changed, bool opensLastSeason = false, int? at = null, bool isOriginal = false)
    {
        var query = new RecapQuery(AppText.Language.Tag, opensLastSeason, at, isOriginal);
        return Query(token => api.GetRecapsAsync(viewer, file, query, token), recaps => recaps.IsPreparing, changed);
    }

    public Task<EarlierEpisodesPage> EarlierAsync(string? cursor, CancellationToken token) =>
        CompanionRetry.RunAsync(ct => api.GetEarlierAsync(viewer, file, cursor, ct), time, token);

    /// <summary>
    /// Has the server write a recap, or translate the one it holds. False when it refused, which is final; null when the
    /// title has gone, or no attempt plays.
    /// </summary>
    public async Task<bool?> RequestRecapAsync(string kind, int? at = null)
    {
        if (AttemptId is not { } attempt)
        {
            return null;
        }
        var request = new RecapRequest(file.FileId, kind, attempt, AppText.Language.Tag, at);
        try
        {
            await CompanionRetry.RunAsync(token => api.RequestRecapAsync(viewer, file.ContentId, request, token), time, lifetime);
            return lifetime.IsCancellationRequested ? null : true;
        }
        catch (Exception ex) when (CompanionRetry.IsExpected(ex))
        {
            return lifetime.IsCancellationRequested ? null : false;
        }
    }

    /// <summary>Sends a question once: nothing here repeats what the server may have been paid for.</summary>
    public Task<AskResponse> AskAsync(string attempt, double at, string question, CancellationToken token) =>
        api.AskAsync(viewer, file.ContentId, new AskRequest(file.FileId, attempt, at, question), token);

    private CompanionQuery<T> Query<T>(Func<CancellationToken, Task<T>> fetch, Func<T, bool> isPreparing, Action changed)
        where T : class =>
        new(fetch, isPreparing, changed, () => ++Reads, time, lifetime);
}
