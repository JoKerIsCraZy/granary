using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Granary.App.Controls;

/// <summary>
/// The web player's spinner (<c>.hud-spinner</c>): a quarter of a ring that turns once in 0.9 seconds over the faint whole
/// of it. It turns only while <see cref="IsActive"/> and in the window.
/// </summary>
internal sealed partial class HudRing : Grid
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(nameof(IsActive), typeof(bool), typeof(HudRing),
        new PropertyMetadata(false, (sender, _) => ((HudRing)sender).Turn()));

    private static readonly Duration Round = TimeSpan.FromMilliseconds(900);

    private readonly Ellipse _whole = new() { Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)) };
    private readonly Path _quarter = new()
    {
        Stroke = (Brush)Application.Current.Resources["SiloHudPaperBrush"],
        RenderTransformOrigin = new Point(0.5, 0.5),
    };
    private readonly Storyboard _turning = new() { RepeatBehavior = RepeatBehavior.Forever };
    private double _thickness = 3;

    public HudRing()
    {
        IsHitTestVisible = false;
        var turn = new RotateTransform();
        _quarter.RenderTransform = turn;
        var animation = new DoubleAnimation { From = 0, To = 360, Duration = Round };
        Storyboard.SetTarget(animation, turn);
        Storyboard.SetTargetProperty(animation, "Angle");
        _turning.Children.Add(animation);
        Children.Add(_whole);
        Children.Add(_quarter);
        SizeChanged += (_, _) => DrawRing();
        Loaded += (_, _) => Turn();
        Unloaded += (_, _) => _turning.Stop();
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>The ring's width in pixels.</summary>
    public double Thickness
    {
        get => _thickness;
        set
        {
            _thickness = value;
            DrawRing();
        }
    }

    private void Turn()
    {
        if (IsActive && IsLoaded)
        {
            _turning.Begin();
        }
        else
        {
            _turning.Stop();
        }
    }

    // The quarter around the top, as a border whose top edge alone is coloured.
    private void DrawRing()
    {
        _whole.StrokeThickness = _quarter.StrokeThickness = _thickness;
        double radius = (ActualWidth - _thickness) / 2;
        if (radius <= 0)
        {
            return;
        }
        double middle = ActualWidth / 2;
        double reach = radius * Math.Sqrt(0.5);
        var figure = new PathFigure { StartPoint = new Point(middle - reach, middle - reach) };
        figure.Segments.Add(new ArcSegment
        {
            Point = new Point(middle + reach, middle - reach),
            Size = new Size(radius, radius),
            SweepDirection = SweepDirection.Clockwise,
        });
        var shape = new PathGeometry();
        shape.Figures.Add(figure);
        _quarter.Data = shape;
    }
}
