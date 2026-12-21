using Granary.Core.Api.Playback;

namespace Granary.Core.Playback;

/// <summary>
/// A shuffle plays the parts of a movie or split episode in order. As Android's PlaybackParts.kt, keep the same
/// presentation and edition, and prefer the resolution that played when several files cover one part.
/// </summary>
internal static class ShuffleParts
{
    internal static WatchFileVersion? First(IReadOnlyList<WatchFileVersion> files, WatchFileVersion selected) =>
        Parts(files, selected).FirstOrDefault();

    internal static WatchFileVersion? Next(IServerPlayback playback) =>
        playback.Versions.FirstOrDefault(v => v.FileId == playback.PlayingFileId) is { } current
            ? Parts(playback.Versions, current).FirstOrDefault(v => v.PresentationPartIndex > current.PresentationPartIndex)
            : null;

    private static IEnumerable<WatchFileVersion> Parts(IReadOnlyList<WatchFileVersion> files, WatchFileVersion selected) =>
        selected.PresentationKind is "multipart_movie" or "split_episode"
            ? files.Where(v => v.PresentationKind == selected.PresentationKind && v.PresentationGroupKey == selected.PresentationGroupKey
                    && v.EditionKey == selected.EditionKey && v.FileId.Length > 0)
                .OrderBy(v => v.PresentationPartIndex)
                .ThenByDescending(v => v.Resolution == selected.Resolution)
                .ThenByDescending(v => v.FileId == selected.FileId)
            : [];
}
