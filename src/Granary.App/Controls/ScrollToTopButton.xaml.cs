using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Windows.UI.ViewManagement;

namespace Granary.App.Controls;

/// <summary>Takes a long page back to its top, as the web's <c>ScrollToTopButton</c>; shows once the page is scrolled down.</summary>
public sealed partial class ScrollToTopButton : UserControl
{
    public static readonly DependencyProperty ScrollerProperty = DependencyProperty.Register(nameof(Scroller), typeof(ScrollViewer),
        typeof(ScrollToTopButton), new PropertyMetadata(null, (sender, e) => ((ScrollToTopButton)sender).Follow(e.OldValue as ScrollViewer)));

    // The web's: past 600 px, faded in and out in 150 ms.
    private const double ShownPast = 600;

    // Glides from no further than this many pages. Gliding past thousands of titles laid them all out and asked for each
    // stretch of the library on the way.
    private const double GlidesWithin = 3;

    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(150);

    private readonly bool _animates = new UISettings().AnimationsEnabled;

    public ScrollToTopButton()
    {
        InitializeComponent();
        if (_animates)
        {
            ElementCompositionPreview.SetImplicitShowAnimation(Up, FadeTo(1));
            ElementCompositionPreview.SetImplicitHideAnimation(Up, FadeTo(0));
        }
    }

    /// <summary>What it scrolls.</summary>
    public ScrollViewer? Scroller
    {
        get => (ScrollViewer?)GetValue(ScrollerProperty);
        set => SetValue(ScrollerProperty, value);
    }

    private void Follow(ScrollViewer? before)
    {
        if (before is not null)
        {
            before.ViewChanged -= OnViewChanged;
        }
        if (Scroller is { } scroller)
        {
            scroller.ViewChanged += OnViewChanged;
        }
        Show(isMoving: false);
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e) => Show(e.IsIntermediate);

    // It stayed only for the focus it had: a page that is near its top by now has no use for it.
    private void OnFocusLeft(object sender, RoutedEventArgs e) => Show(isMoving: false);

    private void Show(bool isMoving)
    {
        bool isDown = Scroller?.VerticalOffset > ShownPast;
        if (isDown == (Up.Visibility == Visibility.Visible))
        {
            return;
        }
        if (!isDown && Up.FocusState != FocusState.Unfocused)
        {
            // A keyboard's or controller's focus goes on to the top of the page, once that is reached: moved from further down,
            // it would pull the page up with it.
            if (isMoving || Scroller?.VerticalOffset > 0)
            {
                return;
            }
            (FocusManager.FindFirstFocusableElement(Scroller) as Control)?.Focus(Up.FocusState);
        }
        Up.Visibility = isDown ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnClick(object sender, RoutedEventArgs e)
    {
        if (Scroller is { } scroller)
        {
            bool isNear = scroller.VerticalOffset <= GlidesWithin * scroller.ViewportHeight;
            scroller.ChangeView(null, 0, null, disableAnimation: !(_animates && isNear));
        }
    }

    private Microsoft.UI.Composition.ScalarKeyFrameAnimation FadeTo(float opacity)
    {
        var fade = ElementCompositionPreview.GetElementVisual(this).Compositor.CreateScalarKeyFrameAnimation();
        fade.Target = nameof(Microsoft.UI.Composition.Visual.Opacity);
        fade.InsertKeyFrame(0, 1 - opacity);
        fade.InsertKeyFrame(1, opacity);
        fade.Duration = Fade;
        return fade;
    }
}
