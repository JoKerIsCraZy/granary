using Granary.Core.Abstractions;

namespace Granary.Core.LiveTv;

/// <summary>What the events stream says of Live TV.</summary>
/// <param name="LineupRevision">The profile's channels as they are now; null when the server does not say, which counts as another.</param>
/// <param name="IsSchedule">The programs may have changed too, also under the same revision.</param>
public sealed record LiveTvChange(string? LineupRevision, bool IsSchedule);

/// <summary>A live session of the viewer's is over on the server, with why (<c>TvEndReasons</c>).</summary>
public sealed record LiveSessionEnd(string SessionId, string Reason);

/// <summary>
/// Tells Live TV's pages that the profile's channels or their programs changed: raised on the UI thread for the <c>tv</c>
/// channel's <c>tv.guide_changed</c>, <c>tv.collections_changed</c> and the snapshot each connection starts with
/// (docs/api-contract.md, 12).
/// </summary>
public sealed class LiveTvChanges(IUiDispatcher dispatcher)
{
    public event EventHandler<LiveTvChange>? Changed;

    /// <summary>The server ended a live session (<c>tv.session_ended</c>); raised on the UI thread.</summary>
    public event EventHandler<LiveSessionEnd>? SessionEnded;

    public void Report(LiveTvChange change) => dispatcher.Post(() => Changed?.Invoke(this, change));

    public void ReportEnd(LiveSessionEnd end) => dispatcher.Post(() => SessionEnded?.Invoke(this, end));
}
