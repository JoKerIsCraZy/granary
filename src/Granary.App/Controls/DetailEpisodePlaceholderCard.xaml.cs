using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

public sealed partial class DetailEpisodePlaceholderCard : UserControl
{
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(nameof(Placeholder), typeof(DetailEpisodePlaceholder),
        typeof(DetailEpisodePlaceholderCard), new PropertyMetadata(null, OnPlaceholderChanged));

    // A narrower picture has its pill at the top, clear of the chip.
    internal const double NarrowPicture = 224;
    internal const double FrameWidth = 2;

    // The picture's share that shows, as on the web.
    private const double UpcomingStrength = 0.25;
    internal const double MissingStrength = 0.4;

    public DetailEpisodePlaceholderCard()
    {
        InitializeComponent();
    }

    /// <summary>Fold was pressed; how, tells the focus after it.</summary>
    public event EventHandler<FocusState>? FoldPressed;

    public DetailEpisodePlaceholder? Placeholder
    {
        get => (DetailEpisodePlaceholder?)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <summary>Its Fold takes the focus the stack had.</summary>
    internal bool FocusFold(FocusState state) => FoldButton.Visibility == Visibility.Visible && FoldButton.Focus(state);

    // Set here, not by x:Bind functions: those are skipped when their argument is null, and containers are recycled.
    private static void OnPlaceholderChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((DetailEpisodePlaceholderCard)sender).Show((DetailEpisodePlaceholder?)e.NewValue);

    private void Show(DetailEpisodePlaceholder? place)
    {
        bool isMissing = place?.IsMissing == true;
        var brushes = Application.Current.Resources;
        Art.Strength = isMissing ? MissingStrength : UpcomingStrength;
        Art.Art = place?.Art;
        Hatching.Visibility = UpcomingFrame.Visibility = Shows(!isMissing);
        MissingFrame.Visibility = Shows(isMissing);

        PillBox.Visibility = Shows(!string.IsNullOrEmpty(place?.Pill));
        PillBox.Background = isMissing ? (Brush)Resources["MissingAmberBrush"] : (Brush)brushes["SiloPrimaryBrush"];
        // Error (an exclamation mark in a circle), Calendar.
        PillIcon.Glyph = isMissing ? "\uE783" : "\uE787";
        PillText.Text = place?.Pill ?? "";
        PillIcon.Foreground = PillText.Foreground = isMissing ? new SolidColorBrush(Microsoft.UI.Colors.Black) : (Brush)brushes["SiloOnPrimaryBrush"];

        TitleText.Text = place?.Title ?? "";
        TitleText.FontStyle = isMissing ? Windows.UI.Text.FontStyle.Normal : Windows.UI.Text.FontStyle.Italic;
        TagText.Text = place?.Tag ?? "";
        TagText.Foreground = (Brush)brushes[isMissing ? "SiloWarningBrush" : "SiloPrimaryBrush"];
        TagBox.BorderBrush = isMissing ? (Brush)Resources["MissingAmber70Brush"] : (Brush)brushes["SiloPrimaryTint60Brush"];
        RelativeText.Text = place?.Relative ?? "";
        RelativeText.Visibility = Shows(!string.IsNullOrEmpty(place?.Relative));

        FoldButton.Visibility = Shows(place?.Run is not null);
        AutomationProperties.SetName(FoldButton, place?.Run?.FoldName ?? "");
        Chip.Request = place?.Request;
        AutomationProperties.SetName(this, place?.AccessibleName ?? "");
    }

    private void OnFoldClick(object sender, RoutedEventArgs e) => FoldPressed?.Invoke(this, FoldButton.FocusState);

    // As high as an episode card's still at the width it is measured at, as MediaCardView sizes it: from the measure, never
    // after arrange, or the grid's rows would not settle.
    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            Box.Height = availableSize.Width * 9 / 16;
            bool isTop = Placeholder?.IsMissing == true && availableSize.Width - (2 * FrameWidth) < NarrowPicture;
            PillBox.VerticalAlignment = isTop ? VerticalAlignment.Top : VerticalAlignment.Center;
            PillPlace.Padding = new Thickness(0, isTop ? 8 : 0, 0, 0);
        }
        return base.MeasureOverride(availableSize);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new DetailEpisodePlaceholderCardAutomationPeer(this);

    private static Visibility Shows(bool shows) => shows ? Visibility.Visible : Visibility.Collapsed;

    // Screen readers hear one line, "S01E05 · Title, missing, aired Sep 15, 2026", and find its buttons in the group.
    private sealed partial class DetailEpisodePlaceholderCardAutomationPeer(DetailEpisodePlaceholderCard owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(DetailEpisodePlaceholderCard);

        protected override bool IsControlElementCore() => true;
    }
}
