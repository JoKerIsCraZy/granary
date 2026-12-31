using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// How far a program is, as the web's 4 px bar. The words beside it say how long is left, so screen readers skip it.
/// </summary>
public sealed partial class TvProgressBar : Grid
{
    public static readonly DependencyProperty PositionProperty =
        DependencyProperty.Register(nameof(Position), typeof(double), typeof(TvProgressBar), new PropertyMetadata(0.0, (sender, _) => ((TvProgressBar)sender).Fit()));

    public static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(TvProgressBar),
            new PropertyMetadata(null, (sender, e) => ((TvProgressBar)sender)._fill.Background = (Brush?)e.NewValue));

    private readonly Border _fill = new();
    private readonly ColumnDefinition _done = new();
    private readonly ColumnDefinition _left = new();

    public TvProgressBar()
    {
        Height = 4;
        IsHitTestVisible = false;
        ColumnDefinitions.Add(_done);
        ColumnDefinitions.Add(_left);
        Children.Add(_fill);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Fit();
    }

    /// <summary>0 to 1.</summary>
    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>Its ends are round, as on a page; over a picture's edge they are square.</summary>
    public bool IsRound
    {
        get => _fill.CornerRadius != default;
        set => CornerRadius = _fill.CornerRadius = value ? new CornerRadius(2) : default;
    }

    private void Fit()
    {
        double position = Math.Clamp(Position, 0, 1);
        _done.Width = new GridLength(position, GridUnitType.Star);
        _left.Width = new GridLength(1 - position, GridUnitType.Star);
    }
}
