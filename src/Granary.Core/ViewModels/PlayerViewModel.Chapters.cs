using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Playback;
using Granary.Core.ViewModels.Player;

namespace Granary.Core.ViewModels;

// The chapters of the playing file (docs/api-contract.md, 11.3): the web player's Chapters menu, and the ticks on its
// seek bar.
public sealed partial class PlayerViewModel
{
    private int _currentChapter = -1;

    /// <summary>The chapters in source seconds, for the seek bar.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PlaybackChapter> ChapterMarks { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ChapterRow> Chapters { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasChapters { get; private set; }

    /// <summary>
    /// The title of the chapter that plays, for the meta line under the title, as the web's <c>PlayerControls.tsx</c>: only
    /// with more than one chapter, and empty before the first, in a gap and for an untitled one.
    /// </summary>
    [ObservableProperty]
    public partial string CurrentChapterTitle { get; private set; } = "";

    /// <summary>A row of the Chapters menu: to where the chapter starts.</summary>
    public void SeekToChapter(double startSeconds) => SeekTo(startSeconds);

    /// <summary>
    /// Ctrl+Right to the next chapter, Ctrl+Left back to the start of this one or the one before (<see cref="ChapterJump"/>).
    /// From a seek on its way, as the skips go, so a key pressed again goes on from there. Nothing past the first and last,
    /// and nothing while Settings hides the Chapters button.
    /// </summary>
    public void SeekToAdjacentChapter(bool forward)
    {
        if (Bar.Chapters && ChapterJump.Target(ChapterMarks, SkipOrigin, forward) is { } start)
        {
            SeekToChapter(start);
        }
    }

    private void ResetChapters()
    {
        _currentChapter = -1;
        ChapterMarks = [];
        Chapters = [];
        HasChapters = false;
        CurrentChapterTitle = "";
    }

    private void OnChaptersChanged(object? sender, EventArgs e)
    {
        if (sender == _playback && _playback is { } playback)
        {
            TakeChapters(playback);
        }
    }

    // A plan can play another file, with chapters of its own; the server can have a picture more.
    private void TakeChapters(IServerPlayback playback)
    {
        var chapters = playback.Chapters;
        if (chapters.SequenceEqual(ChapterMarks))
        {
            return;
        }
        ChapterMarks = chapters;
        HasChapters = chapters.Count > 0;
        ShowChapters(ChapterOption.IndexAt(chapters, PositionSeconds));
    }

    // The rows and the meta line's chapter change only when another chapter plays, so an open menu keeps its rows while
    // the time runs.
    private void FollowChapters()
    {
        int current = ChapterOption.IndexAt(ChapterMarks, PositionSeconds);
        if (current != _currentChapter)
        {
            ShowChapters(current);
        }
    }

    private void ShowChapters(int current)
    {
        _currentChapter = current;
        ShowRows(ChapterOption.For(ChapterMarks, current));
        // A channel says what is on in the guide's words alone.
        CurrentChapterTitle = !IsChannel && ChapterMarks.Count > 1 && current >= 0 ? ChapterMarks[current].Title.Trim() : "";
    }

    // The rows stay and show what changed, so an open menu keeps its focus and its place.
    private void ShowRows(IReadOnlyList<ChapterOption> options)
    {
        if (Chapters.Count != options.Count)
        {
            Chapters = [.. options.Select(option => new ChapterRow(option))];
            return;
        }
        for (int index = 0; index < options.Count; index++)
        {
            Chapters[index].Option = options[index];
        }
    }
}
