using Granary.Core.Playback;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// The row under the player's seek bar, as the web's <c>PlayerControls</c> lays it out: the title, the transport and the
/// buttons, in this order. The transport keeps the middle; the buttons are never narrower than they need, and the title
/// gives up its width first. In the compact layout the title takes no more than leaves the transport its middle, which moves
/// left when the buttons need more than half of the rest, and below 768 pixels the transport stands in the middle of the picture instead (<see cref="PictureMiddle"/>).
/// </summary>
internal sealed partial class PlayerDockRow : Panel
{
    private const double FullGap = 24;
    private const double CompactGap = 4;

    // The web keeps this height for the transport between the compact row's title and buttons.
    private const double CompactHeight = 60;

    // Half of the transport and the gap beside it, which the compact title stays clear of.
    private const double HalfTransport = 176;

    private PlayerHudLayout _hud = PlayerHudLayout.For(double.MaxValue);
    private double _pictureMiddle;

    /// <summary>How the controls sit at the player's width.</summary>
    public PlayerHudLayout Hud
    {
        get => _hud;
        set
        {
            if (!_hud.Equals(value))
            {
                _hud = value;
                InvalidateMeasure();
            }
        }
    }

    /// <summary>How far above the row's bottom edge the middle of the picture is.</summary>
    public double PictureMiddle
    {
        get => _pictureMiddle;
        set
        {
            if (Math.Abs(_pictureMiddle - value) > 0.5)
            {
                _pictureMiddle = value;
                InvalidateArrange();
            }
        }
    }

    private UIElement Title => Children[0];

    private UIElement Transport => Children[1];

    private UIElement Rail => Children[2];

    // Each layout pass of the player comes here: no allocations.
    protected override Size MeasureOverride(Size availableSize)
    {
        var free = new Size(double.PositiveInfinity, availableSize.Height);
        Transport.Measure(free);
        Rail.Measure(free);
        Title.Measure(new Size(TitleWidth(availableSize.Width), availableSize.Height));
        double height = Math.Max(Title.DesiredSize.Height, Rail.DesiredSize.Height);
        if (!_hud.IsTransportOverPicture)
        {
            height = Math.Max(height, Math.Max(Transport.DesiredSize.Height, _hud is { IsCompact: true, IsLive: false } ? CompactHeight : 0));
        }
        return new Size(availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double width = finalSize.Width;
        double titleWidth = TitleWidth(width);
        double transport = Transport.DesiredSize.Width;
        double rail = Rail.DesiredSize.Width;
        double transportLeft = _hud.IsLive ? 0
            : _hud.IsTransportOverPicture ? (width - transport) / 2
            : _hud.IsCompact ? PlayerHudLayout.CompactTransportLeft(width, transport, rail, CompactGap)
            : titleWidth + FullGap;
        double transportTop = (finalSize.Height - Transport.DesiredSize.Height) / 2;
        if (_hud.IsTransportOverPicture)
        {
            transportTop = finalSize.Height - _pictureMiddle - Transport.DesiredSize.Height / 2;
        }
        Title.Arrange(Middle(Title, 0, titleWidth, finalSize.Height));
        Transport.Arrange(new Rect(Math.Max(0, transportLeft), transportTop, transport, Transport.DesiredSize.Height));
        Rail.Arrange(Middle(Rail, Math.Max(0, width - rail), rail, finalSize.Height));
        return finalSize;
    }

    private static Rect Middle(UIElement child, double left, double width, double height) =>
        new(left, Math.Max(0, (height - child.DesiredSize.Height) / 2), width, child.DesiredSize.Height);

    private double TitleWidth(double width)
    {
        if (_hud.IsLive)
        {
            // The channel and what is on it stand above the timeline.
            return 0;
        }
        double transport = Transport.DesiredSize.Width;
        double rail = Rail.DesiredSize.Width;
        if (_hud.IsTransportOverPicture)
        {
            return Math.Max(0, width - rail - CompactGap);
        }
        if (_hud.IsCompact)
        {
            double left = PlayerHudLayout.CompactTransportLeft(width, transport, rail, CompactGap);
            return Math.Max(0, Math.Min(width / 2 - HalfTransport, left - CompactGap));
        }
        // Equal sides, as long as the buttons need no more than half of what the transport leaves.
        double sides = width - transport - 2 * FullGap;
        return Math.Max(0, sides - Math.Max(sides / 2, rail));
    }
}
