using Granary.Core.LiveTv;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// The tile a channel is known by, as the web's <c>ChannelBadge.tsx</c>: its logo, or its letters until the logo is in, on the
/// channel's color. A clear logo without a color of the channel's own stands on a plate that suits its art. The channel is named
/// beside it wherever it shows, so screen readers skip it.
/// </summary>
public sealed partial class TvChannelBadge : Grid
{
    public static readonly DependencyProperty ChannelProperty =
        DependencyProperty.Register(nameof(Channel), typeof(TvChannelLook), typeof(TvChannelBadge),
            new PropertyMetadata(null, (sender, _) => ((TvChannelBadge)sender).Show()));

    // The logo's room on each side.
    private const double LogoInset = 0.12;

    // Every tile asks for the logo at one size and shares it: the largest draws it about 85 px wide.
    private const double LogoWidth = 96;

    private readonly TextBlock _letters;
    private readonly Image _logo;
    private readonly Border _edge;
    private readonly TvPicture _picture;
    private double _size;

    public TvChannelBadge()
    {
        _letters = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextLineBounds = TextLineBounds.Tight,
            FontFamily = (FontFamily)Application.Current.Resources["SiloFontBold"], FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            IsTextScaleFactorEnabled = false, CharacterSpacing = -25,
        };
        _logo = new Image { Stretch = Stretch.Uniform };
        _edge = new Border { BorderThickness = new Thickness(1), IsHitTestVisible = false };
        Children.Add(_letters);
        Children.Add(_logo);
        Children.Add(_edge);
        _picture = new TvPicture(_logo, OnLogoChanged);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Resize(28, 6, 10);
        Loaded += (_, _) => ShowLogo();
        Unloaded += OnUnloaded;
    }

    /// <summary>The logo's palette is known: a program's wash behind the tile can take its color.</summary>
    internal event EventHandler? PaletteChanged;

    public TvChannelLook? Channel
    {
        get => (TvChannelLook?)GetValue(ChannelProperty);
        set => SetValue(ChannelProperty, value);
    }

    /// <summary>The tile's width and height; its corners and letters go with it, in the web's sizes.</summary>
    public double Size
    {
        get => _size;
        set
        {
            var (radius, letters) = value switch
            {
                <= 24 => (6, 9),
                <= 28 => (6, 10),
                <= 36 => (8, 12),
                <= 44 => (12, 14),
                _ => (16, 24),
            };
            Resize(value, radius, letters);
        }
    }

    /// <summary>A disc instead of a tile, as in a pill.</summary>
    public bool IsRound
    {
        get => _size > 0 && CornerRadius.TopLeft == _size / 2;
        set
        {
            if (value)
            {
                CornerRadius = _edge.CornerRadius = new CornerRadius(_size / 2);
            }
        }
    }

    /// <summary>The color the logo is mostly, as <c>#RRGGBB</c>; null until it is known, and for a channel with a color of its own.</summary>
    internal string? LogoColor { get; private set; }

    /// <summary>A tile of any other size, as over a program without a picture.</summary>
    internal void Resize(double size, double radius, double letters)
    {
        if (size == _size)
        {
            return;
        }
        _size = size;
        Width = Height = size;
        CornerRadius = _edge.CornerRadius = new CornerRadius(radius);
        _letters.FontSize = letters;
        _logo.Margin = new Thickness(size * LogoInset);
    }

    private void Show()
    {
        _letters.Text = Channel?.Monogram ?? "";
        _letters.Foreground = Channel?.Color is null ? TvLook.SecondaryInk : TvLook.White;
        _edge.BorderBrush = TvLook.Edge(Channel?.Color);
        LogoColor = null;
        ShowGround(null);
        ShowLogo();
    }

    private void ShowLogo()
    {
        if (IsLoaded)
        {
            _picture.Show(Channel?.Logo, LogoWidth);
            OnLogoChanged();
        }
    }

    // WinUI can raise Unloaded while the tile is still in the tree (DetailExtraCard): such an Unloaded changes nothing.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            _picture.Leave();
        }
    }

    private void OnLogoChanged()
    {
        _letters.Visibility = _picture.IsShown ? Visibility.Collapsed : Visibility.Visible;
        if (_picture is { IsShown: true, TriedUrl: { } shown } && Channel is { Color: null, Logo: { } logo } channel)
        {
            _ = ReadPaletteAsync(channel, logo, shown);
        }
    }

    // The server's word for the art comes first; where it has none, the logo's own pixels say it.
    private async Task ReadPaletteAsync(TvChannelLook channel, Uri logo, Uri shown)
    {
        ShowGround(channel.LogoTone);
        var palette = await LogoPalettes.GetAsync(logo, shown);
        if (ReferenceEquals(Channel, channel) && _picture.IsShown)
        {
            ShowGround(channel.LogoTone ?? palette.Tone);
            LogoColor = palette.Color;
            PaletteChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ShowGround(string? logoTone) => Background = TvLook.Tile(Channel?.Color, logoTone);
}
