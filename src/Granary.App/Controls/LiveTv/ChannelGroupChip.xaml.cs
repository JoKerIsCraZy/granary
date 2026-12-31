using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv;

/// <summary>One of the groups of the player's channel list, or the way to the sources' own.</summary>
public sealed partial class ChannelGroupChip : UserControl
{
    public static readonly DependencyProperty GroupProperty = DependencyProperty.Register(nameof(Group), typeof(ChannelGroupViewModel),
        typeof(ChannelGroupChip), new PropertyMetadata(null));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(ChannelGroupChip),
        new PropertyMetadata(""));

    public static readonly DependencyProperty CountTextProperty = DependencyProperty.Register(nameof(CountText), typeof(string), typeof(ChannelGroupChip),
        new PropertyMetadata(""));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(ChannelGroupChip),
        new PropertyMetadata(""));

    public static readonly DependencyProperty IsChosenProperty = DependencyProperty.Register(nameof(IsChosen), typeof(bool), typeof(ChannelGroupChip),
        new PropertyMetadata(false, (sender, _) => ((ChannelGroupChip)sender).Show()));

    // A name can be 200 characters: above the list it is cut short.
    private const double WidestPill = 176;

    private bool _isLine;
    private bool _isUnderPointer;

    public ChannelGroupChip()
    {
        InitializeComponent();
        Face.MaxWidth = WidestPill;
        Show();
    }

    /// <summary>It was clicked, or pressed with a key.</summary>
    public event EventHandler? Pressed;

    /// <summary>The group it stands for; null for the way to the sources' own.</summary>
    public ChannelGroupViewModel? Group
    {
        get => (ChannelGroupViewModel?)GetValue(GroupProperty);
        set => SetValue(GroupProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string CountText
    {
        get => (string)GetValue(CountTextProperty);
        set => SetValue(CountTextProperty, value);
    }

    /// <summary>Its words for a screen reader.</summary>
    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public bool IsChosen
    {
        get => (bool)GetValue(IsChosenProperty);
        set => SetValue(IsChosenProperty, value);
    }

    /// <summary>Its icon, by its name in <see cref="HudIcons"/>; empty for none.</summary>
    public string Icon
    {
        set
        {
            Mark.Visibility = value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Mark.Data = value.Length > 0 ? HudIcons.Draw(value, 14) : null;
            NameText.Margin = value.Length > 0 ? default : new Thickness(-6, 0, 0, 0);
        }
    }

    /// <summary>The widest it is above the list.</summary>
    public double Widest
    {
        set => Face.MaxWidth = _isLine ? double.PositiveInfinity : value;
    }

    /// <summary>A line of the column beside the list, <paramref name="width"/> wide, instead of a pill above it.</summary>
    public void Stand(bool isLine, double width)
    {
        _isLine = isLine;
        Width = isLine ? width : double.NaN;
        Face.MaxWidth = isLine ? double.PositiveInfinity : WidestPill;
        Show();
    }

    public bool FocusFace(FocusState state) => Face.Focus(state);

    private void Show()
    {
        Face.CornerRadius = new CornerRadius(_isLine ? 8 : 16);
        Face.Padding = _isLine ? new Thickness(12, 8, 12, 8) : new Thickness(10, 6, 10, 6);
        Face.Background = Resource(IsChosen ? "SiloHudPaperBrush" : "SiloHudHoverBrush");
        if (_isLine && !IsChosen)
        {
            Face.Background = TvLook.Solid(Microsoft.UI.Colors.Transparent);
        }
        Face.Foreground = Resource(IsChosen ? "SiloHudInkBrush" : _isUnderPointer ? "SiloHudPaperBrush" : "SiloHudAshBrush");
        // On the light one the ring is dark, and stands inside it.
        Face.FocusVisualPrimaryBrush = Resource(IsChosen ? "SiloHudInkBrush" : "SiloHudPaperBrush");
        Face.FocusVisualMargin = new Thickness(IsChosen ? 2 : 0);
        AutomationProperties.SetItemStatus(Face, SettingsSwatches.Status(IsChosen));
    }

    private void OnClick(object sender, RoutedEventArgs e) => Pressed?.Invoke(this, EventArgs.Empty);

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isUnderPointer = true;
        Show();
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isUnderPointer = false;
        Show();
    }

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];
}
