using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>Picks one of the server's images for a badge's icon, and one for each value it can say.</summary>
public sealed partial class BadgeImagesPanel : UserControl
{
    public static readonly DependencyProperty ImagesProperty =
        DependencyProperty.Register(nameof(Images), typeof(BadgeImagesViewModel), typeof(BadgeImagesPanel), new PropertyMetadata(null));

    public BadgeImagesPanel() => InitializeComponent();

    public BadgeImagesViewModel? Images
    {
        get => (BadgeImagesViewModel?)GetValue(ImagesProperty);
        set => SetValue(ImagesProperty, value);
    }

    private void OnValueChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            Suggest(sender);
        }
    }

    private void OnValueFocused(object sender, RoutedEventArgs e) => Suggest((AutoSuggestBox)sender);

    private void Suggest(AutoSuggestBox box)
    {
        Images?.Suggest(box.Text);
        box.IsSuggestionListOpen = Images?.Suggestions.Count > 0;
    }
}
