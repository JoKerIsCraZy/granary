using System.Numerics;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Texts;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// The bar of a live channel, counted back from live (<see cref="LiveTimelineView"/>). A drag moves the picture once, where it
/// ends: each move of a live stream is another load.
/// </summary>
public sealed partial class LiveTimelineBar : UserControl
{
    public static readonly DependencyProperty TimelineProperty = DependencyProperty.Register(nameof(Timeline), typeof(LiveTimelineView),
        typeof(LiveTimelineBar), new PropertyMetadata(LiveTimelineView.AtLive, (sender, _) => ((LiveTimelineBar)sender).OnTimelineChanged()));

    // Half of the thumb with its ring.
    private const double ThumbRadius = 11;

    // From the middle of the track to the bubble; the caret fills the last of it.
    private const double TipGap = 17;

    // The bubble's middle stays this far from the bar's ends.
    private const double TipInset = 32;

    // A change by more seconds than this is a step, not a paused picture falling behind.
    private const double LeastStep = 2;

    private static readonly Vector3 HeldTrackScale = new(1, 1.5f, 1);
    private static readonly Vector3 HoverThumbScale = new(1.1f, 1.1f, 1);

    // The place a screen reader was told last.
    private double _value;

    private readonly MouseWatch _mouse;

    // Seconds behind live under the pointer: while it is over the bar, and while it holds it.
    private double? _hover;
    private double? _drag;
    // The pointer that holds the thumb; the others move nothing.
    private uint _holder;

    public LiveTimelineBar()
    {
        InitializeComponent();
        _mouse = new MouseWatch(this, ForgetPointer);
        SizeChanged += (_, _) => Render();
        OnTimelineChanged();
    }

    /// <summary>Raised with the seconds behind live the viewer picked: 0 for live, infinity for as far back as it goes.</summary>
    public event TypedEventHandler<LiveTimelineBar, double>? BehindRequested;

    /// <summary>Left and Right are the player's skips, on the bar as everywhere on the page; true for forward.</summary>
    public event TypedEventHandler<LiveTimelineBar, bool>? SkipRequested;

    public LiveTimelineView Timeline
    {
        get => (LiveTimelineView)GetValue(TimelineProperty);
        set => SetValue(TimelineProperty, value);
    }

    /// <summary>A drag is in progress; the page keeps its controls up meanwhile.</summary>
    public bool IsDragging => _drag is not null;

    /// <summary>How far behind live the thumb is.</summary>
    internal double ShownBehind => _drag ?? (Timeline.IsAtLive ? 0 : Timeline.Behind);

    internal void RequestBehind(double behind)
    {
        if (Timeline.IsSeekable)
        {
            BehindRequested?.Invoke(this, behind <= LiveTimelineView.SnapToLiveSeconds ? 0 : behind);
        }
    }

    /// <summary>The pointer no longer counts as over the bar: it left, or the controls hid around it.</summary>
    internal void ForgetPointer()
    {
        _mouse.Stop();
        _hover = null;
        Render();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LiveTimelineBarAutomationPeer(this);

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(Track);
        // One pointer holds the bar; a second finger does not take it over.
        if (!Timeline.IsSeekable || _drag is not null || !point.Properties.IsLeftButtonPressed || !CapturePointer(e.Pointer))
        {
            return;
        }
        e.Handled = true;
        Focus(FocusState.Pointer);
        _holder = e.Pointer.PointerId;
        _drag = BehindAt(point.Position.X);
        Render();
    }

    protected override void OnPointerMoved(PointerRoutedEventArgs e)
    {
        base.OnPointerMoved(e);
        // Generated: WinUI's own, for a mouse that rests where the bar came to be (see SeekBar).
        if (!Timeline.IsSeekable || e.IsGenerated || (_drag is not null && e.Pointer.PointerId != _holder))
        {
            return;
        }
        double behind = BehindAt(e.GetCurrentPoint(Track).Position.X);
        if (_drag is not null)
        {
            // Not over the bar by this alone: a drag also hears of moves past it, and its bubble stayed once let go there.
            _drag = behind;
        }
        else
        {
            // A finger has no hover: its bubble is the drag's.
            _hover = e.Pointer.PointerDeviceType == PointerDeviceType.Touch ? null : behind;
            _mouse.Start(e.Pointer);
        }
        Render();
    }

    protected override void OnPointerReleased(PointerRoutedEventArgs e)
    {
        base.OnPointerReleased(e);
        var point = e.GetCurrentPoint(Track);
        // Another mouse button let go during the drag does not end it.
        if (_drag is null || e.Pointer.PointerId != _holder || point.Properties.PointerUpdateKind is PointerUpdateKind.RightButtonReleased
            or PointerUpdateKind.MiddleButtonReleased or PointerUpdateKind.XButton1Released or PointerUpdateKind.XButton2Released)
        {
            return;
        }
        e.Handled = true;
        double behind = BehindAt(point.Position.X);
        // Still over the bar, the pointer points at the place it let go at.
        _hover = _mouse.EndsOver(e) ? behind : null;
        // Cleared first: releasing the capture raises PointerCaptureLost, which drops a drag.
        LetGo(e.Pointer);
        RequestBehind(behind);
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        ForgetPointer();
    }

