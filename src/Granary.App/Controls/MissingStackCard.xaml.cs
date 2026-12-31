using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

public sealed partial class MissingStackCard : UserControl
{
    public static readonly DependencyProperty StackProperty = DependencyProperty.Register(nameof(Stack), typeof(DetailMissingStack), typeof(MissingStackCard),
        new PropertyMetadata(null, OnStackChanged));

    // How far the cards behind stand in from the front one's sides, and up from the last one's bottom.
    private const double LastInset = 0.08;
    private const double MiddleInset = 0.04;

    public MissingStackCard()
    {
        InitializeComponent();
        Art.Strength = DetailEpisodePlaceholderCard.MissingStrength;
    }

    /// <summary>The stack was pressed; how, tells the focus after it.</summary>
    public event EventHandler<FocusState>? UnfoldPressed;

    public DetailMissingStack? Stack
    {
        get => (DetailMissingStack?)GetValue(StackProperty);
        set => SetValue(StackProperty, value);
    }

    /// <summary>Takes the focus the run's Fold had.</summary>
    internal bool FocusFront(FocusState state) => Front.Focus(state);

    private static void OnStackChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var card = (MissingStackCard)sender;
        var stack = (DetailMissingStack?)e.NewValue;
        card.Art.Art = stack?.Art;
        card.CountText.Text = stack?.Pill ?? "";
        card.AiredText.Text = stack?.Aired ?? "";
        card.CaptionText.Text = stack?.Caption ?? "";
        card.Chip.Request = stack?.Request;
        AutomationProperties.SetName(card.Front, stack?.AccessibleName ?? "");
        card.InvalidateMeasure();
    }

    private void OnUnfoldClick(object sender, RoutedEventArgs e) => UnfoldPressed?.Invoke(this, ((Button)sender).FocusState);

    // The chip lies on the pressed card, where the arrow keys would not find it.
    private void OnChipPressChanged(object? sender, EventArgs e) => Front.XYFocusDown = Chip.Pressable;

    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        base.OnPointerEntered(e);
        Frame.BorderBrush = (Brush)Resources["MissingAmberBrush"];
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        Frame.BorderBrush = (Brush)Resources["MissingAmber60Brush"];
    }

    // Sized as DetailEpisodePlaceholderCard, from the measure.
    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            double width = availableSize.Width;
            Box.Height = width * 9 / 16;
            Last.Margin = new Thickness(width * LastInset, 12, width * LastInset, 0);
            Middle.Margin = new Thickness(width * MiddleInset, 6, width * MiddleInset, 4);
            bool isNarrow = width - (2 * DetailEpisodePlaceholderCard.FrameWidth) < DetailEpisodePlaceholderCard.NarrowPicture;
            Pills.VerticalAlignment = isNarrow ? VerticalAlignment.Top : VerticalAlignment.Center;
            Pills.Margin = new Thickness(0, isNarrow ? 10 : 0, 0, 0);
            AiredBox.Visibility = isNarrow || AiredText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        return base.MeasureOverride(availableSize);
    }
}
