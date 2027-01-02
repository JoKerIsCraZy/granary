using System.Diagnostics;
using System.Numerics;
using Granary.Core.Playback;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls;

/// <summary>
/// The ring beside "Starts in 8s" on Playing Next, emptying with the countdown from the top, as the web's
/// <c>PlayingNextScreen</c> draws it. The compositor moves it in every frame: set from each of the countdown's ticks it moved
/// ten small steps a second and trembled.
/// </summary>
public sealed partial class CountdownRing : Grid
{
    // The web's ring: 48 units drawn at 40 px, 20 in radius and 3 thick.
    private const float Extent = 40;
    private const float Radius = 20 * Extent / 48;
    private const float Thickness = 3 * Extent / 48;
    // Further off than this, in seconds of the countdown, the ring starts again from what is left: it was held, or is a new one.
    private const double Tolerance = 0.5;
    // The compositor refuses a shorter animation: the countdown's last tick can leave less.
    private static readonly TimeSpan ShortestRun = TimeSpan.FromMilliseconds(1);
    private const string Shown = nameof(CompositionGeometry.TrimEnd);

    public static readonly DependencyProperty LeftProperty = DependencyProperty.Register(
        nameof(Left), typeof(double), typeof(CountdownRing), new PropertyMetadata(0d, (d, _) => ((CountdownRing)d).Follow()));

    public static readonly DependencyProperty LengthProperty = DependencyProperty.Register(
        nameof(Length), typeof(int), typeof(CountdownRing), new PropertyMetadata(NextUpFlow.DefaultCountdownSeconds));

    private readonly CompositionEllipseGeometry _rest;
    private readonly CompositionColorBrush _lamp;
    private double _from;
    private long _since;

    public CountdownRing()
    {
        Width = Extent;
        Height = Extent;
        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        var visual = compositor.CreateShapeVisual();
        visual.Size = new Vector2(Extent);
        _lamp = compositor.CreateColorBrush();
        visual.Shapes.Add(Circle(compositor, compositor.CreateColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), out _));
        visual.Shapes.Add(Circle(compositor, _lamp, out _rest));
        _rest.TrimEnd = 0;
        ElementCompositionPreview.SetElementChildVisual(this, visual);
    }

    /// <summary>Gets or sets what is left of the countdown, 1 to 0; 0 while none runs.</summary>
    public double Left
    {
        get => (double)GetValue(LeftProperty);
        set => SetValue(LeftProperty, value);
    }

    /// <summary>Gets or sets how many seconds the whole countdown runs; set before <see cref="Left"/>.</summary>
    public int Length
    {
        get => (int)GetValue(LengthProperty);
        set => SetValue(LengthProperty, value);
    }

    private static CompositionSpriteShape Circle(Compositor compositor, CompositionBrush stroke, out CompositionEllipseGeometry circle)
    {
        circle = compositor.CreateEllipseGeometry();
        circle.Center = new Vector2(Extent / 2);
        circle.Radius = new Vector2(Radius);
        var shape = compositor.CreateSpriteShape(circle);
        shape.StrokeBrush = stroke;
        shape.StrokeThickness = Thickness;
        shape.StrokeStartCap = CompositionStrokeCap.Round;
        shape.StrokeEndCap = CompositionStrokeCap.Round;
        return shape;
    }

    // Each tick says what is left; the ring runs by itself and starts again only where it is no longer right.
    private void Follow()
    {
        double left = Math.Clamp(Left, 0, 1);
        if (left == 0)
        {
            _from = 0;
            _rest.StopAnimation(Shown);
            _rest.TrimEnd = 0;
            return;
        }
        // The server's accent, which can change while the ring runs.
        _lamp.Color = ((SolidColorBrush)Application.Current.Resources["SiloHudLampBrush"]).Color;
        double shown = _from - Stopwatch.GetElapsedTime(_since).TotalSeconds / Length;
        if (_from > 0 && Math.Abs(shown - left) * Length < Tolerance)
        {
            return;
        }
        _from = left;
        _since = Stopwatch.GetTimestamp();
        var compositor = _rest.Compositor;
        var run = compositor.CreateScalarKeyFrameAnimation();
        run.InsertKeyFrame(0, (float)left);
        run.InsertKeyFrame(1, 0, compositor.CreateLinearEasingFunction());
        var duration = TimeSpan.FromSeconds(left * Length);
        run.Duration = duration > ShortestRun ? duration : ShortestRun;
        _rest.StartAnimation(Shown, run);
    }
}
