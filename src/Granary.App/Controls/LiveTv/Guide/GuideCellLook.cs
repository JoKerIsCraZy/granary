using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace Granary.App.Controls.LiveTv.Guide;

/// <summary>What a cell of the guide is drawn from: one with the same face keeps what it drew.</summary>
/// <param name="IsAside">The page is narrowed to another kind of program: this one steps back until it is pointed at.</param>
/// <param name="Texts">The zone and the language its texts are in.</param>
internal sealed record GuideCellFace(string ChannelId, GuideCell Cell, TvChannelColor? ChannelColor, double Width, double Height, bool IsCompact, bool IsOn, bool IsPast,
    bool IsSelected, bool IsAside, GuideColorBy ColorBy, (TvZone Zone, TextLanguage Language) Texts);

/// <summary>
/// The colors of a cell (the web's <c>components/tv/guideCellClass.ts</c>): by whether it has a program, what kind that is and
/// whether it is on now. A kind is never told by its color alone: the menu and the details name it.
/// </summary>
/// <param name="Start">The thicker edge at the cell's start, of its kind.</param>
/// <param name="IsDashed">The edge is dashed: a run of short programs.</param>
internal sealed record GuideCellLook(Color Ground, Color Hover, Color Edge, Color? Start, bool IsDashed, bool IsHatched, bool IsMuted, Color Mark, Color MarkInk, Color Elapsed)
{
    // The web's shares of a color in what it is mixed with.
    private const double KindShare = 0.16;
    private const double KindHoverShare = 0.24;
    private const double KindOnShare = 0.28;
    private const double KindOnHoverShare = 0.34;
    private const double RunShare = 0.13;
    private const double RunHoverShare = 0.2;
    private const double RunEdgeShare = 0.6;
    private const double RunMarkShare = 0.3;
    private const double OnEdge = 0.6;
    private const double UnlistedEdge = 0.5;
    private const double QuietEdge = 0.6;

    private static readonly Color Surface = TvLook.Card;
    private static readonly Color SurfaceHover = TvLook.Secondary;
    private static readonly Color SurfaceRaised = TvLook.Border;
    private static readonly Color Clear = Color.FromArgb(0, 0, 0, 0);

    // Seven of eight parts clear, the eighth a line, at a slant: the web's repeating gradient.
    private static LinearGradientBrush? _hatch;

    /// <summary>The stripes of time that nothing is known of. One brush for all.</summary>
    public static Brush Hatch => _hatch ??= NewHatch();

    private static Color Primary => ((SolidColorBrush)Application.Current.Resources["SiloPrimaryBrush"]).Color;

    /// <param name="isPointedAt">The mouse or the focus is on it, or it is the picked one: it does not step back.</param>
    public static GuideCellLook Of(GuideCellFace face, bool isPointedAt)
    {
        var channel = face.ColorBy == GuideColorBy.Channel ? face.ChannelColor : null;
        var accent = channel is null ? (Color?)null : TvLook.FromHex(channel.Accent);
        var tile = channel is null ? TvLook.MutedInk : TvLook.FromHex(channel.Tile);
        var elapsed = accent ?? Primary;
        var plain = new GuideCellLook(Surface, SurfaceHover, TvLook.Border, null, IsDashed: false, IsHatched: false, face.IsPast, TvLook.WithAlpha(tile, RunMarkShare),
            accent ?? TvLook.MutedInk, elapsed);
        var look = face.Cell.Kind switch
        {
            GuideCellKind.Program => Program(face, plain, elapsed),
            GuideCellKind.Block => plain with
            {
                Ground = TvLook.Mix(tile, RunShare, TvLook.Card), Hover = TvLook.Mix(tile, RunHoverShare, TvLook.Card),
                Edge = TvLook.Mix(accent ?? TvLook.MutedInk, RunEdgeShare, TvLook.Border), IsDashed = true,
            },
            GuideCellKind.Unlisted => plain with { Ground = Clear, Hover = Clear, Edge = TvLook.WithAlpha(TvLook.Border, UnlistedEdge), IsMuted = true },
            _ => plain with { Hover = Surface, Edge = TvLook.WithAlpha(TvLook.Border, QuietEdge), IsHatched = true, IsMuted = true },
        };
        return face.IsAside && !isPointedAt && !face.IsSelected
            ? look with { Ground = Clear, Edge = TvLook.WithAlpha(TvLook.Border, QuietEdge), Start = null, IsMuted = true }
            : look;
    }

    private static GuideCellLook Program(GuideCellFace face, GuideCellLook plain, Color elapsed)
    {
        var look = face.IsOn ? plain with { Ground = SurfaceRaised, Hover = SurfaceRaised, Edge = TvLook.WithAlpha(elapsed, OnEdge) } : plain;
        if (face.ColorBy != GuideColorBy.Type || TvProgramKinds.Known(face.Cell.Program?.Kind) is not { } known)
        {
            return look;
        }
        var kind = TvChannelColors.ForKind(known);
        var color = TvLook.FromHex(kind.Tile);
        return look with
        {
            Start = TvLook.FromHex(kind.Accent),
            Ground = TvLook.Mix(color, face.IsOn ? KindOnShare : KindShare, Surface),
            Hover = TvLook.Mix(color, face.IsOn ? KindOnHoverShare : KindHoverShare, Surface),
        };
    }

    private static LinearGradientBrush NewHatch()
    {
        var clear = TvLook.WithAlpha(TvLook.Border, 0);
        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Repeat, StartPoint = new Point(0, 0), EndPoint = new Point(5.66, 5.66),
        };
        brush.GradientStops.Add(new GradientStop { Color = clear, Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = clear, Offset = 0.875 });
        brush.GradientStops.Add(new GradientStop { Color = TvLook.Border, Offset = 0.875 });
        brush.GradientStops.Add(new GradientStop { Color = TvLook.Border, Offset = 1 });
        return brush;
    }
}
