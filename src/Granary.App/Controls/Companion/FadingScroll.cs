using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Windows.Foundation;

namespace Granary.App.Controls.Companion;

/// <summary>
/// A list that scrolls, whose top and bottom fade into the panel while more lies past them (the web's <c>ScrollFade.tsx</c>),
/// so that one cut off by a header or the tabs reads as one that goes on.
/// </summary>
[ContentProperty(Name = nameof(Body))]
public sealed partial class FadingScroll : Grid
{
    public static readonly DependencyProperty BodyProperty = DependencyProperty.Register(nameof(Body), typeof(FrameworkElement),
        typeof(FadingScroll), new PropertyMetadata(null, (sender, e) => ((FadingScroll)sender).Show((FrameworkElement?)e.NewValue)));

    private readonly ScrollViewer _scroller;
    private readonly Border _top = EdgeFade.Make(FadeSide.Top, EdgeFade.ColorOf("SiloHudPanelBrush"));
    private readonly Border _bottom = EdgeFade.Make(FadeSide.Bottom, EdgeFade.ColorOf("SiloHudPanelBrush"));

    public FadingScroll()
    {
        _scroller = new ScrollViewer
        {
            IsTabStop = false,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        Children.Add(_scroller);
        Children.Add(_top);
        Children.Add(_bottom);
        _scroller.ViewChanged += (_, _) => ShowFades();
        _scroller.SizeChanged += (_, _) => ShowFades();
    }

    /// <summary>What scrolls.</summary>
    public FrameworkElement? Body
    {
        get => (FrameworkElement?)GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    private void Show(FrameworkElement? body)
    {
        if (_scroller.Content is FrameworkElement before)
        {
            before.SizeChanged -= OnBodySizeChanged;
            before.BringIntoViewRequested -= OnBringIntoViewRequested;
        }
        _scroller.Content = body;
        if (body is not null)
        {
            body.SizeChanged += OnBodySizeChanged;
            // On the body: the scroller itself answers it before anything around it hears of it.
            body.BringIntoViewRequested += OnBringIntoViewRequested;
        }
    }

    private void OnBodySizeChanged(object sender, SizeChangedEventArgs e) => ShowFades();

    private void ShowFades()
    {
        _top.Opacity = _scroller.VerticalOffset > 1 ? 1 : 0;
        _bottom.Opacity = _scroller.ScrollableHeight - _scroller.VerticalOffset > 1 ? 1 : 0;
    }

    // A row reached by keyboard, or the source a number in an answer names, comes to rest clear of both fades.
    private void OnBringIntoViewRequested(UIElement sender, BringIntoViewRequestedEventArgs e)
    {
        var target = e.TargetRect;
        e.TargetRect = new Rect(target.X, target.Y - EdgeFade.Depth, target.Width, target.Height + 2 * EdgeFade.Depth);
    }
}
