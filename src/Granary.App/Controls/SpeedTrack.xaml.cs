using Granary.Core.Texts;
using Granary.Core.ViewModels.Player;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;

namespace Granary.App.Controls;

/// <summary>
/// The playback speed as a row of stops (<see cref="PlaybackSpeeds.Stops"/>). <see cref="Speed"/> shows where it is; a
/// pick by pointer or keys raises <see cref="SpeedPicked"/> with the stop's speed, never for a change of <see cref="Speed"/>.
/// </summary>
public sealed partial class SpeedTrack : UserControl
{
    public static readonly DependencyProperty SpeedProperty = DependencyProperty.Register(nameof(Speed), typeof(double), typeof(SpeedTrack),
        new PropertyMetadata(1.0, (sender, _) => ((SpeedTrack)sender).Render()));

    private const double SegmentHeight = 36;

    private readonly List<(Border Frame, TextBlock Label)> _segments = [];
    private int? _hovered;

    public SpeedTrack()
    {
        InitializeComponent();
        for (int stop = 0; stop < PlaybackSpeeds.Stops.Count; stop++)
        {
            AddSegment(stop);
        }
        Render();
    }

    /// <summary>Raised with the stop's speed when the viewer picks one.</summary>
    public event TypedEventHandler<SpeedTrack, double>? SpeedPicked;

    public double Speed
    {
        get => (double)GetValue(SpeedProperty);
        set => SetValue(SpeedProperty, value);
    }

    internal int Stop => PlaybackSpeeds.NearestStop(Speed);

    /// <summary>Picks the stop at <paramref name="stop"/>, as the viewer.</summary>
    internal void Pick(int stop)
    {
        stop = Math.Clamp(stop, 0, PlaybackSpeeds.Stops.Count - 1);
        double previous = Speed;
        double speed = PlaybackSpeeds.Stops[stop];
        if (Math.Abs(speed - previous) < 0.001)
        {
            return;
        }
        Speed = speed;
        SpeedPicked?.Invoke(this, speed);
        (FrameworkElementAutomationPeer.FromElement(this) as SpeedTrackAutomationPeer)?.RaiseValueChanged(previous, speed);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SpeedTrackAutomationPeer(this);

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        int? stop = e.Key switch
        {
            // Up and Down are the menu's: they move to the rows above and below.
            VirtualKey.Left => Stop - 1,
            VirtualKey.Right => Stop + 1,
            VirtualKey.Home => 0,
            VirtualKey.End => PlaybackSpeeds.Stops.Count - 1,
            _ => null,
        };
        if (stop is { } target)
        {
            e.Handled = true;
            Pick(target);
            return;
        }
        base.OnKeyDown(e);
    }

    private void AddSegment(int stop)
    {
        var label = new TextBlock
        {
            Text = NumberText.Decimal(PlaybackSpeeds.Stops[stop], 2, 0),
            FontFamily = (FontFamily)Application.Current.Resources["SiloFontSemiBold"],
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular);
        var frame = new Border { Height = SegmentHeight, CornerRadius = new CornerRadius(7), Child = label };
        frame.PointerEntered += (_, _) => Hover(stop);
        frame.PointerExited += (_, _) => Hover(null);
        frame.Tapped += (_, e) =>
        {
            e.Handled = true;
            Focus(FocusState.Pointer);
            Pick(stop);
        };
        Segments.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(frame, stop);
        Segments.Children.Add(frame);
        _segments.Add((frame, label));
    }

    private void Hover(int? stop)
    {
        _hovered = stop;
        Render();
    }

    private void Render()
    {
        ValueText.Text = PlaybackSpeeds.Format(Speed);
        int current = Stop;
        for (int stop = 0; stop < _segments.Count; stop++)
        {
            var (frame, label) = _segments[stop];
            bool chosen = stop == current;
            bool hovered = stop == _hovered;
            // Never null: a part without a brush would let the pointer through.
            frame.Background = chosen ? Theme("SiloHudPaperBrush") : hovered ? Theme("SiloHudHoverBrush") : Clear;
            label.Foreground = Theme(chosen ? "SiloHudInkBrush" : hovered ? "SiloHudPaperBrush" : "SiloHudAshBrush");
        }
    }

    private static SolidColorBrush Clear { get; } = new(Colors.Transparent);

    private static Brush Theme(string key) => (Brush)Application.Current.Resources[key];
}

/// <summary><see cref="SpeedTrack"/> as a slider for screen readers: its value is the speed, its text "1.5×".</summary>
internal sealed partial class SpeedTrackAutomationPeer(SpeedTrack owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider, IValueProvider
{
    private SpeedTrack Track => (SpeedTrack)Owner;

    public double Minimum => PlaybackSpeeds.Stops[0];

    public double Maximum => PlaybackSpeeds.Stops[^1];

    public double SmallChange => 0.25;

    public double LargeChange => 0.5;

    double IRangeValueProvider.Value => Track.Speed;

    string IValueProvider.Value => PlaybackSpeeds.Format(Track.Speed);

    bool IRangeValueProvider.IsReadOnly => false;

    bool IValueProvider.IsReadOnly => true;

    public void SetValue(double value) => Track.Pick(PlaybackSpeeds.NearestStop(value));

    public void SetValue(string value) => throw new InvalidOperationException("The speed's text is read-only.");

    public void RaiseValueChanged(double previous, double current)
    {
        if (ListenerExists(AutomationEvents.PropertyChanged))
        {
            RaisePropertyChangedEvent(Microsoft.UI.Xaml.Automation.RangeValuePatternIdentifiers.ValueProperty, previous, current);
        }
    }

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

    protected override string GetClassNameCore() => nameof(SpeedTrack);

    protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AppText.Get("granary.player.speedName");

    protected override object GetPatternCore(PatternInterface patternInterface) =>
        patternInterface is PatternInterface.RangeValue or PatternInterface.Value ? this : base.GetPatternCore(patternInterface);
}
