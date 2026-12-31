using Granary.Core.LiveTv;
using Granary.Core.Overlays;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls.LiveTv;

/// <summary>Live TV's own colors beside the app's (the web's <c>app.css</c>, "TV channel colors"). UI thread only.</summary>
internal static class TvLook
{
    // The web's --secondary and --secondary-foreground, --border, --card and --muted-foreground.
    public static readonly Color Secondary = FromHex("#232328");
    public static readonly Color Border = FromHex("#28282E");
    public static readonly Color Card = FromHex("#1C1C20");
    public static readonly Color MutedInk = FromHex("#A4A4AE");

    // A logo's plate: light under dark art, dark under light art.
    private static readonly Color LightPlate = FromHex("#F4F4F5");
    private static readonly Color DarkPlate = FromHex("#27272A");

    private const double WashTop = 0.55;
    private const double WashGround = 0.22;
    private const double WashInk = 0.7;
    private const double EdgeShare = 0.65;
    private const double CoverLight = 0.28;

    private static readonly Dictionary<Color, SolidColorBrush> Brushes = [];

    public static Brush SecondaryInk { get; } = Solid(FromHex("#D0D0D6"));

    public static Brush White { get; } = Solid(FromHex("#FFFFFF"));

    /// <summary>The bar of a program's progress: the channel's lighter shade, else the app's accent.</summary>
    public static Brush Accent(TvChannelColor? color) =>
        color is null ? (Brush)Application.Current.Resources["SiloPrimaryBrush"] : Solid(FromHex(color.Accent));

    /// <summary>The ground of a channel's tile: its color, else a plate that suits its logo, else the plain one.</summary>
    public static Brush Tile(TvChannelColor? color, string? logoTone) => Solid(color is not null ? FromHex(color.Tile) : logoTone switch
    {
        "dark" => LightPlate,
        "light" => DarkPlate,
        _ => Secondary,
    });

    /// <summary>The line around a channel's tile; null for a color that stands out by itself.</summary>
    public static Brush? Edge(TvChannelColor? color) =>
        color is null ? Solid(Border) : color.HasEdge ? Solid(WithAlpha(FromHex(color.Accent), EdgeShare)) : null;

    /// <summary>What a program without a picture is washed in: the color, stronger at the top (<c>.tv-channel-wash</c>).</summary>
    /// <param name="wash">The channel's or its logo's color as <c>#RRGGBB</c>; null for the plain grey.</param>
    public static (Brush Ground, Brush Light) Wash(string? wash)
    {
        var color = wash is null ? MutedInk : FromHex(wash);
        var light = new RadialGradientBrush
        {
            Center = new(0.5, 0), GradientOrigin = new(0.5, 0), RadiusX = 1.2, RadiusY = 0.9,
        };
        light.GradientStops.Add(new GradientStop { Color = WithAlpha(color, WashTop), Offset = 0 });
        light.GradientStops.Add(new GradientStop { Color = WithAlpha(color, 0), Offset = 0.7 });
        return (Solid(Mix(color, WashGround, Card)), light);
    }

    /// <summary>The light behind a channel that is being tuned: its color, else plain white, faint (<c>.hud-cover-ground</c>).</summary>
    public static Brush CoverGround(TvChannelColor? color)
    {
        var tile = color is null ? Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF) : FromHex(color.Tile);
        var light = new RadialGradientBrush
        {
            Center = new(0.5, 0.42), GradientOrigin = new(0.5, 0.42), RadiusX = 0.7, RadiusY = 0.55,
        };
        light.GradientStops.Add(new GradientStop { Color = WithAlpha(tile, color is null ? CoverLight / 2 : CoverLight), Offset = 0 });
        light.GradientStops.Add(new GradientStop { Color = WithAlpha(tile, 0), Offset = 0.7 });
        return light;
    }

    /// <summary>The letters on that wash.</summary>
    public static Brush WashLetters(TvChannelColor? color) => Solid(WithAlpha(color is null ? MutedInk : FromHex(color.Accent), WashInk));

    /// <summary>One brush for each color, however many cards show it.</summary>
    public static SolidColorBrush Solid(Color color)
    {
        if (!Brushes.TryGetValue(color, out var brush))
        {
            Brushes[color] = brush = new SolidColorBrush(color);
        }
        return brush;
    }

    public static Color FromHex(string hex) => BadgeColor.FromHex(hex) is { } color ? Color.FromArgb(color.A, color.R, color.G, color.B) : MutedInk;

    public static Color WithAlpha(Color color, double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);

    /// <summary>A color laid over a ground with this share.</summary>
    public static Color Mix(Color color, double share, Color ground)
    {
        byte Channel(byte over, byte under) => (byte)Math.Round((over * share) + (under * (1 - share)));
        return Color.FromArgb(0xFF, Channel(color.R, ground.R), Channel(color.G, ground.G), Channel(color.B, ground.B));
    }
}
