namespace Granary.Core.Playback;

/// <summary>
/// Where things stand on the Playing Next screen at a size of the player, as the web's <c>PlayingNextScreen.tsx</c> and
/// <c>--postroll-video-width</c> have them. From 1024 pixels on the finishing episode holds the left side and what comes next
/// stands in a column beside it; a narrower player keeps the episode small in the corner over a column in the middle. Once the
/// episode has ended, and its picture is gone, the column beside it moves to the middle too, which the web leaves where it was.
/// </summary>
public sealed record PlayingNextLayout
{
    private const double BesideFrom = 1024;

    // The finishing episode: its share of the width and its limit beside the column, else a small window in the corner.
    private const double VideoShare = 0.44;
    private const double VideoLimit = 832;
    private const double CornerVideo = 320;

    /// <summary>The widest the column gets: in the middle of a player just too narrow for the episode beside it.</summary>
    public const double WidestColumn = 820;

    private PlayingNextLayout(double width, double height, bool hasEnded)
    {
        IsBeside = width >= BesideFrom;
        VideoWidth = IsBeside ? Math.Min(width * VideoShare, VideoLimit) : CornerVideo;
        double gutter = width < 640 ? 16 : width < 768 ? 24 : 32;
        ColumnStart = IsBeside ? VideoWidth + 96 : gutter;
        ColumnEnd = IsBeside ? 56 : gutter;
        double room = Math.Max(0, width - ColumnStart - ColumnEnd);
        ColumnWidth = IsBeside ? Math.Min(room, 544) : Math.Min(Math.Min(room, width * 0.92), WidestColumn);
        StillHeight = Math.Min(ColumnWidth * 9 / 16, Math.Min(Math.Max(0, height) * 0.3, 300));
        double gap = width < 640 ? 8 : 12;
        double cards = width >= 768 ? 3 : width >= 640 ? 2 : 4.0 / 3;
        DeckSpacing = gap;
        DeckCardWidth = Math.Max(0, Math.Floor((ColumnWidth + gap) / cards - gap));
        if (IsBeside && hasEnded)
        {
            ColumnStart = ColumnEnd = (width - ColumnWidth) / 2;
        }
    }

    /// <summary>
    /// The finishing episode stands large beside the column, not in the corner over it. The column's texts read from its left
    /// edge then, also once the episode has ended.
    /// </summary>
    public bool IsBeside { get; }

    /// <summary>The finishing episode's width; it is 16:9.</summary>
    public double VideoWidth { get; }

    /// <summary>The column's distance from the left and right edge.</summary>
    public double ColumnStart { get; }

    public double ColumnEnd { get; }

    public double ColumnWidth { get; }

    /// <summary>The next episode's still: as wide as the column, 16:9 until it reaches this height, and cut to it from there.</summary>
    public double StillHeight { get; }

    /// <summary>An On Deck card: three stand side by side, two in a narrow player, and one with part of the next in the narrowest.</summary>
    public double DeckCardWidth { get; }

    public double DeckSpacing { get; }

    /// <summary>The layout of a player <paramref name="width"/> by <paramref name="height"/> pixels, while the episode plays or after its end.</summary>
    public static PlayingNextLayout For(double width, double height, bool hasEnded = false) => new(width, height, hasEnded);
}
