using Granary.Core.Texts;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls.LiveTv;

/// <summary>Says "Live" while the picture is where the channel is, and then does nothing; behind, "Go to live" takes it there.</summary>
public sealed partial class LiveButton : UserControl
{
    public static readonly DependencyProperty IsAtLiveProperty = DependencyProperty.Register(nameof(IsAtLive), typeof(bool), typeof(LiveButton),
        new PropertyMetadata(true, (sender, _) => ((LiveButton)sender).Show()));

    public static readonly DependencyProperty IsTightProperty = DependencyProperty.Register(nameof(IsTight), typeof(bool), typeof(LiveButton),
        new PropertyMetadata(false, (sender, _) => ((LiveButton)sender).Show()));

    private static readonly Color Unlit = Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF);
    private static readonly Color UnlitEdge = Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF);
    private static readonly Color UnlitDot = Color.FromArgb(0x80, 0xF5, 0xF3, 0xEF);

    public LiveButton()
    {
        InitializeComponent();
        Show();
    }

    /// <summary>Pressed while behind live.</summary>
    public event EventHandler? GoLiveRequested;

    public bool IsAtLive
    {
        get => (bool)GetValue(IsAtLiveProperty);
        set => SetValue(IsAtLiveProperty, value);
    }

    /// <summary>The narrowest player: less room beside the word.</summary>
    public bool IsTight
    {
        get => (bool)GetValue(IsTightProperty);
        set => SetValue(IsTightProperty, value);
    }

    private static Brush Themed(string key) => (Brush)Application.Current.Resources[key];

    // It stays enabled at live: a button that went dead under the viewer's OK would lose the remote's focus.
    private void OnClick(object sender, RoutedEventArgs e)
    {
        if (!IsAtLive)
        {
            GoLiveRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Show()
    {
        string word = IsAtLive ? AppText.Get("web.tv.player.live") : AppText.Get("web.tv.player.goLive");
        Word.Text = AppText.Upper(word);
        AutomationProperties.SetName(Press, word);
        Press.Padding = IsTight ? new Thickness(8, 5, 8, 5) : new Thickness(12, 5, 12, 5);
        Press.Background = IsAtLive ? Themed("SiloHudLampBrush") : new SolidColorBrush(Unlit);
        // Unlit it has an edge, so it does not read as the lit one where the accent is near white.
        Press.BorderBrush = new SolidColorBrush(IsAtLive ? Colors.Transparent : UnlitEdge);
        Word.Foreground = Themed(IsAtLive ? "SiloHudLampInkBrush" : "SiloHudPaperBrush");
        Dot.Fill = IsAtLive ? Themed("SiloHudLampInkBrush") : new SolidColorBrush(UnlitDot);
    }
}
