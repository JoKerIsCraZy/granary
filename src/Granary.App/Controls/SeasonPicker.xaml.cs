using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>The seasons of <see cref="Pills"/>; <see cref="Picked"/> says which one was pressed, the chosen one included.</summary>
public sealed partial class SeasonPicker : UserControl
{
    public static readonly DependencyProperty PillsProperty = DependencyProperty.Register(nameof(Pills), typeof(IReadOnlyList<SeasonPill>),
        typeof(SeasonPicker), new PropertyMetadata(null, (sender, _) => ((SeasonPicker)sender).Show()));

    // How much of the strip a chevron pages by.
    private const double PageShare = 0.8;

    // The chosen pill is still to be brought into view, once the strip is laid out.
    private bool _reveals;
    private int? _chosen;

    public SeasonPicker() => InitializeComponent();

    /// <summary>A season's pill was pressed.</summary>
    public event EventHandler<SeasonPill>? Picked;

    public IReadOnlyList<SeasonPill>? Pills
    {
        get => (IReadOnlyList<SeasonPill>?)GetValue(PillsProperty);
        set => SetValue(PillsProperty, value);
    }

    private void Show()
    {
        var pills = Pills ?? [];
        if (!pills.Select(pill => pill.SeasonNumber).SequenceEqual(Strip.Children.OfType<Button>().Select(button => ((SeasonPill)button.Tag).SeasonNumber)))
        {
            Strip.Children.Clear();
            foreach (var pill in pills)
            {
                var button = new Button { Tag = pill, Style = (Style)Resources["SeasonPillStyle"] };
                button.Click += OnPillClick;
                Strip.Children.Add(button);
            }
            _chosen = null;
        }
        for (int i = 0; i < pills.Count; i++)
        {
            var (button, pill) = ((Button)Strip.Children[i], pills[i]);
            button.Tag = pill;
            button.Content = pill.Label;
            AutomationProperties.SetName(button, pill.Label);
            AutomationProperties.SetItemStatus(button, PlayerMenus.Status(pill.IsSelected));
            var fill = (Brush)(pill.IsSelected ? Resources["ChosenPillBrush"] : Application.Current.Resources["SiloHitAreaBrush"]);
            button.Background = fill;
            button.BorderBrush = fill;
            button.Foreground = (Brush)Application.Current.Resources[pill.IsSelected ? "SiloForegroundBrush" : "SiloMutedBrush"];
        }
        if (pills.FirstOrDefault(pill => pill.IsSelected)?.SeasonNumber is { } chosen && chosen != _chosen)
        {
            _chosen = chosen;
            _reveals = true;
            Reveal();
        }
    }

    private void OnPillClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SeasonPill pill })
        {
            Picked?.Invoke(this, pill);
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // A strip of another width can leave the chosen pill out of view.
        _reveals = true;
        UpdateChevrons();
        Reveal();
    }

    private void OnExtentChanged(ScrollView sender, object args)
    {
        UpdateChevrons();
        Reveal();
    }

    private void OnViewChanged(ScrollView sender, object args) => UpdateChevrons();

    private void OnPreviousClick(object sender, RoutedEventArgs e) => Page(-1);

    private void OnNextClick(object sender, RoutedEventArgs e) => Page(1);

    // Only as far as there are seasons: past its ends the strip shows an empty gap and springs back.
    private void Page(int direction) =>
        Scroller.ScrollTo(Math.Clamp(Scroller.HorizontalOffset + direction * Scroller.ViewportWidth * PageShare, 0, Scroller.ScrollableWidth), 0);

    // By the whole control's width, which showing the chevrons does not change.
    private void UpdateChevrons()
    {
        bool overflows = Scroller.ExtentWidth > ActualWidth + 1;
        PreviousButton.Visibility = NextButton.Visibility = overflows ? Visibility.Visible : Visibility.Collapsed;
        PreviousButton.IsEnabled = Scroller.HorizontalOffset > 1;
        NextButton.IsEnabled = Scroller.HorizontalOffset < Scroller.ScrollableWidth - 1;
    }

    // The nearest place that shows the whole chosen pill; a strip the viewer scrolled stays where it is until the next choice.
    private void Reveal()
    {
        if (!_reveals || Scroller.ViewportWidth <= 0
            || Strip.Children.OfType<Button>().FirstOrDefault(button => button.Tag is SeasonPill { IsSelected: true }) is not { ActualWidth: > 0 } chosen)
        {
            return;
        }
        double start = chosen.ActualOffset.X;
        double end = start + chosen.ActualWidth;
        if (end - Scroller.ViewportWidth > Scroller.ScrollableWidth + 1)
        {
            // Not laid out this far yet: the extent's change comes back here.
            return;
        }
        _reveals = false;
        double offset = start < Scroller.HorizontalOffset ? start
            : end > Scroller.HorizontalOffset + Scroller.ViewportWidth ? end - Scroller.ViewportWidth
            : Scroller.HorizontalOffset;
        if (offset != Scroller.HorizontalOffset)
        {
            Scroller.ScrollTo(offset, 0, new ScrollingScrollOptions(ScrollingAnimationMode.Disabled));
        }
    }
}
