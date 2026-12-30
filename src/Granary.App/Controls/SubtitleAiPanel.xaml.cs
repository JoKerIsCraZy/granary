using Granary.Core.ViewModels.Player;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls;

/// <summary>Back or a click beside the card closes the panel. Only Cancel asks the server to stop a job.</summary>
public sealed partial class SubtitleAiPanel : UserControl
{
    public SubtitleAiPanel() => InitializeComponent();

    public SubtitleAiViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    public void FocusFirst() => DispatcherQueue.TryEnqueue(() =>
    {
        if (ViewModel is { IsVisible: true } dialog)
        {
            Control target = dialog.IsBusy ? CloseButton : SourcePicker;
            target.Focus(FocusState.Programmatic);
        }
    });

    public Visibility Shows(string text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility Hides(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public bool Not(bool value) => !value;

    public Brush QuotaBrush(bool exhausted) => new SolidColorBrush(exhausted
        ? Color.FromArgb(0xE6, 0xFC, 0xD3, 0x4D) : Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));

    private void OnFromAudio(object sender, RoutedEventArgs e) => ViewModel?.FromAudio = true;

    private void OnFromSubtitles(object sender, RoutedEventArgs e) => ViewModel?.FromAudio = false;

    private void OnBackdropTapped(object sender, TappedRoutedEventArgs e) => ViewModel?.CloseCommand.Execute(null);

    private void OnCardTapped(object sender, TappedRoutedEventArgs e) => e.Handled = true;

    private void OnPanelKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel is { IsVisible: true } dialog && BackKeys.IsBack(e.Key, XamlRoot, e.OriginalSource) && !e.KeyStatus.WasKeyDown)
        {
            e.Handled = true;
            dialog.CloseCommand.Execute(null);
        }
    }
}
