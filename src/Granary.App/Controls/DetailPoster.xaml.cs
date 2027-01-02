using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>A title's cover beside its text, on <see cref="DetailHero"/> and <see cref="Views.TitlePage"/>.</summary>
public sealed partial class DetailPoster : UserControl
{
    public static readonly DependencyProperty UrlProperty =
        DependencyProperty.Register(nameof(Url), typeof(Uri), typeof(DetailPoster), new PropertyMetadata(null, (sender, _) => ((DetailPoster)sender).Show()));

    public static readonly DependencyProperty ThumbhashProperty = DependencyProperty.Register(nameof(Thumbhash), typeof(string), typeof(DetailPoster),
        new PropertyMetadata("", (sender, _) => ((DetailPoster)sender).Blur.Source = Thumbhashes.Get(((DetailPoster)sender).Thumbhash)));

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(DetailPoster), new PropertyMetadata(""));

    // As wide as the cover stands; the loader takes the display's scale into account.
    private const int DecodeWidth = 220;

    public DetailPoster()
    {
        InitializeComponent();
        Show();
    }

    /// <summary>The cover; null for a title without one, whose place shows <see cref="Title"/>.</summary>
    public Uri? Url
    {
        get => (Uri?)GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    /// <summary>The cover's blurred placeholder; empty for none.</summary>
    public string Thumbhash
    {
        get => (string)GetValue(ThumbhashProperty);
        set => SetValue(ThumbhashProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    private void Show()
    {
        Picture.Opacity = 0;
        Picture.Source = Artwork.Load(Url, DecodeWidth);
        ShowTitle(Picture.Source is null);
    }

    private void OnPictureOpened(object sender, RoutedEventArgs e) => Picture.Opacity = 1;

    private void OnPictureFailed(object sender, ExceptionRoutedEventArgs e) => ShowTitle(true);

    private void ShowTitle(bool shows)
    {
        Placeholder.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        Blur.Visibility = shows ? Visibility.Collapsed : Visibility.Visible;
    }
}
