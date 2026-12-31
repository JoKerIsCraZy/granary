using System.Numerics;
using Microsoft.UI.Xaml;

namespace Granary.App.Controls;

// A program on a TV channel ends, for now, where the channel is: the web's liveEdge. The track past it is dark and out of
// reach, and a line in the accent colour marks the place.
public sealed partial class SeekBar
{
    public static readonly DependencyProperty LiveEdgeProperty = Register(nameof(LiveEdge), double.PositiveInfinity);

    /// <summary>The last time that can be picked, in seconds; infinity where the whole title can.</summary>
    public double LiveEdge
    {
        get => (double)GetValue(LiveEdgeProperty);
        set => SetValue(LiveEdgeProperty, value);
    }

    private double LastSeconds => Math.Min(Duration, Math.Max(0, LiveEdge));

    private void PlaceEdge(double width)
    {
        bool shows = Duration > 0 && LiveEdge < Duration && width > 0;
        PastEdge.Visibility = EdgeLine.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        if (shows)
        {
            double at = At(LiveEdge, width);
            PastEdge.Width = width - at;
            EdgeLine.Translation = new Vector3((float)(at - EdgeLine.Width / 2), 0, 0);
        }
    }
}
