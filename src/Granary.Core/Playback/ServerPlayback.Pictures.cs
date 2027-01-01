using System.Text.Json;
using Granary.Core.Api.Images;
using Granary.Core.Api.Playback;

namespace Granary.Core.Playback;

// The chapters of the playing file (docs/api-contract.md, 11.3) and the pictures the server takes of them and of the marked
// parts. It takes them once a file plays, so one nobody watched before starts without: the read after the first frame
// brings those made by then, and the control lane each later one, as the web player's WatchPage.tsx takes them.
public sealed partial class ServerPlayback
{
    // By file: what was read or sent since the watch detail the title started with.
    private readonly Dictionary<string, IReadOnlyList<WatchChapter>> _readChapters = [];

    public event EventHandler? ChaptersChanged;

    // The server's list: mpv reads none through remux or transcode routes (11.3).
    public IReadOnlyList<PlaybackChapter> Chapters => PlayingVersion is { } version && _context is { } context
        ? [.. ChaptersOf(version).Where(c => c.EndSeconds > c.StartSeconds).OrderBy(c => c.StartSeconds)
            .Select(c => new PlaybackChapter(c.Title, c.StartSeconds, c.EndSeconds, ArtworkUrl.Resolve(context.Server.BaseUri, c.ThumbnailUrl),
                c.ThumbnailThumbhash))]
        : [];

    private IReadOnlyList<WatchChapter> ChaptersOf(WatchFileVersion version) => _readChapters.GetValueOrDefault(version.FileId) ?? version.Chapters;

    // A read of the playing file. A picture already here stays as it is: its signed address is another with every read, and
    // one sent while the read was on its way is not in it.
    private void TakeChapters(WatchFileVersion read)
    {
        if (PlayingVersion is not { } version || version.FileId != read.FileId)
        {
            return;
        }
        var known = ChaptersOf(version);
        KeepChapters(version, [.. read.Chapters.Select(chapter =>
            known.FirstOrDefault(k => k.Index == chapter.Index && k.StartSeconds.Equals(chapter.StartSeconds)) is { ThumbnailUrl: not null } had
                ? chapter with { ThumbnailUrl = had.ThumbnailUrl, ThumbnailThumbhash = had.ThumbnailThumbhash }
                : chapter)]);
    }

    private void KeepChapters(WatchFileVersion version, IReadOnlyList<WatchChapter> chapters)
    {
        var before = Chapters;
        _readChapters[version.FileId] = chapters;
        if (!before.SequenceEqual(Chapters))
        {
            ChaptersChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnChapterPicture(JsonElement payload)
    {
        if (PictureOfPlayingFile(payload) is not var (version, url) || !payload.TryGetProperty("chapter_index", out var value)
            || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int index))
        {
            return;
        }
        string? thumbhash = Text(payload, "thumbnail_thumbhash");
        KeepChapters(version, [.. ChaptersOf(version).Select(chapter =>
            chapter.Index == index ? chapter with { ThumbnailUrl = url, ThumbnailThumbhash = thumbhash } : chapter)]);
    }

    private void OnMarkerPicture(JsonElement payload)
    {
        if (PictureOfPlayingFile(payload) is not var (version, url) || Text(payload, "kind") is not { } kind
            || Seconds(payload, "start_seconds") is not { } start || Seconds(payload, "end_seconds") is not { } end)
        {
            return;
        }
        // The intro is the kind's projection, which the segment in the picture may overlap rather than equal (PlaybackMarker.Of).
        var part = new PlaybackMarker(kind, start, end);
        var markers = Markers;
        if (!markers.Any(part.IsSamePart))
        {
            return;
        }
        var picture = ArtworkUrl.Resolve(_context!.Server.BaseUri, url);
        _readMarkers = (version.FileId, [.. markers.Select(m => part.IsSamePart(m) ? m with { ThumbnailUrl = picture } : m)]);
        MarkersChanged?.Invoke(this, EventArgs.Empty);
    }

    // The playing file and the picture's address, when the event is about that file and the address can be shown.
    private (WatchFileVersion Version, string Url)? PictureOfPlayingFile(JsonElement payload) =>
        _context is { } context && PlayingVersion is { } version && Id(payload, "file_id") == version.FileId
        && Text(payload, "thumbnail_url") is { } url && ArtworkUrl.Resolve(context.Server.BaseUri, url) is not null
            ? (version, url)
            : null;

    private static string? Text(JsonElement payload, string name) =>
        payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double? Seconds(JsonElement payload, string name) =>
        payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double seconds)
        && double.IsFinite(seconds) ? seconds : null;
}
