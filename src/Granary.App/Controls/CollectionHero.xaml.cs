using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>A collection page's name, description and buttons, as the web's <c>CollectionPageHero</c>.</summary>
public sealed partial class CollectionHero : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(CollectionHero), new PropertyMetadata(""));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(nameof(Description), typeof(string),
        typeof(CollectionHero), new PropertyMetadata("", (sender, _) => ((CollectionHero)sender).Fold()));

    public static readonly DependencyProperty BylineProperty = DependencyProperty.Register(nameof(Byline), typeof(IReadOnlyList<TextRun>),
        typeof(CollectionHero), new PropertyMetadata(null, (sender, _) => ((CollectionHero)sender).ShowByline()));

    public static readonly DependencyProperty ActionsProperty =
        DependencyProperty.Register(nameof(Actions), typeof(object), typeof(CollectionHero), new PropertyMetadata(null));

    // The web's clamp.
    private const int FoldedLines = 3;

    private bool _isUnfolded;

    public CollectionHero()
    {
        InitializeComponent();
        // The web's eyebrow, in capitals as its CSS shows it.
        Eyebrow.Text = AppText.Upper(AppText.Get("collections.collection"));
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The collection's description with its line breaks; empty without one.</summary>
    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>"by Mara · Read-only"; empty shows no line. What is tagged <c>name</c> stands out.</summary>
    public IReadOnlyList<TextRun>? Byline
    {
        get => (IReadOnlyList<TextRun>?)GetValue(BylineProperty);
        set => SetValue(BylineProperty, value);
    }

    /// <summary>The page's buttons.</summary>
    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    public Visibility Shows(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    private void ShowByline()
    {
        BylineText.Inlines.Clear();
        foreach (var run in Byline ?? [])
        {
            var inline = new Run { Text = run.Text };
            if (run.Tags.Contains("name"))
            {
                inline.FontFamily = (FontFamily)Application.Current.Resources["SiloFontMedium"];
                inline.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
                inline.Foreground = (Brush)Application.Current.Resources["SiloForegroundBrush"];
            }
            BylineText.Inlines.Add(inline);
        }
        BylineText.Visibility = BylineText.Inlines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Another description starts folded.
    private void Fold()
    {
        _isUnfolded = false;
        DescriptionText.MaxLines = FoldedLines;
        ShowMore();
    }

    private void OnDescriptionTrimmed(TextBlock sender, IsTextTrimmedChangedEventArgs args) => ShowMore();

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        _isUnfolded = !_isUnfolded;
        DescriptionText.MaxLines = _isUnfolded ? 0 : FoldedLines;
        ShowMore();
    }

    // Unfolded, nothing is cut off, and Less stays to fold it again.
    private void ShowMore()
    {
        MoreButton.Content = AppText.Get(_isUnfolded ? "web.detail.overview.less" : "web.detail.overview.more");
        MoreButton.Visibility = _isUnfolded || DescriptionText.IsTextTrimmed ? Visibility.Visible : Visibility.Collapsed;
    }
}
