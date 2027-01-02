using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace Granary.App.Controls.Companion;

/// <summary>What a section of the companion says in place of its rows: a wait, a failure, nothing to show. It is read out.</summary>
public sealed partial class CompanionNoticeView : UserControl
{
    public static readonly DependencyProperty NoticeProperty = DependencyProperty.Register(nameof(Notice), typeof(CompanionNotice),
        typeof(CompanionNoticeView), new PropertyMetadata(null, (sender, _) => ((CompanionNoticeView)sender).OnNoticeChanged()));

    public static readonly DependencyProperty HoldsRowsProperty = DependencyProperty.Register(nameof(HoldsRows), typeof(bool),
        typeof(CompanionNoticeView), new PropertyMetadata(false, (sender, _) => ((CompanionNoticeView)sender).OnNoticeChanged()));

    // The web's widths, of the room a row has.
    private static readonly double[][] BarShares = [[1, 0.6], [11.0 / 12, 0.8], [1, 0.4]];

    private static readonly TimeSpan PulseTime = TimeSpan.FromSeconds(1.8);
    private static readonly TimeSpan PulseStep = TimeSpan.FromMilliseconds(180);

    private const float BarOpacity = 0.12f;
    private const float BarPeak = 0.3f;
    private const float WordsLow = 0.5f;

    private readonly List<Border> _bars = [];
    private CompanionNotice? _said;

    public CompanionNoticeView()
    {
        InitializeComponent();
        Loaded += (_, _) => OnNoticeChanged();
        Unloaded += (_, _) => Pulse(false);
    }

    public CompanionNotice? Notice
    {
        get => (CompanionNotice?)GetValue(NoticeProperty);
        set => SetValue(NoticeProperty, value);
    }

    /// <summary>While it waits, rows hold the place of the recap to come.</summary>
    public bool HoldsRows
    {
        get => (bool)GetValue(HoldsRowsProperty);
        set => SetValue(HoldsRowsProperty, value);
    }

    private void OnNoticeChanged()
    {
        Show();
        if (!IsLoaded)
        {
            return;
        }
        if (HoldsRows && Notice is { IsBusy: true } && Rows.Children.Count == 0)
        {
            MakeRows();
        }
        Pulse(Notice is { IsBusy: true });
        if (Notice is { } notice && notice != _said)
        {
            Announcer.Announce(this, notice.Detail.Length == 0 ? notice.Text : $"{notice.Text} {notice.Detail}", "WatchCompanion");
        }
        _said = Notice;
    }

    private void Show()
    {
        Lines.Visibility = Notice is null ? Visibility.Collapsed : Visibility.Visible;
        Status.Text = Notice?.Text ?? "";
        Detail.Text = Notice?.Detail ?? "";
        Detail.Visibility = Detail.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Rows.Visibility = HoldsRows && Notice is { IsBusy: true } ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MakeRows()
    {
        foreach (double[] shares in BarShares)
        {
            var bars = new Grid { MinHeight = 44, Margin = new Thickness(6, 0, 6, 0), Padding = new Thickness(10, 8, 10, 8), RowSpacing = 8 };
            bars.VerticalAlignment = VerticalAlignment.Center;
            foreach (double share in shares)
            {
                // The rest of the row is the place of its time.
                var line = new Grid { Margin = new Thickness(0, 0, 52, 0) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
                line.Children.Add(Bar());
                Grid.SetRow(line, bars.RowDefinitions.Count);
                bars.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                bars.Children.Add(line);
            }
            var time = Bar();
            time.Width = 40;
            time.HorizontalAlignment = HorizontalAlignment.Right;
            time.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRowSpan(time, shares.Length);
            bars.Children.Add(time);
            Rows.Children.Add(bars);
        }
    }

    private Border Bar()
    {
        var bar = new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Colors.White), Opacity = BarOpacity };
        _bars.Add(bar);
        return bar;
    }

    // On the compositor, so a wait costs the UI thread nothing. Still where Windows is set to show no animations.
    private void Pulse(bool isOn)
    {
        bool moves = isOn && new UISettings().AnimationsEnabled;
        Pulse(Words, moves, 1, WordsLow, TimeSpan.Zero);
        for (int i = 0; i < _bars.Count; i++)
        {
            Pulse(_bars[i], moves, BarOpacity, BarPeak, i / 3 * PulseStep);
        }
    }

    private static void Pulse(UIElement element, bool isOn, float rest, float turn, TimeSpan delay)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.StopAnimation("Opacity");
        visual.Opacity = rest;
        if (!isOn)
        {
            return;
        }
        var pulse = visual.Compositor.CreateScalarKeyFrameAnimation();
        pulse.InsertKeyFrame(0f, rest);
        pulse.InsertKeyFrame(0.5f, turn);
        pulse.InsertKeyFrame(1f, rest);
        pulse.Duration = PulseTime;
        pulse.DelayTime = delay;
        pulse.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation("Opacity", pulse);
    }
}
