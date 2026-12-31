using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv;

/// <summary>A channel without its picture: it is being tuned, waits for something, or cannot play.</summary>
public sealed partial class ChannelCoverView : UserControl
{
    public static readonly DependencyProperty WatchProperty = DependencyProperty.Register(nameof(Watch), typeof(ChannelWatchViewModel),
        typeof(ChannelCoverView), new PropertyMetadata(null));

    public static readonly DependencyProperty IsTightProperty = DependencyProperty.Register(nameof(IsTight), typeof(bool), typeof(ChannelCoverView),
        new PropertyMetadata(false, (sender, _) => ((ChannelCoverView)sender).SizeBadge()));

    public ChannelCoverView()
    {
        InitializeComponent();
        SizeBadge();
    }

    public ChannelWatchViewModel? Watch
    {
        get => (ChannelWatchViewModel?)GetValue(WatchProperty);
        set => SetValue(WatchProperty, value);
    }

    public bool IsTight
    {
        get => (bool)GetValue(IsTightProperty);
        set => SetValue(IsTightProperty, value);
    }

    /// <summary>Puts the focus on "Try again", if there is one.</summary>
    public bool FocusRetry(FocusState state) => Watch?.Cover is { CanRetry: true } && RetryButton.Focus(state);

    // The functions the markup binds are instance methods, as x:Bind calls them on the control.
    public Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public Visibility Has(TvChannelLook? look) => look is null ? Visibility.Collapsed : Visibility.Visible;

    public Brush Ground(TvChannelLook? look) => TvLook.CoverGround(look?.Color);

    public double NameSize(bool isTight) => isTight ? 20 : 24;

    public double ProgramSize(bool isTight) => isTight ? 14 : 16;

    public string TimesIn(string times, string zone) => zone.Length > 0 ? $"{times} {zone}" : times;

    public string NextLine(string time) => $"{AppText.Get("web.tv.onNow.upNext")} {time}";

    private void SizeBadge() => Badge.Resize(IsTight ? 80 : 96, IsTight ? 16 : 24, IsTight ? 24 : 30);
}
