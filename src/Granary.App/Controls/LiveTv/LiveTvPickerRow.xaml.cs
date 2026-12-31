using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI.Text;

namespace Granary.App.Controls.LiveTv;

/// <summary>A line of the picker, in the app's colors or the player's.</summary>
public sealed partial class LiveTvPickerRow : UserControl
{
    public static readonly DependencyProperty EntryProperty = DependencyProperty.Register(nameof(Entry), typeof(LiveTvPickerEntry),
        typeof(LiveTvPickerRow), new PropertyMetadata(null));

    public LiveTvPickerRow() => InitializeComponent();

    public LiveTvPickerEntry? Entry
    {
        get => (LiveTvPickerEntry?)GetValue(EntryProperty);
        set => SetValue(EntryProperty, value);
    }

    /// <summary>It stands beside the player's picture. Set once, before the line shows.</summary>
    public bool IsOverPicture { get; set; }

    public Brush Ink => Resource(IsOverPicture ? "SiloHudPaperBrush" : "SiloForegroundBrush");

    public Brush QuietInk => Resource(IsOverPicture ? "SiloHudAshBrush" : "SiloMutedBrush");

    // The functions the markup binds are instance methods, as x:Bind calls them on the control.
    public string Upper(string text) => AppText.Upper(text);

    public FontFamily Font(bool isChosen) => (FontFamily)Application.Current.Resources[isChosen ? "SiloFontSemiBold" : "SiloFontRegular"];

    public FontWeight Weight(bool isChosen) => isChosen ? FontWeights.SemiBold : FontWeights.Normal;

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];
}
