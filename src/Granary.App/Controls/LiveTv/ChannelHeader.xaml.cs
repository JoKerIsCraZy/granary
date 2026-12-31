using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.LiveTv;

/// <summary>What the channel in the player shows, over the picture.</summary>
public sealed partial class ChannelHeader : UserControl
{
    public static readonly DependencyProperty WatchProperty = DependencyProperty.Register(nameof(Watch), typeof(ChannelWatchViewModel),
        typeof(ChannelHeader), new PropertyMetadata(null));

    public static readonly DependencyProperty IsTightProperty = DependencyProperty.Register(nameof(IsTight), typeof(bool), typeof(ChannelHeader),
        new PropertyMetadata(false, (sender, _) => ((ChannelHeader)sender).SizeBadge()));

    public ChannelHeader()
    {
        InitializeComponent();
        SizeBadge();
    }

    public ChannelWatchViewModel? Watch
    {
        get => (ChannelWatchViewModel?)GetValue(WatchProperty);
        set => SetValue(WatchProperty, value);
    }

    /// <summary>The narrowest player: a smaller tile, and no time left.</summary>
    public bool IsTight
    {
        get => (bool)GetValue(IsTightProperty);
        set => SetValue(IsTightProperty, value);
    }

    // The functions the markup binds are instance methods, as x:Bind calls them on the control.
    public double BadgeGap(bool isTight) => isTight ? 12 : 16;

    public string TimesIn(string times, string zone) => zone.Length > 0 ? $"{times} {zone}" : times;

    public Visibility ShowsTimeLeft(bool has, bool isTight) => has && !isTight ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    private void SizeBadge() => Badge.Resize(IsTight ? 40 : 48, IsTight ? 8 : 12, IsTight ? 12 : 14);
}
