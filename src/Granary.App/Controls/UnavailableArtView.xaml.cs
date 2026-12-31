using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

public sealed partial class UnavailableArtView : UserControl
{
    public static readonly DependencyProperty ArtProperty = DependencyProperty.Register(nameof(Art), typeof(UnavailableArt), typeof(UnavailableArtView),
        new PropertyMetadata(null, OnArtChanged));

    // Pictures are made again for a width that differs by more than a tenth, as a card's (MediaCardView).
    private const double ResizeShare = 0.1;

    private CancellationTokenSource? _loading;
    private double _width;
    private double _loadedWidth;

    public UnavailableArtView()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadOnce();
        Unloaded += (_, _) =>
        {
            // An Unloaded that comes after the next Loaded, as when the page moves in the tree, changes nothing.
            if (!IsLoaded && _loading is not null)
            {
                Stop();
                _loadedWidth = 0;
            }
        };
    }

    public UnavailableArt? Art
    {
        get => (UnavailableArt?)GetValue(ArtProperty);
        set => SetValue(ArtProperty, value);
    }

    /// <summary>How much of the picture shows: a quarter for an upcoming episode, two fifths for a missing one.</summary>
    public double Strength
    {
        get => Pictures.Opacity;
        set => Pictures.Opacity = value;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            _width = availableSize.Width;
            LoadOnce();
        }
        return base.MeasureOverride(availableSize);
    }

    private static void OnArtChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (Equals(e.OldValue, e.NewValue))
        {
            return;
        }
        // A card used again for another episode shows nothing of the last one.
        var view = (UnavailableArtView)sender;
        view.Stop();
        view._loadedWidth = 0;
        view.Behind.Source = view.Picture.Source = null;
        view.Blank.Visibility = Visibility.Collapsed;
        view.LoadOnce();
    }

    private void Stop()
    {
        _loading?.Cancel();
        _loading = null;
    }

    private void LoadOnce()
    {
        if (!IsLoaded || _width <= 0 || Art is not { } art || Math.Abs(_width - _loadedWidth) <= _loadedWidth * ResizeShare)
        {
            return;
        }
        Stop();
        _loadedWidth = _width;
        _loading = new CancellationTokenSource();
        _ = LoadAsync(art, _width, _loading);
    }

    // The first of the pictures that loads.
    private async Task LoadAsync(UnavailableArt art, double width, CancellationTokenSource loading)
    {
        var cancellationToken = loading.Token;
        double scale = XamlRoot?.RasterizationScale ?? 1;
        // Not from within the measure that may have started it.
        await Task.Yield();
        if (art.Still is { } still && await GrayArtwork.LoadAsync(still, width * scale, cancellationToken) is { } own)
        {
            Show(own, null, Stretch.UniformToFill);
            return;
        }
        foreach (var poster in new[] { art.SeasonPoster, art.SeriesPoster }.OfType<Uri>().Distinct())
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            // As high as the card, two thirds of that wide.
            if (await GrayArtwork.LoadAsync(poster, width * 9 / 16 * 2 / 3 * scale, cancellationToken) is { } picture)
            {
                var behind = await GrayArtwork.LoadBlurredAsync(poster, width, cancellationToken);
                if (!cancellationToken.IsCancellationRequested)
                {
                    Show(picture, behind, Stretch.Uniform);
                }
                return;
            }
        }
        if (!cancellationToken.IsCancellationRequested)
        {
            Show(null, null, Stretch.Uniform);
        }

        void Show(ImageSource? shown, ImageSource? blurred, Stretch stretch)
        {
            _loading = null;
            Picture.Stretch = stretch;
            Picture.Source = shown;
            Behind.Source = blurred;
            Blank.Visibility = shown is null ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
