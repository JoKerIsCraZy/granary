using Granary.Core.Api.Companion;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// Asks the server for the recaps of the title once it plays (the web's <c>useRecapStart.ts</c>): each one once per
/// playback attempt and language, and not one the server holds, writes or cannot write. "Previously on" that is ready in
/// another language than the app's is asked for once more, for its translation; last season only once its group is open.
/// </summary>
internal sealed class RecapStarts(CompanionScope scope, CompanionQuery<CompanionRead> recaps, Action changed)
{
    private readonly HashSet<string> _refused = [];
    private readonly Dictionary<string, int> _accepted = [];

    public void Start()
    {
        if (scope.AttemptId is not { } attempt || recaps.Data is not { } read)
        {
            return;
        }
        Start(attempt, RecapKinds.Previously, read.Previously);
        Start(attempt, RecapKinds.LastSeason, read.LastSeason);
        if (read.Previously is { IsReady: true, Translation: { State: CompanionStates.NotStarted } translation }
            && scope.Claim($"{attempt}:{RecapKinds.Previously}:translation:{translation.Language}"))
        {
            _ = TranslateAsync();
        }
    }

    /// <summary>
    /// A recap asked for that will not be written: the server refused it, or a read after it took the request still says
    /// that nothing was started, so its writer is gone.
    /// </summary>
    public bool IsUnwritable(string kind, RecapSection? section)
    {
        string key = Key(scope.AttemptId, kind, section);
        return _refused.Contains(key)
            || (section is { IsNotStarted: true } && _accepted.TryGetValue(key, out int readsBefore) && recaps.ReadAt > readsBefore);
    }

    private void Start(string attempt, string kind, RecapSection? section)
    {
        string key = Key(attempt, kind, section);
        if (section is { IsNotStarted: true } && scope.Claim(key))
        {
            _ = StartAsync(kind, key);
        }
    }

    private async Task StartAsync(string kind, string key)
    {
        if (await scope.RequestRecapAsync(kind) is not { } isAccepted)
        {
            return;
        }
        if (isAccepted)
        {
            int readsBefore = scope.Reads;
            await recaps.RefreshAsync();
            _accepted[key] = readsBefore;
        }
        else
        {
            _refused.Add(key);
        }
        if (!scope.Lifetime.IsCancellationRequested)
        {
            changed();
        }
    }

    // A refusal is final, and the recap shows as written.
    private async Task TranslateAsync()
    {
        if (await scope.RequestRecapAsync(RecapKinds.Previously) == true)
        {
            await recaps.RefreshAsync();
        }
    }

    private static string Key(string? attempt, string kind, RecapSection? section) => $"{attempt}:{kind}:{section?.Language}";
}
