using Granary.Core.Api.Catalog;
using Granary.Core.Api.Issues;
using Granary.Core.Playback;
using Granary.Core.ViewModels.Issues;

namespace Granary.Core.ViewModels;

// As the web's WatchIssueReport.tsx and VideoPlayer.tsx. Finding out whether to show the entry needs no player
// measurements. Opening the form takes them once, before the server's status read or anything typed in the form.
public sealed partial class PlayerViewModel
{
    internal PlaybackReportSource? ReportSource => !HasLeft && !IsChannel && IsPlaying && MediaInfo.Kind is PlaybackMediaKind.Movie or PlaybackMediaKind.Episode
        ? _playback?.ReportSource
        : null;

    internal ReportProblemRequest? ReportRequest()
    {
        if (ReportSource is not { } source || ContentId is not { Length: > 0 } contentId || _playback is not { } playback
            || _engine.Current is not { IsLoaded: true, HasStarted: true } frame)
        {
            return null;
        }
        // The title's time, including the part before a remux or transcode starts.
        double seconds = frame.Position.TotalSeconds + playback.TimelineOffsetSeconds;
        if (!double.IsFinite(seconds) || seconds >= TimeSpan.MaxValue.TotalSeconds)
        {
            return null;
        }
        long positionMs = (long)Math.Round(Math.Max(0, seconds) * 1000, MidpointRounding.AwayFromZero);
        string kind = MediaInfo.Kind == PlaybackMediaKind.Episode ? CatalogItemTypes.Episode : CatalogItemTypes.Movie;
        string subject = ReportProblemText.PlaybackSubject(kind, MediaInfo, positionMs);
        // As on the web, omit a delay of zero but keep a measured zero drops. An unknown count is -1.
        // Name the engine itself, never a free-form driver string or any part of the stream address.
        long dropped = _engine.ReadStats().DroppedFrames;
        int delay = playback.SubtitleDelayMs;
        var observations = new IssueClientObservations(delay is not 0 and >= -600000 and <= 600000 ? delay : null,
            dropped >= 0 ? dropped : null, "libmpv");
        var snapshot = new ReportPlayback(source.SessionId, source.FileId, positionMs, observations);

        PauseForOverlay();
        return new ReportProblemRequest(kind, contentId, subject, [], null, snapshot);
    }
}
