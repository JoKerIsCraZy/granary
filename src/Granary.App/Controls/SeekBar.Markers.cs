using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Player;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls;

// The marked parts on the track, tinted as Silo's web player tints them (blue intro, orange recap, purple credits, cyan
// preview), over the played part; the bubble names the part under the pointer.
public sealed partial class SeekBar
{
    public static readonly DependencyProperty MarkersProperty = DependencyProperty.Register(nameof(Markers),
        typeof(IReadOnlyList<PlaybackMarker>), typeof(SeekBar), new PropertyMetadata(null, (sender, _) => ((SeekBar)sender).OnMarkersChanged()));

    private IReadOnlyList<SolidColorBrush> _regionBrushes = [];
    private (IReadOnlyList<PlaybackMarker>? Markers, double Duration, double Width) _regionsPlaced;

    /// <summary>The marked parts of the title, in seconds of <see cref="Duration"/>.</summary>
    public IReadOnlyList<PlaybackMarker>? Markers
    {
        get => (IReadOnlyList<PlaybackMarker>?)GetValue(MarkersProperty);
        set => SetValue(MarkersProperty, value);
    }

    // Tailwind's blue-400, orange-400, purple-400 and cyan-400.
    private static Color MarkerColor(string kind) => kind switch
    {
        WatchMarkerKinds.Intro => Color.FromArgb(0xFF, 0x60, 0xA5, 0xFA),
        WatchMarkerKinds.Recap => Color.FromArgb(0xFF, 0xFB, 0x92, 0x3C),
        WatchMarkerKinds.Credits => Color.FromArgb(0xFF, 0xC0, 0x84, 0xFC),
        _ => Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE),
    };

    // The colour at 45 % on the track, at 75 % while markers are edited.
    private static SolidColorBrush MarkerTint(string kind, byte alpha)
    {
        var color = MarkerColor(kind);
        return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
    }

    private void OnMarkersChanged()
    {
        _regionBrushes = [.. (Markers ?? []).Select(marker => MarkerTint(marker.Kind, 0x73))];
        _regionsPlaced = default;
        Render();
        ShowTipAgain();
    }

    private void PlaceRegions(double width)
    {
        if (_regionsPlaced == (Markers, Duration, width))
        {
            return;
        }
        _regionsPlaced = (Markers, Duration, width);
        _regions.Place(_segments, (Markers ?? []).Select((marker, i) =>
            (At(marker.StartSeconds, width), At(marker.EndSeconds, width), (Brush)_regionBrushes[i])));
    }

    // The shortest part that holds the time, as the web player picks among parts that overlap.
    private PlaybackMarker? ShowTipRegion(double seconds)
    {
        var marker = (Markers ?? []).Where(m => m.Contains(seconds)).MinBy(m => m.EndSeconds - m.StartSeconds);
        TipRegion.Visibility = marker is null ? Visibility.Collapsed : Visibility.Visible;
        if (marker is null)
        {
            return null;
        }
        TipRegionDot.Fill = new SolidColorBrush(MarkerColor(marker.Kind));
        TipRegionName.Text = MarkerEditorViewModel.Label(marker.Kind);
        TipRegionRange.Text = AppText.Get("web.player.seekBar.markerRange",
            ("start", PlayerTime.Format(marker.StartSeconds, Duration)), ("end", PlayerTime.Format(marker.EndSeconds, Duration)));
        return marker;
    }

    // The part under the pointer gets a white ring, as on the web; none while dragging.
    private void ShowRegionHighlight(PlaybackMarker? marker)
    {
        double width = Track.ActualWidth;
        if (marker is null || Duration <= 0 || width <= 0)
        {
            RegionHighlight.Visibility = Visibility.Collapsed;
            return;
        }
        double start = At(marker.StartSeconds, width);
        double end = At(marker.EndSeconds, width);
        RegionHighlight.Margin = new Thickness(start - 1, 0, 0, 0);
        RegionHighlight.Width = Math.Max(0, end - start) + 2;
        RegionHighlight.Visibility = Visibility.Visible;
    }
}
