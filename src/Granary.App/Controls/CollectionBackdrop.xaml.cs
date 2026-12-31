using Granary.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// A collection's backdrop: its blur first, then the picture fading in over it. It holds its picture only while the page is in
/// the window, and shows nothing without a <see cref="Title"/>.
/// </summary>
public sealed partial class CollectionBackdrop : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(BrowseHeroTitle),
        typeof(CollectionBackdrop), new PropertyMetadata(null, (sender, _) => ((CollectionBackdrop)sender).Show()));

    // As the web's transition.
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(300);

    private readonly BackdropLayer _layer;
    private readonly RectangleGeometry _clip = new();

    public CollectionBackdrop()
    {
        InitializeComponent();
        _layer = new BackdropLayer(Picture, Blur, Art);
        Art.OpacityTransition = new ScalarTransition { Duration = Fade };
        Pictures.Clip = _clip;
        Visibility = Visibility.Collapsed;
        SizeChanged += (_, e) => Place(e.NewSize);
        Loaded += (_, _) => Show();
        Unloaded += (_, _) => _layer.Clear();
    }

    /// <summary>The collection whose backdrop shows; null for none.</summary>
    public BrowseHeroTitle? Title
    {
        get => (BrowseHeroTitle?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    private void Show()
    {
        Visibility = Title is null ? Visibility.Collapsed : Visibility.Visible;
        if (Title is not { } title || !IsLoaded)
        {
            _layer.Clear();
        }
        // Read again on a visit, the address is signed anew: the same picture stays. One can have its blur alone.
        else if (_layer.Title?.Pictures != title.Pictures || _layer.Title?.BackdropThumbhash != title.BackdropThumbhash)
        {
            _layer.Fill(title, BrowseHeroLayout.BackdropDecodeWidth(ActualWidth, ActualHeight), folded: false);
        }
    }

    private void Place(Size size)
    {
        var place = BrowseHeroLayout.PlaceBackdrop(size.Width, size.Height);
        Picture.Width = place.Width;
        Picture.Height = place.Height;
        Canvas.SetLeft(Picture, place.Left);
        Canvas.SetTop(Picture, place.Top);
        _clip.Rect = new Rect(0, 0, size.Width, size.Height);
        // Shown before the page was laid out, or on one that grew notably since.
        int needed = BrowseHeroLayout.BackdropDecodeWidth(size.Width, size.Height);
        if (_layer.WaitsForArt || _layer.Title is not null && BrowseHeroLayout.DecodesAgain(_layer.DecodedWidth, needed))
        {
            _layer.LoadArt(needed);
        }
    }

    private void OnArtOpened(object sender, RoutedEventArgs e) => Art.Opacity = 1;
}