    // The capture can go without a release (another window took the input): that drag moves nothing.
    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Lost(e.Pointer);
    }

    protected override void OnPointerCanceled(PointerRoutedEventArgs e)
    {
        base.OnPointerCanceled(e);
        Lost(e.Pointer);
    }

    private void Lost(Pointer pointer)
    {
        if (pointer.PointerId == _holder)
        {
            LetGo(null);
        }
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        // Esc during a drag drops the drag rather than reaching the page, which would close the player.
        if (e.Key == VirtualKey.Escape && IsDragging)
        {
            e.Handled = true;
            LetGo(null);
            ReleasePointerCaptures();
            return;
        }
        if (Timeline.IsSeekable && !HasModifier())
        {
            switch (e.Key)
            {
                case VirtualKey.Home:
                    e.Handled = true;
                    RequestBehind(double.PositiveInfinity);
                    return;
                case VirtualKey.Left or VirtualKey.Right:
                    e.Handled = true;
                    SkipRequested?.Invoke(this, e.Key == VirtualKey.Right);
                    return;
            }
        }
        base.OnKeyDown(e);
    }

    // Combinations stay with the app (Alt+Left is Back).
    private static bool HasModifier() => IsDown(VirtualKey.Control) || IsDown(VirtualKey.Menu);

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private void LetGo(Pointer? pointer)
    {
        if (_drag is null)
        {
            return;
        }
        _drag = null;
        if (pointer is not null)
        {
            ReleasePointerCapture(pointer);
        }
        Render();
    }

    private void OnTimelineChanged()
    {
        IsTabStop = Timeline.IsSeekable;
        if (!Timeline.IsSeekable)
        {
            _hover = _drag = null;
        }
        Render();
        double value = -Math.Round(ShownBehind);
        double previous = _value;
        _value = value;
        // Paused, the picture falls behind by the second: only a step is news.
        if (Math.Abs(value - previous) > LeastStep && FrameworkElementAutomationPeer.FromElement(this) is LiveTimelineBarAutomationPeer peer)
        {
            peer.RaiseValueChanged(previous, value);
        }
    }

    private double BehindAt(double x)
    {
        double width = Track.ActualWidth;
        if (width <= 0)
        {
            return 0;
        }
        double behind = Math.Min(Timeline.Available, (1 - Math.Clamp(x / width, 0, 1)) * Timeline.Span);
        return behind <= LiveTimelineView.SnapToLiveSeconds ? 0 : behind;
    }

    private void Render()
    {
        double width = Track.ActualWidth;
        bool isSeekable = Timeline.IsSeekable;
        Thumb.Visibility = isSeekable ? Visibility.Visible : Visibility.Collapsed;
        double at = isSeekable ? At(ShownBehind) : width;
        double from = isSeekable ? Math.Min(At(Timeline.Available), at) : 0;
        Reach.Width = isSeekable ? width - from : 0;
        Played.Margin = new Thickness(from, 0, 0, 0);
        Played.Width = Math.Max(0, at - from);
        Thumb.Translation = new Vector3((float)(at - ThumbRadius), 0, 0);
        Thumb.Scale = _hover is not null || IsDragging ? HoverThumbScale : Vector3.One;
        Track.Scale = IsDragging ? HeldTrackScale : Vector3.One;
        ShowTip(_drag ?? _hover);

        double At(double behind) => (1 - Math.Min(Timeline.Span, behind) / Timeline.Span) * width;
    }

    private void ShowTip(double? behind)
    {
        Tip.Visibility = TipCaret.Visibility = behind is null ? Visibility.Collapsed : Visibility.Visible;
        if (behind is not { } shown)
        {
            return;
        }
        TipText.Text = shown <= 0 ? AppText.Get("web.tv.player.live") : LiveText.BehindClock(shown);
        Tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = Track.ActualWidth;
        double middle = Math.Clamp((1 - Math.Min(Timeline.Span, shown) / Timeline.Span) * width, Math.Min(TipInset, width / 2), Math.Max(width / 2, width - TipInset));
        Canvas.SetLeft(Tip, middle - Tip.DesiredSize.Width / 2);
        Canvas.SetTop(Tip, -(Tip.DesiredSize.Height + TipGap));
        Canvas.SetLeft(TipCaret, middle - 6);
        // A pixel into the bubble, over its edge.
        Canvas.SetTop(TipCaret, -TipGap - 1);
    }
}
