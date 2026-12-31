using System.Numerics;
using Granary.Core.ViewModels.Cards;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App.Controls;

public sealed partial class OnDeckCard : UserControl
{
    public static readonly DependencyProperty CardProperty = DependencyProperty.Register(nameof(Card), typeof(MediaCard), typeof(OnDeckCard),
        new PropertyMetadata(null, (sender, _) => ((OnDeckCard)sender).Show()));

    // The web's scale-105 on the picture under the pointer.
    private const float PointedScale = 1.05f;

    // As wide as the widest card the column has room for, so a wider window shows the same picture.
    private const int DecodeWidth = 280;

    public OnDeckCard()
    {
        InitializeComponent();
    }

    public MediaCard? Card
    {
        get => (MediaCard?)GetValue(CardProperty);
        set => SetValue(CardProperty, value);
    }

    /// <summary>The mouse is on the card, its lines included.</summary>
    public bool IsPointedAt
    {
        get;
        set
        {
            field = value;
            PointedLayer.Opacity = value ? 1 : 0;
            Art.Scale = value ? new Vector3(PointedScale, PointedScale, 1) : Vector3.One;
        }
    }

    // The picture is 16:9 of the width the card is measured at (AGENTS.md, items of an ItemsRepeater).
    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width))
        {
            Picture.Height = Math.Round(availableSize.Width * 9 / 16);
        }
        return base.MeasureOverride(availableSize);
    }

    private void OnArtSizeChanged(object sender, SizeChangedEventArgs e) =>
        Art.CenterPoint = new Vector3((float)(e.NewSize.Width / 2), (float)(e.NewSize.Height / 2), 0);

    private void Show()
    {
        var card = Card;
        Blur.Source = Thumbhashes.Get(card?.ImageThumbhash);
        Art.Source = Artwork.Load(card?.ImageUrl, DecodeWidth);
        NoImageText.Visibility = card is { ImageUrl: null } ? Visibility.Visible : Visibility.Collapsed;
        Progress.Value = card?.Progress ?? 0;
        Progress.Visibility = card?.Progress is > 0 ? Visibility.Visible : Visibility.Collapsed;
        TitleText.Text = card?.Title ?? "";
        ShowLine(EpisodeText, card?.Subtitle);
        ShowLine(LeftText, card?.Caption);
    }

    private static void ShowLine(TextBlock line, string? text)
    {
        line.Text = text ?? "";
        line.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
