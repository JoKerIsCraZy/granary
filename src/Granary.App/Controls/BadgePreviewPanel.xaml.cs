using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// The badge settings' preview: one poster as wide as the profile's in a row, so its badges show at the size they really have;
/// narrower only where its panel has no room for that.
/// It stays in sight while the settings beside it scroll (<see cref="KeepInSight"/>).
/// </summary>
public sealed partial class BadgePreviewPanel : UserControl
{
    public static readonly DependencyProperty PreviewProperty =
        DependencyProperty.Register(nameof(Preview), typeof(BadgePreviewViewModel), typeof(BadgePreviewPanel), new PropertyMetadata(null));

    private readonly CardLook _look;
    private double _rowWidth;

    public BadgePreviewPanel()
    {
        InitializeComponent();
        _look = new CardLook(this);
    }

    public BadgePreviewViewModel? Preview
    {
        get => (BadgePreviewViewModel?)GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    /// <summary>The poster goes down <paramref name="column"/>, the settings' height, as the page scrolls.</summary>
    public void KeepInSight(FrameworkElement column) => StickyInScroll.Keep(Panel, column);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_look.Update())
        {
            _rowWidth = _look.Presentation.RowCardWidth(MediaCardShape.Poster, _look.Breakpoint);
            Poster.Caption = _look.Presentation.Caption;
        }
        double frame = Panel.Padding.Left + Panel.Padding.Right + Panel.BorderThickness.Left + Panel.BorderThickness.Right;
        double width = Math.Min(_rowWidth, Math.Max(0, availableSize.Width - frame));
        if (Poster.Width != width)
        {
            Poster.Width = width;
        }
        return base.MeasureOverride(availableSize);
    }
}
