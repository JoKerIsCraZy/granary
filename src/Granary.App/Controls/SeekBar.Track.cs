using Granary.Core.Playback;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls;

// The track as the web's player/components/SeekBar.tsx draws it: cut with a small gap where each chapter starts. The web
// masks the gaps out of the whole track; here every layer (the track, the buffered ranges, the played part, the marked
// parts) is drawn in pieces that leave them out (SeekBarSegments).
public sealed partial class SeekBar
{
    public static readonly DependencyProperty CutsAtChaptersProperty = DependencyProperty.Register(nameof(CutsAtChapters),
        typeof(bool), typeof(SeekBar), new PropertyMetadata(true, (sender, _) => ((SeekBar)sender).Render()));

    private readonly SolidColorBrush _baseBrush = new(Color.FromArgb(0x42, 0xFF, 0xFF, 0xFF));
    private readonly TrackLayer _base;
    private readonly TrackLayer _buffered;
    private readonly TrackLayer _played;
    private readonly TrackLayer _regions;

    private IReadOnlyList<SeekBarSegment> _segments = [];
    private (IReadOnlyList<PlaybackChapter>? Chapters, double Duration, double Width) _segmentsFor;

    /// <summary>
    /// The track is cut where chapters start. Off on a narrow player, where the pieces would read as a dashed line.
    /// </summary>
    public bool CutsAtChapters
    {
        get => (bool)GetValue(CutsAtChaptersProperty);
        set => SetValue(CutsAtChaptersProperty, value);
    }

    // Render runs with every position tick, which moves only the played part: the pieces are worked out again when the
    // chapters, the length or the width changed. Uncut while markers are edited, as on the web.
    private void PlaceSegments(double width)
    {
        var chapters = CutsAtChapters && !IsEditingMarkers ? Chapters : null;
        if (_segmentsFor == (chapters, Duration, width))
        {
            return;
        }
        _segmentsFor = (chapters, Duration, width);
        _segments = SeekBarSegments.Of((chapters ?? []).Select(chapter => chapter.StartSeconds), Duration, width);
        _base.Place(_segments, [(0, width, _baseBrush)]);
        _bufferedPlaced = default;
        _regionsPlaced = default;
    }

    // Where a time sits on the track; a marked part or a range can reach past the title's end.
    private double At(double seconds, double width) => Duration > 0 ? Math.Clamp(seconds / Duration, 0, 1) * width : 0;

    /// <summary>One layer of the track. Its pieces stay and move with what it shows; those it does not need now hide.</summary>
    private sealed class TrackLayer(Panel panel)
    {
        private const double Radius = 3;

        private readonly List<Piece> _pieces = [];

        /// <param name="segments">What the chapters leave of the track.</param>
        /// <param name="stretches">What the layer shows, in pixels. Each has round ends; a chapter's cut is straight.</param>
        public void Place(IReadOnlyList<SeekBarSegment> segments, IEnumerable<(double From, double To, Brush Fill)> stretches)
        {
            int used = 0;
            foreach (var (from, to, fill) in stretches)
            {
                foreach (var segment in segments)
                {
                    if (SeekBarSegments.Within(segment, from, to) is { } part)
                    {
                        if (used == _pieces.Count)
                        {
                            _pieces.Add(new Piece(panel));
                        }
                        _pieces[used++].Show(part, fill, part.Start <= from ? Radius : 0, part.End >= to ? Radius : 0);
                    }
                }
            }
            for (; used < _pieces.Count; used++)
            {
                _pieces[used].Hide();
            }
        }
    }

    // Only what changed is set: a tick of the position changes the width of one piece among all those of the title.
    private sealed class Piece
    {
        private readonly Border _border = new() { HorizontalAlignment = HorizontalAlignment.Left };
        private SeekBarSegment _place;
        private (double Left, double Right) _ends;
        private Brush? _fill;
        private bool _shows = true;

        public Piece(Panel panel) => panel.Children.Add(_border);

        public void Show(SeekBarSegment place, Brush fill, double left, double right)
        {
            if (place.Start != _place.Start)
            {
                _border.Margin = new Thickness(place.Start, 0, 0, 0);
            }
            if (place.Width != _place.Width)
            {
                _border.Width = place.Width;
            }
            _place = place;
            if (_ends != (left, right))
            {
                _ends = (left, right);
                _border.CornerRadius = new CornerRadius(left, right, right, left);
            }
            if (!ReferenceEquals(fill, _fill))
            {
                _border.Background = _fill = fill;
            }
            SetShows(true);
        }

        public void Hide() => SetShows(false);

        private void SetShows(bool shows)
        {
            if (shows != _shows)
            {
                _shows = shows;
                _border.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }
}
