using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// The place of a channel that is still being read, as the web's skeletons of On Now: a picture with two bars under it, or a
/// row's bar. Screen readers skip it.
/// </summary>
public sealed partial class TvSkeleton : Grid
{
    private const double PictureRatio = 9.0 / 16;
    private const double RowHeight = 56;
    private const double FirstBar = 0.4;
    private const double SecondBar = 0.8;

    private readonly Border _picture;
    private readonly Border _first;
    private readonly Border _second;
    private bool _isRow;

    public TvSkeleton()
    {
        VerticalAlignment = VerticalAlignment.Top;
        IsHitTestVisible = false;
        RowSpacing = 8;
        for (int i = 0; i < 3; i++)
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        _picture = Bar(0, RowHeight, 12);
        _first = Bar(1, 16, 4);
        _second = Bar(2, 20, 4);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Loaded += (_, _) => SkeletonPulse.Start(this);
    }

    /// <summary>The place of a row instead of a card's.</summary>
    public bool IsRow
    {
        get => _isRow;
        set
        {
            _isRow = value;
            RowSpacing = value ? 0 : 8;
            _first.Visibility = _second.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            _picture.Height = _isRow ? RowHeight : availableSize.Width * PictureRatio;
            _first.Width = availableSize.Width * FirstBar;
            _second.Width = availableSize.Width * SecondBar;
        }
        return base.MeasureOverride(availableSize);
    }

    private Border Bar(int row, double height, double radius)
    {
        var bar = new Border
        {
            Height = height, CornerRadius = new CornerRadius(radius), Background = (Brush)Application.Current.Resources["SiloSurfaceRaisedBrush"],
            HorizontalAlignment = row == 0 ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
        };
        SetRow(bar, row);
        Children.Add(bar);
        return bar;
    }
}
