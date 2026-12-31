using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls.LiveTv;

/// <summary>The channel this PC watched last, as a panel above the lineup.</summary>
public sealed partial class ContinueChannel : UserControl
{
    public static readonly DependencyProperty ContinueProperty =
        DependencyProperty.Register(nameof(Continue), typeof(ContinueChannelViewModel), typeof(ContinueChannel), new PropertyMetadata(null));

    // The web's sm and lg breakpoints, by the panel's own width: the picture over all of a narrower one, the buttons below the words.
    private const double WidePictureFrom = 640;
    private const double ButtonsBesideFrom = 960;
    private const double PictureShare = 0.62;
    private const double MostWords = 672;

    private static readonly Color Shade = Color.FromArgb(0xFF, 0x1C, 0x1C, 0x20);

    public ContinueChannel() => InitializeComponent();

    public ContinueChannelViewModel? Continue
    {
        get => (ContinueChannelViewModel?)GetValue(ContinueProperty);
        set => SetValue(ContinueProperty, value);
    }

    // The picture covers its part of the panel at the height the words give it, cut at the top and the foot.
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = Panel.ActualWidth;
        double height = Body.ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }
        bool isWide = width >= WidePictureFrom;
        bool isBeside = width >= ButtonsBesideFrom;
        Body.Padding = new Thickness(isWide ? 24 : 16);
        Grid.SetColumnSpan(Words, isBeside ? 1 : 2);
        Grid.SetRow(Actions, isBeside ? 0 : 1);
        Grid.SetColumn(Actions, isBeside ? 1 : 0);
        Grid.SetColumnSpan(Actions, isBeside ? 1 : 2);
        Words.MaxWidth = isBeside ? MostWords : double.PositiveInfinity;
        ShadeMiddle.Color = Shade with { A = (byte)(isWide ? 0xCC : 0xD1) };
        ShadeEnd.Color = Shade with { A = (byte)(isWide ? 0x59 : 0xB3) };
        Picture.Width = isWide ? width * PictureShare : width;
        Picture.Height = height;
        Artwork.Width = Math.Max(Picture.Width, height * 16 / 9);
    }

    // Instance methods because x:Bind function bindings call them on the control; one per target type.

    public string Upper(string key) => AppText.Upper(AppText.Get(key));

    public double HeadingSize(bool isUnlisted) => isUnlisted ? 20 : 24;

    public Brush HeadingBrush(bool isUnlisted) => (Brush)Application.Current.Resources[isUnlisted ? "SiloMutedBrush" : "SiloForegroundBrush"];

    public Visibility SaysNext(OnNowText text) => !text.HasProgram && text.NextHeading.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Brush Accent(TvChannelLook channel) => TvLook.Accent(channel.Color);
}
