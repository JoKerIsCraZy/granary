using Granary.Core.Playback;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls;

// What the player holds of the stream as the web's web/src/player/components/SeekBar.tsx draws a video's buffered
// ranges: a white 42 % stretch of the track for each, under the played part and the marked parts.
public sealed partial class SeekBar
{
    public static readonly DependencyProperty BufferedProperty = DependencyProperty.Register(nameof(Buffered),
        typeof(BufferedRanges), typeof(SeekBar), new PropertyMetadata(BufferedRanges.None, (sender, _) => ((SeekBar)sender).OnBufferedChanged()));

    private readonly SolidColorBrush _bufferedBrush = new(Color.FromArgb(0x6B, 0xFF, 0xFF, 0xFF));

    // What the parts were last placed for. Render runs with every position tick, which leaves the ranges where they are.
    private (BufferedRanges? Ranges, double Duration, double Width) _bufferedPlaced;

    /// <summary>The stretches the player holds, in seconds of <see cref="Duration"/>; they change a few times a second while it reads.</summary>
    public BufferedRanges? Buffered
    {
        get => (BufferedRanges?)GetValue(BufferedProperty);
        set => SetValue(BufferedProperty, value);
    }

    private void OnBufferedChanged() => PlaceBuffered(Track.ActualWidth);

    private void PlaceBuffered(double width)
    {
        if (ReferenceEquals(Buffered, _bufferedPlaced.Ranges) && Duration == _bufferedPlaced.Duration && width == _bufferedPlaced.Width)
        {
            return;
        }
        _bufferedPlaced = (Buffered, Duration, width);
        var ranges = Buffered ?? BufferedRanges.None;
        _buffered.Place(_segments, Enumerable.Range(0, ranges.Count).Select(i =>
            (At(ranges[i].StartSeconds, width), At(ranges[i].EndSeconds, width), (Brush)_bufferedBrush)));
    }
}
