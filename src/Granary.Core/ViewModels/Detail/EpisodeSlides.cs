using System.Collections.ObjectModel;

namespace Granary.Core.ViewModels.Detail;

/// <summary>
/// The episodes' row, changed in place: an entry that stays keeps its element, the keyboard focus and the scroll position, a
/// changed card is replaced where it is, and the places of missing episodes come and go around them.
/// </summary>
internal static class EpisodeSlides
{
    public static void Show(ObservableCollection<DetailEpisodeEntry> slides, IReadOnlyList<DetailEpisodeEntry> next)
    {
        var keys = next.Select(KeyOf).ToHashSet(StringComparer.Ordinal);
        for (int i = slides.Count - 1; i >= 0; i--)
        {
            if (!keys.Contains(KeyOf(slides[i])))
            {
                slides.RemoveAt(i);
            }
        }
        for (int i = 0; i < next.Count; i++)
        {
            int at = IndexOf(slides, KeyOf(next[i]), i);
            if (at < 0)
            {
                slides.Insert(i, next[i]);
                continue;
            }
            if (at != i)
            {
                slides.Move(at, i);
            }
            if (!Equals(slides[i], next[i]))
            {
                slides[i] = next[i];
            }
        }
        while (slides.Count > next.Count)
        {
            slides.RemoveAt(slides.Count - 1);
        }
    }

    private static int IndexOf(ObservableCollection<DetailEpisodeEntry> slides, string key, int from)
    {
        for (int i = from; i < slides.Count; i++)
        {
            if (KeyOf(slides[i]) == key)
            {
                return i;
            }
        }
        return -1;
    }

    private static string KeyOf(DetailEpisodeEntry entry) => entry switch
    {
        DetailEpisode episode => "episode " + episode.Id,
        DetailEpisodePlaceholder place => "place " + place.EpisodeNumber,
        DetailMissingStack stack => "stack " + stack.First,
        _ => "",
    };
}
