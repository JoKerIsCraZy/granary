using Granary.Core.Api.Playback;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player;

/// <summary>
/// One row of the player's audio menu, as Silo's web player draws it (AudioTrackMenu): the track's name, and under it what
/// tells it from another in the same language, with a chip on the file's default.
/// </summary>
/// <param name="Ordinal">The track's place in its file's audio tracks; what a pick passes on.</param>
/// <param name="Meta">"DD+ Atmos · 5.1 · English".</param>
public sealed record AudioTrackOption(int Ordinal, string Title, string Meta, bool IsDefault, bool IsSelected)
{
    /// <summary>For screen readers: the row as one sentence, the chip in its own word.</summary>
    public string AccessibleName =>
        string.Join(", ", new[] { Title, Meta, IsDefault ? AppText.Get("web.player.audioMenu.defaultBadge") : "" }.Where(part => part.Length > 0));

    /// <summary>The menu for <paramref name="tracks"/>, with the row of <paramref name="selected"/> checked.</summary>
    public static IReadOnlyList<AudioTrackOption> For(IReadOnlyList<WatchAudioTrack> tracks, int? selected)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        return [.. tracks.Select((track, ordinal) =>
        {
            string title = TrackText.AudioTitle(track, ordinal + 1);
            return new AudioTrackOption(ordinal, title, TrackText.AudioMeta(track, title), track.Default, ordinal == selected);
        })];
    }

    /// <summary>"English 5.1", which the audio button says of the track that plays; empty while none does.</summary>
    public static string ButtonLabel(IReadOnlyList<WatchAudioTrack> tracks, int? selected)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        return selected is { } ordinal && ordinal >= 0 && ordinal < tracks.Count
            ? $"{TrackText.LanguageName(tracks[ordinal].Language)} {TrackText.Channels(tracks[ordinal].Channels)}".Trim()
            : "";
    }
}
