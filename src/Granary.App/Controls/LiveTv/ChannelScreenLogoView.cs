using System.Numerics;
using Granary.Core.LiveTv.Watch;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// A channel's logo over its picture, as the web's <c>OnScreenLogo.tsx</c>: in its corner of the picture, as strong as its
/// settings say, in its colors or white, with a thin dark edge that keeps it readable. It fades in and out. It fills the
/// player and takes no pointer, focus or place with screen readers: the channel is named elsewhere. A logo that does not load
/// is left out.
/// </summary>
internal sealed partial class ChannelScreenLogoView : Grid
{
    private static readonly TimeSpan FadeTime = TimeSpan.FromSeconds(1);

    // The web's drop-shadow of 0.15 % of the frame's width: CSS blurs by half of it, a DropShadow by a third of its radius.
    private const double ShadowBlur = 0.00225;

    private static readonly Color ShadowColor = Color.FromArgb(0x73, 0, 0, 0);

    private readonly Grid _box;
    private readonly Grid _ground;
    private readonly Image _image;
    private readonly TvPicture _picture;
    private readonly Visual _boxVisual;
    private readonly Visual _imageVisual;
    private readonly CompositionEasingFunction _ease;
    private SpriteVisual? _sprite;
    private CompositionBrush? _white;
    private ChannelScreenLogo? _logo;
    private ScreenLogoStep _step;
    private double _aspect;
    private double _frameWidth;
    private bool _fills;
    private bool _isUp;
    private double _shownOpacity;
    private Vector3 _shownShift;

    public ChannelScreenLogoView()
    {
        IsHitTestVisible = false;
        // The logo's corner is the screen's own, also in a language written from the right.
        FlowDirection = FlowDirection.LeftToRight;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        _image = new Image { Stretch = Stretch.Uniform };
        _ground = new Grid();
        _box = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
        _box.Children.Add(_ground);
        _box.Children.Add(_image);
        Children.Add(_box);
        AutomationProperties.SetAccessibilityView(_image, AccessibilityView.Raw);
        _picture = new TvPicture(_image, OnPictureChanged);
        _boxVisual = ElementCompositionPreview.GetElementVisual(_box);
        _imageVisual = ElementCompositionPreview.GetElementVisual(_image);
        ElementCompositionPreview.SetIsTranslationEnabled(_box, true);
        _boxVisual.Opacity = 0;
        // CSS's ease-in-out.
        _ease = _boxVisual.Compositor.CreateCubicBezierEasingFunction(new Vector2(0.42f, 0), new Vector2(0.58f, 1));
        _image.SizeChanged += (_, e) => Fit(e.NewSize.Width, e.NewSize.Height);
        SizeChanged += (_, _) => Place();
        Unloaded += (_, _) => _picture.Leave();
    }

    /// <summary>Shows <paramref name="logo"/> over a picture of this shape; null takes the last one away at once.</summary>
    /// <param name="aspect">The picture's width over its height; 0 while it is not known.</param>
    /// <param name="fills">The picture is cut to fill the player.</param>
    public void Show(ChannelScreenLogo? logo, bool isUp, ScreenLogoStep step, double aspect, bool fills)
    {
        bool isPlaced = logo == _logo && aspect.Equals(_aspect) && fills == _fills;
        (_logo, _isUp, _step, _aspect, _fills) = (logo, isUp, step, aspect, fills);
        if (isPlaced)
        {
            Move();
        }
        else
        {
            Place();
        }
    }

    // Where the logo stands, and how large.
    private void Place()
    {
        if (_logo is not { } logo || ScreenLogos.Place(logo.Logo, ActualWidth, ActualHeight, _aspect, _fills) is not { } place)
        {
            _box.Visibility = Visibility.Collapsed;
            _picture.Show(null, 0);
            Settle(0, _shownShift);
            return;
        }
        _box.Width = _box.Height = place.Side;
        _box.Margin = new Thickness(place.X, place.Y, 0, 0);
        _box.Visibility = Visibility.Visible;
        _image.HorizontalAlignment = _ground.HorizontalAlignment = ScreenLogos.IsLeft(logo.Logo) ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        _image.VerticalAlignment = _ground.VerticalAlignment = ScreenLogos.IsTop(logo.Logo) ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        _frameWidth = place.FrameWidth;
        _picture.Show(logo.Url, place.Side);
        Paint();
        Move();
    }

    // The dark edge has the logo's shape. In white the shape is all there is: it is painted, and the image itself stays unseen.
    private void Paint()
    {
        if (_logo is not { } logo || !_picture.IsShown)
        {
            return;
        }
        var compositor = _boxVisual.Compositor;
        if (_sprite is null)
        {
            var shape = _image.GetAlphaMask();
            var shadow = compositor.CreateDropShadow();
            shadow.Color = ShadowColor;
            shadow.Mask = shape;
            var white = compositor.CreateMaskBrush();
            white.Source = compositor.CreateColorBrush(Colors.White);
            white.Mask = shape;
            _white = white;
            _sprite = compositor.CreateSpriteVisual();
            _sprite.Shadow = shadow;
            ElementCompositionPreview.SetElementChildVisual(_ground, _sprite);
            Fit(_image.ActualWidth, _image.ActualHeight);
        }
        ((DropShadow)_sprite.Shadow).BlurRadius = (float)(_frameWidth * ShadowBlur);
        bool isWhite = logo.Logo.Style == "white";
        _sprite.Brush = isWhite ? _white : null;
        _imageVisual.Opacity = isWhite ? 0 : 1;
    }

    // The shape stands exactly behind the image, which is only as large as its own proportions make it.
    private void Fit(double width, double height)
    {
        _ground.Width = width;
        _ground.Height = height;
        if (_sprite is { } sprite)
        {
            sprite.Size = new Vector2((float)width, (float)height);
        }
    }

    private void OnPictureChanged()
    {
        Paint();
        Move();
    }

    private void Move()
    {
        if (_logo is not { } logo || _box.Visibility == Visibility.Collapsed)
        {
            return;
        }
        double opacity = _isUp && _picture.IsShown ? logo.Logo.OpacityPercent / 100.0 : 0;
        double part = _frameWidth * ScreenLogoStep.Part;
        var shift = new Vector3((float)(_step.X * part), (float)(_step.Y * part), 0);
        if (opacity.Equals(_shownOpacity) && shift == _shownShift)
        {
            return;
        }
        if (!new UISettings().AnimationsEnabled)
        {
            Settle(opacity, shift);
            return;
        }
        (_shownOpacity, _shownShift) = (opacity, shift);
        var fade = _boxVisual.Compositor.CreateScalarKeyFrameAnimation();
        fade.Duration = FadeTime;
        fade.InsertKeyFrame(1, (float)opacity, _ease);
        _boxVisual.StartAnimation("Opacity", fade);
        var glide = _boxVisual.Compositor.CreateVector3KeyFrameAnimation();
        glide.Duration = FadeTime;
        glide.InsertKeyFrame(1, shift, _ease);
        _boxVisual.StartAnimation("Translation", glide);
    }

    // At once, as when it left with the picture.
    private void Settle(double opacity, Vector3 shift)
    {
        (_shownOpacity, _shownShift) = (opacity, shift);
        _boxVisual.StopAnimation("Opacity");
        _boxVisual.StopAnimation("Translation");
        _boxVisual.Opacity = (float)opacity;
        _boxVisual.Properties.InsertVector3("Translation", shift);
    }
}
