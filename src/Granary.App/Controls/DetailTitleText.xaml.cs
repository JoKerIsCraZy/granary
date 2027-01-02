using Granary.Core.Navigation;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>A title page's name in the largest of its sizes that keeps to its lines, as the web's <c>DetailTitle</c>.</summary>
public sealed partial class DetailTitleText : UserControl
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(DetailTitleText), new PropertyMetadata("", OnChanged));

    public static readonly DependencyProperty IsSeriesProperty =
        DependencyProperty.Register(nameof(IsSeries), typeof(bool), typeof(DetailTitleText), new PropertyMetadata(false, OnChanged));

    public static readonly DependencyProperty IsEpisodeProperty =
        DependencyProperty.Register(nameof(IsEpisode), typeof(bool), typeof(DetailTitleText), new PropertyMetadata(false, OnChanged));

    public static readonly DependencyProperty IsNarrowProperty =
        DependencyProperty.Register(nameof(IsNarrow), typeof(bool), typeof(DetailTitleText), new PropertyMetadata(false, OnChanged));

    public DetailTitleText()
    {
        InitializeComponent();
        Restyle();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>A series' name, which keeps to two lines so its episodes stay on the first screen.</summary>
    public bool IsSeries
    {
        get => (bool)GetValue(IsSeriesProperty);
        set => SetValue(IsSeriesProperty, value);
    }

    /// <summary>An episode's name, smaller under its series' logo.</summary>
    public bool IsEpisode
    {
        get => (bool)GetValue(IsEpisodeProperty);
        set => SetValue(IsEpisodeProperty, value);
    }

    /// <summary>The window is under 1024 px wide.</summary>
    public bool IsNarrow
    {
        get => (bool)GetValue(IsNarrowProperty);
        set => SetValue(IsNarrowProperty, value);
    }

    // The size is chosen for the width it is measured at, so the first picture already has it.
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var step in DetailHeroLayout.TitleSteps(IsSeries, IsEpisode, IsNarrow))
        {
            Title.FontSize = step.FontSize;
            Title.LineHeight = step.LineHeight;
            Title.MaxLines = 0;
            Title.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            bool fits = step.Fits(Title.DesiredSize.Height);
            Title.MaxLines = step.MaxLines;
            if (fits)
            {
                break;
            }
        }
        return base.MeasureOverride(availableSize);
    }

    private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) => ((DetailTitleText)sender).Restyle();

    private void Restyle()
    {
        Title.Text = Text;
        Title.FontFamily = (FontFamily)Application.Current.Resources[IsEpisode ? "SiloFontBold" : "SiloFontExtraBold"];
        Title.FontWeight = IsEpisode ? FontWeights.Bold : FontWeights.ExtraBold;
        Title.CharacterSpacing = IsEpisode ? -25 : -50;
        InvalidateMeasure();
    }
}
