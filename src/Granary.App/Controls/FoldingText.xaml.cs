using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>A description with More and Less, on title pages, in a season's panel and on a collection's page.</summary>
public sealed partial class FoldingText : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(FoldingText),
        new PropertyMetadata("", (sender, _) => ((FoldingText)sender).Fold()));

    public static readonly DependencyProperty FoldsProperty = DependencyProperty.Register(nameof(Folds), typeof(bool), typeof(FoldingText),
        new PropertyMetadata(true, (sender, _) => ((FoldingText)sender).Fold()));

    // The web's clamp.
    private const int FoldedLines = 3;

    private bool _isUnfolded;

    public FoldingText() => InitializeComponent();

    /// <summary>The description, with its line breaks.</summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>False for a text that always shows whole, such as a movie's.</summary>
    public bool Folds
    {
        get => (bool)GetValue(FoldsProperty);
        set => SetValue(FoldsProperty, value);
    }

    // Another description starts folded.
    private void Fold()
    {
        _isUnfolded = false;
        ShowLines();
    }

    private void OnBodyTrimmed(TextBlock sender, IsTextTrimmedChangedEventArgs args) => ShowMore();

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        _isUnfolded = !_isUnfolded;
        ShowLines();
    }

    private void ShowLines()
    {
        Body.MaxLines = Folds && !_isUnfolded ? FoldedLines : 0;
        ShowMore();
    }

    // Unfolded, nothing is cut off, and Less stays to fold it again.
    private void ShowMore()
    {
        MoreButton.Content = AppText.Get(_isUnfolded ? "web.detail.overview.less" : "web.detail.overview.more");
        MoreButton.Visibility = Folds && (_isUnfolded || Body.IsTextTrimmed) ? Visibility.Visible : Visibility.Collapsed;
    }
}
