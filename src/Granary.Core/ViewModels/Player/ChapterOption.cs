using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Playback;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player;

/// <summary>
/// A row of the Chapters menu, which stays while what it shows changes: a new film's pictures come one by one while its menu
/// may be open, and a row replaced under the focus would pass it on to the next one.
/// </summary>
public sealed partial class ChapterRow(ChapterOption option) : ObservableObject
{
    [ObservableProperty]
    public partial ChapterOption Option { get; internal set; } = option;
}

/// <summary>
/// What a row of the web player's Chapters menu shows: the picture over its blur (<paramref name="Thumbhash"/>), the title and where it
/// starts; the one that plays is marked. Where no chapter has a picture, the rows show their <paramref name="Number"/>
/// instead; it is empty otherwise.
/// </summary>
public sealed record ChapterOption(string Title, double StartSeconds, Uri? Thumbnail, bool IsCurrent, string? Thumbhash = null,
    string Number = "")
{
    /// <summary>The rows of <paramref name="chapters"/>, the one at <paramref name="current"/> marked.</summary>
    public static IReadOnlyList<ChapterOption> For(IReadOnlyList<PlaybackChapter> chapters, int current)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        bool havePictures = chapters.Any(chapter => chapter.ThumbnailUrl is not null || chapter.Thumbhash is not null);
        return
        [
            .. chapters.Select((chapter, index) => new ChapterOption(
                chapter.Title.Trim() is { Length: > 0 } title ? title : AppText.Get("granary.player.chapterNumber", ("number", index + 1)),
                chapter.StartSeconds, chapter.ThumbnailUrl, index == current, chapter.Thumbhash,
                havePictures ? "" : AppText.Number(index + 1))),
        ];
    }

    /// <summary>The chapter that holds <paramref name="seconds"/>; -1 before the first and in a gap.</summary>
    public static int IndexAt(IReadOnlyList<PlaybackChapter> chapters, double seconds)
    {
        ArgumentNullException.ThrowIfNull(chapters);
        for (int index = 0; index < chapters.Count; index++)
        {
            if (chapters[index].Contains(seconds))
            {
                return index;
            }
        }
        return -1;
    }
}
