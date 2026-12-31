using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Controls;

/// <summary>
/// A playback notice: over the full player below its top bar, or above the minimized player's bar; and the window's
/// notices without a title: downloads that finished, and a phone that connected.
/// </summary>
public sealed partial class PlaybackNoticeView : UserControl
{
    public static readonly DependencyProperty NoticeTitleProperty = DependencyProperty.Register(
        nameof(NoticeTitle), typeof(string), typeof(PlaybackNoticeView), new PropertyMetadata("", (d, _) => ((PlaybackNoticeView)d).Show()));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(PlaybackNoticeView), new PropertyMetadata("", (d, _) => ((PlaybackNoticeView)d).Show()));

    public static readonly DependencyProperty IsWarningProperty = DependencyProperty.Register(
        nameof(IsWarning), typeof(bool), typeof(PlaybackNoticeView), new PropertyMetadata(false, (d, _) => ((PlaybackNoticeView)d).Show()));

    // Tailwind's sky-300 and amber-300.
    private static readonly SolidColorBrush InfoRule = new(Color.FromArgb(0xFF, 0x7D, 0xD3, 0xFC));
    private static readonly SolidColorBrush WarningRule = new(Color.FromArgb(0xFF, 0xFC, 0xD3, 0x4D));

    public PlaybackNoticeView()
    {
        InitializeComponent();
        Show();
    }

    public string NoticeTitle
    {
        get => (string)GetValue(NoticeTitleProperty);
        set => SetValue(NoticeTitleProperty, value);
    }

    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>Amber rather than sky blue: the server is going away.</summary>
    public bool IsWarning
    {
        get => (bool)GetValue(IsWarningProperty);
        set => SetValue(IsWarningProperty, value);
    }

    private void Show()
    {
        TitleText.Text = NoticeTitle ?? "";
        // A message alone (a download's, the phone remote's "connected") has no empty line above it.
        TitleText.Visibility = string.IsNullOrEmpty(NoticeTitle) ? Visibility.Collapsed : Visibility.Visible;
        MessageText.Text = Message ?? "";
        Rule.Fill = IsWarning ? WarningRule : InfoRule;
    }
}
