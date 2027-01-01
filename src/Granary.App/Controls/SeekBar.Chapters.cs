using Granary.Core.Playback;
using Microsoft.UI.Xaml;

namespace Granary.App.Controls;

// Chapters as Silo's web player marks them: the track is cut where each starts (SeekBar.Track.cs), and the bubble has the
// chapter's title under the time.
public sealed partial class SeekBar
{
    public static readonly DependencyProperty ChaptersProperty = DependencyProperty.Register(nameof(Chapters),
        typeof(IReadOnlyList<PlaybackChapter>), typeof(SeekBar), new PropertyMetadata(null, (sender, _) => ((SeekBar)sender).OnChaptersChanged()));

    /// <summary>The chapters of the title, in seconds of <see cref="Duration"/>.</summary>
    public IReadOnlyList<PlaybackChapter>? Chapters
    {
        get => (IReadOnlyList<PlaybackChapter>?)GetValue(ChaptersProperty);
        set => SetValue(ChaptersProperty, value);
    }

    // The bubble shows a picture that came while it is open.
    private void OnChaptersChanged()
    {
        Render();
        ShowTipAgain();
    }

    // The chapter that holds the time, else the last, as the web player's bubble names it.
    private PlaybackChapter? ShowTipChapter(double seconds)
    {
        var chapters = Chapters ?? [];
        var chapter = chapters.FirstOrDefault(c => c.Contains(seconds)) ?? chapters.LastOrDefault();
        TipChapter.Text = chapter?.Title ?? "";
        TipChapter.Visibility = string.IsNullOrWhiteSpace(chapter?.Title) ? Visibility.Collapsed : Visibility.Visible;
        return chapter;
    }
}
