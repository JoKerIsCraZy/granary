using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// The badge settings' preview: one poster as wide as the profile's in a row, so its badges show at the size they really have.
/// It stays in sight while the settings beside it scroll (<see cref="KeepInSight"/>).
/// </summary>
public sealed partial class BadgePreviewPanel : UserControl
{
    public static readonly DependencyProperty PreviewProperty =
        DependencyProperty.Register(nameof(Preview), typeof(BadgePreviewViewModel), typeof(BadgePreviewPanel), new PropertyMetadata(null));

    private readonly CardLook _look;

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
            Poster.Width = _look.Presentation.RowCardWidth(MediaCardShape.Poster, _look.Breakpoint);
            Poster.Caption = _look.Presentation.Caption;
        }
        return base.MeasureOverride(availableSize);
    }
}
