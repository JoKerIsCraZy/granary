using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI.ViewManagement;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// Progress with no figure, on the cover of a channel (the web's <c>CoverProgress</c>): a short light gliding along a hairline.
/// Nobody knows how long a source takes to answer. It shows only once a wait has lasted a moment, and stands still where
/// Windows is set to show no animations.
/// </summary>
public sealed partial class WaitLine : UserControl
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(nameof(IsActive), typeof(bool), typeof(WaitLine),
        new PropertyMetadata(false, (sender, _) => ((WaitLine)sender).Show()));

    private const double LineWidth = 120;
    private const double LightWidth = 48;

    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan FadeTime = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan GlideTime = TimeSpan.FromMilliseconds(1600);

    // A wait that follows another this soon is the same one: the line goes on as it was.
    private const long SameWaitMs = 250;

    private readonly Border _line;
    private readonly Border _light;
    private readonly TranslateTransform _place = new();
    private readonly Storyboard _appear = new();
    private readonly Storyboard _glide = new() { RepeatBehavior = RepeatBehavior.Forever };
    private long _endedAt = long.MinValue / 2;
    private bool _hadAppeared;
    private long _beganAt;

    public WaitLine()
    {
        IsTabStop = false;
        IsHitTestVisible = false;
        Width = LineWidth;
        Height = 3;
        _light = new Border
        {
            Width = LightWidth, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(1.5),
            Background = (Brush)Application.Current.Resources["SiloHudPaperBrush"], RenderTransform = _place,
        };
        _line = new Border
        {
            CornerRadius = new CornerRadius(1.5), Opacity = 0, Child = _light,
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF)),
        };
        Content = _line;

        // The web's --hud-ease.
        var ease = new KeySpline { ControlPoint1 = new(0.22, 1), ControlPoint2 = new(0.36, 1) };
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.Zero, Value = 0 });
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = Patience, Value = 0 });
        fade.KeyFrames.Add(new SplineDoubleKeyFrame { KeyTime = Patience + FadeTime, Value = 1, KeySpline = ease });
        Storyboard.SetTarget(fade, _line);
        Storyboard.SetTargetProperty(fade, "Opacity");
        _appear.Children.Add(fade);

        var glide = new DoubleAnimationUsingKeyFrames();
        glide.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.Zero, Value = -LightWidth });
        glide.KeyFrames.Add(new SplineDoubleKeyFrame
        {
            KeyTime = GlideTime, Value = LineWidth,
            KeySpline = new KeySpline { ControlPoint1 = new(0.22, 1), ControlPoint2 = new(0.36, 1) },
        });
        Storyboard.SetTarget(glide, _place);
        Storyboard.SetTargetProperty(glide, "X");
        _glide.Children.Add(glide);

        Loaded += (_, _) => Show();
        Unloaded += (_, _) => Stop();
    }

    /// <summary>Something is being waited for.</summary>
    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    private void Show()
    {
        if (!IsActive || !IsLoaded)
        {
            if (_beganAt != 0)
            {
                _endedAt = Environment.TickCount64;
                _hadAppeared = _endedAt - _beganAt >= Patience.TotalMilliseconds;
            }
            Stop();
            return;
        }
        if (_beganAt != 0)
        {
            return;
        }
        _beganAt = Environment.TickCount64;
        _appear.Begin();
        if (_hadAppeared && _beganAt - _endedAt < SameWaitMs)
        {
            _appear.SkipToFill();
        }
        if (new UISettings().AnimationsEnabled)
        {
            _light.Opacity = 1;
            _glide.Begin();
        }
        else
        {
            _light.Opacity = 0.6;
            _place.X = 0.75 * LightWidth;
        }
    }

    private void Stop()
    {
        _beganAt = 0;
        _appear.Stop();
        _glide.Stop();
    }
}
