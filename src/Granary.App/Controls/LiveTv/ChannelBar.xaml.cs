using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.LiveTv;

/// <summary>The buttons a channel adds to the player.</summary>
public sealed partial class ChannelBar : UserControl
{
    public static readonly DependencyProperty WatchProperty = DependencyProperty.Register(nameof(Watch), typeof(ChannelWatchViewModel),
        typeof(ChannelBar), new PropertyMetadata(null));

    public static readonly DependencyProperty IsCoveredProperty = DependencyProperty.Register(nameof(IsCovered), typeof(bool), typeof(ChannelBar),
        new PropertyMetadata(false));

    public static readonly DependencyProperty IsTightProperty = DependencyProperty.Register(nameof(IsTight), typeof(bool), typeof(ChannelBar),
        new PropertyMetadata(false));

    public static readonly DependencyProperty IsNarrowProperty = DependencyProperty.Register(nameof(IsNarrow), typeof(bool), typeof(ChannelBar),
        new PropertyMetadata(false));

    public static readonly DependencyProperty WidestWordProperty = DependencyProperty.Register(nameof(WidestWord), typeof(double), typeof(ChannelBar),
        new PropertyMetadata(double.PositiveInfinity));

    // What the player's other icons have while there is nothing for them to do.
    private const double DimmedOpacity = 0.42;

    public ChannelBar() => InitializeComponent();

    public ChannelWatchViewModel? Watch
    {
        get => (ChannelWatchViewModel?)GetValue(WatchProperty);
        set => SetValue(WatchProperty, value);
    }

    /// <summary>The channel has no picture yet.</summary>
    public bool IsCovered
    {
        get => (bool)GetValue(IsCoveredProperty);
        set => SetValue(IsCoveredProperty, value);
    }

    public bool IsTight
    {
        get => (bool)GetValue(IsTightProperty);
        set => SetValue(IsTightProperty, value);
    }

    /// <summary>There is no room for a word beside an icon.</summary>
    public bool IsNarrow
    {
        get => (bool)GetValue(IsNarrowProperty);
        set => SetValue(IsNarrowProperty, value);
    }

    /// <summary>How wide a word beside an icon may be.</summary>
    public double WidestWord
    {
        get => (double)GetValue(WidestWordProperty);
        set => SetValue(WidestWordProperty, value);
    }

    /// <summary>Puts a remote's focus on the bar: on the way to the next channel.</summary>
    public bool FocusUp(FocusState state) => UpButton.Focus(state);

    // The functions the markup binds are instance methods, as x:Bind calls them on the control.
    public double Gap(bool isTight) => isTight ? 2 : 4;

    public Thickness WordPadding(bool isNarrow) => isNarrow ? new(0) : new(14, 0, 14, 0);

    public double Dimmed(bool can) => can ? 1 : DimmedOpacity;

    public Visibility ShowsStar(bool isCovered, bool hasFavorite) => hasFavorite && !isCovered ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    // Not commands: a button that went dead while the channels beside are read would lose the remote's focus. A press then waits
    // for them, as one of the channel keys does.
    private void OnDownClick(object sender, RoutedEventArgs e) => Watch?.Step(isUp: false);

    private void OnUpClick(object sender, RoutedEventArgs e) => Watch?.Step(isUp: true);

    private void OnFavoriteClick(object sender, RoutedEventArgs e)
    {
        if (Watch is { } watch && watch.ToggleFavoriteCommand.CanExecute(null))
        {
            watch.ToggleFavoriteCommand.Execute(null);
        }
    }
}
