using Granary.Core.LiveTv;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// A program's picture in a 16:9 box as wide as it is given, as the web's <c>ProgramArtwork.tsx</c>: its backdrop or its
/// guide's picture, else its poster whole over a blur of itself. While there is none, and for good without one, the box is
/// washed in the channel's color under its logo or its letters. The title is always in text beside it.
/// </summary>
public sealed partial class TvProgramArtwork : Grid
{
    public static readonly DependencyProperty ArtworkProperty =
        DependencyProperty.Register(nameof(Artwork), typeof(TvArtworkLook), typeof(TvProgramArtwork),
            new PropertyMetadata(null, (sender, _) => ((TvProgramArtwork)sender).Show()));

    private const double Ratio = 9.0 / 16;

    // A poster stands whole in the box, this far from its top and bottom.
    private const double PosterInset = 8;
    private const double PosterRatio = 2.0 / 3;

    // The logo's tile and the letters on the wash, by the box's width (the web's min(7rem, 46cqw) and clamp(1rem, 22cqw, 3.5rem)).
    private const double MostTile = 112;
    private const double TileShare = 0.46;
    private const double TileCorner = 0.22;
    private const double LeastLetters = 16;
    private const double MostLetters = 56;
    private const double LettersShare = 0.22;

    private readonly Image _blur = new() { Stretch = Stretch.UniformToFill };
    private readonly Grid _wash = new();
    private readonly Border _washLight = new();
    private readonly TextBlock _letters;
    private readonly TvChannelBadge _tile = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Image _image = new();
    private readonly TvPicture _picture;
    private double _width;
    private bool _loadQueued;

    public TvProgramArtwork()
    {
        _letters = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextLineBounds = TextLineBounds.Tight,
            FontFamily = (FontFamily)Application.Current.Resources["SiloFontExtraBold"], FontWeight = Microsoft.UI.Text.FontWeights.ExtraBold,
            IsTextScaleFactorEnabled = false, CharacterSpacing = -25,
        };
        Background = TvLook.Solid(TvLook.Secondary);
        IsHitTestVisible = false;
        _wash.Children.Add(_washLight);
        _wash.Children.Add(_letters);
        _wash.Children.Add(_tile);
        Children.Add(_blur);
        Children.Add(_wash);
        Children.Add(_image);
        _picture = new TvPicture(_image, ShowWash);
        _tile.PaletteChanged += (_, _) => PaintWash();
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Loaded += (_, _) => QueuePicture();
        Unloaded += OnUnloaded;
    }

    public TvArtworkLook? Artwork
    {
        get => (TvArtworkLook?)GetValue(ArtworkProperty);
        set => SetValue(ArtworkProperty, value);
    }

    // A guide's picture is a wide still, drawn as a backdrop is; the library's poster comes before it.
    private Uri? Wide => Artwork is { } artwork ? artwork.Backdrop ?? (artwork.Poster is null ? artwork.Picture : null) : null;

    // Sized by the width it is measured at (AGENTS.md, "Items of an ItemsRepeater").
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = availableSize.Width;
        if (!double.IsFinite(width) || width <= 0)
        {
            return base.MeasureOverride(availableSize);
        }
        if (width != _width)
        {
            _width = width;
            double tile = Math.Min(MostTile, width * TileShare);
            _tile.Resize(tile, tile * TileCorner, Math.Max(9, tile * 0.3));
            _letters.FontSize = Math.Clamp(width * LettersShare, LeastLetters, MostLetters);
            QueuePicture();
        }
        var size = new Size(width, width * Ratio);
        base.MeasureOverride(size);
        return size;
    }

    private void Show()
    {
        var artwork = Artwork;
        bool isWide = Wide is not null;
        _blur.Source = Thumbhashes.Get(isWide ? artwork?.BackdropThumbhash : artwork?.PosterThumbhash);
        _image.Stretch = isWide ? Stretch.UniformToFill : Stretch.Uniform;
        _image.Margin = isWide ? default : new Thickness(0, PosterInset, 0, PosterInset);
        var channel = artwork?.Channel;
        _tile.Channel = channel;
        _tile.Visibility = channel?.Logo is null ? Visibility.Collapsed : Visibility.Visible;
        _letters.Text = channel?.Logo is null ? channel?.Monogram ?? "" : "";
        PaintWash();
        ShowWash();
        QueuePicture();
    }

    // Under a picture there is no wash, nor where a blur of it already stands in for one on its way.
    private void ShowWash() => _wash.Visibility = _picture.IsShown || _blur.Source is not null ? Visibility.Collapsed : Visibility.Visible;

    // The channel's color, else its logo's, else one of the theme's by its name.
    private void PaintWash()
    {
        if (Artwork?.Channel is not { } channel)
        {
            return;
        }
        var color = channel.Color ?? (channel.Logo is null ? TvChannelColors.ByName(channel.Name) : null);
        var (ground, light) = TvLook.Wash(color?.Tile ?? _tile.LogoColor);
        _wash.Background = ground;
        _washLight.Background = light;
        _letters.Foreground = TvLook.WashLetters(color);
    }

    // After the layout pass: a source set while measuring would start another one.
    private void QueuePicture()
    {
        if (_loadQueued || _width <= 0 || !IsLoaded)
        {
            return;
        }
        _loadQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _loadQueued = false;
            if (IsLoaded)
            {
                var wide = Wide;
                _picture.Show(wide ?? Artwork?.Poster, wide is not null ? _width : ((_width * Ratio) - (2 * PosterInset)) * PosterRatio);
                ShowWash();
            }
        });
    }

    // WinUI can raise Unloaded while the picture is still in the tree (DetailExtraCard): such an Unloaded changes nothing.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            _picture.Leave();
        }
    }
}
