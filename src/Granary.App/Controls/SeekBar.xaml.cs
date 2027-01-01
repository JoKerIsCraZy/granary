using System.Numerics;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace Granary.App.Controls;

/// <summary>
/// The player's seek bar. It follows <see cref="Position"/> and <see cref="Duration"/> (seconds) and raises
/// <see cref="SeekRequested"/> for an explicit position and <see cref="StepRequested"/> for repeated arrow
/// keys. A drag seeks only on release. Setting <see cref="Position"/> raises neither event.
/// </summary>
public sealed partial class SeekBar : UserControl
{
    public static readonly DependencyProperty PositionProperty = Register(nameof(Position), 0.0);

    public static readonly DependencyProperty DurationProperty = Register(nameof(Duration), 0.0);

    public static readonly DependencyProperty BackStepSecondsProperty = Register(nameof(BackStepSeconds), 10.0);

    public static readonly DependencyProperty ForwardStepSecondsProperty = Register(nameof(ForwardStepSeconds), 30.0);

    private const double NudgeSeconds = 5;

    // Half of the thumb with its ring.
    private const double ThumbRadius = 11;

    // From the middle of the track to the caret's tip, and to the bubble above the caret.
    private const double CaretGap = 12;
    private const double TipGap = 17;

    // The padding either side of the track, which the bubble may use.
    private const double TrackInset = 6;

    // A seek shows in the position only once the player got there; until then the bar keeps the target
    // instead of jumping back to where playback was.
    private const long PendingHoldMilliseconds = 2000;
    private const double PendingToleranceSeconds = 1.5;

    private static readonly Vector3 ActiveTrackScale = new(1, 1.5f, 1);
    private static readonly Vector3 ActiveThumbScale = new(1.1f, 1.1f, 1);

    private readonly DispatcherQueueTimer _pendingTimer;
    private readonly MouseWatch _mouse;
    private bool _isPointerOver;
    private double? _dragSeconds;
    private double? _targetSeconds;
    private double? _pendingSeconds;
    private long _pendingSince;

    public SeekBar()
    {
        InitializeComponent();
        _base = new TrackLayer(BaseParts);
        _buffered = new TrackLayer(BufferedParts);
        _played = new TrackLayer(PlayedParts);
        _regions = new TrackLayer(Regions);
        InitializeEditing();
        _mouse = new MouseWatch(this, ForgetPointer);
        // Shows the position again once a held target expires, also when the position does not move (paused,
        // or the seek was refused).
        _pendingTimer = DispatcherQueue.CreateTimer();
        _pendingTimer.Interval = TimeSpan.FromMilliseconds(PendingHoldMilliseconds + 50);
        _pendingTimer.IsRepeating = false;
        WeakTick.Subscribe(_pendingTimer, this, static bar => bar.OnTimelineChanged());
        Unloaded += (_, _) => _pendingTimer.Stop();
        SizeChanged += (_, _) => Render();
        IsEnabledChanged += (_, _) =>
        {
            if (!IsEnabled)
            {
                CancelDrag();
                _pendingSeconds = null;
                _pendingTimer.Stop();
                ShowTarget(null);
            }
            Render();
        };
    }

    /// <summary>Raised with the target in seconds when the user picks a time.</summary>
    public event TypedEventHandler<SeekBar, double>? SeekRequested;

    /// <summary>The player may combine arrow presses before requesting the final position.</summary>
    public event TypedEventHandler<SeekBar, double>? StepRequested;

    public event EventHandler? DragStarted;

    /// <summary>Playback position in seconds.</summary>
    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    /// <summary>Length in seconds; 0 while unknown, which leaves the bar empty and inert.</summary>
    public double Duration
    {
        get => (double)GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    /// <summary>Seconds the Left key goes back.</summary>
    public double BackStepSeconds
    {
        get => (double)GetValue(BackStepSecondsProperty);
        set => SetValue(BackStepSecondsProperty, value);
    }

    /// <summary>Seconds the Right key goes forward.</summary>
    public double ForwardStepSeconds
    {
        get => (double)GetValue(ForwardStepSecondsProperty);
        set => SetValue(ForwardStepSecondsProperty, value);
    }

    /// <summary>A drag is in progress; the page keeps its controls up meanwhile.</summary>
    public bool IsDragging => _dragSeconds is not null;

    /// <summary>The time the bar shows: the drag, a seek still being made or on its way, or the position.</summary>
    public double DisplayedSeconds => _dragSeconds ?? _targetSeconds ?? PendingSeconds() ?? Position;

    internal bool CanSeek => IsEnabled && Duration > 0;

    /// <summary>Seeks to <paramref name="seconds"/> as the user (keys, screen readers).</summary>
    internal void RequestSeek(double seconds)
    {
        if (!CanSeek)
        {
            return;
        }
        double target = Math.Clamp(seconds, 0, LastSeconds);
        HoldTarget(target);
        SeekRequested?.Invoke(this, target);
    }

    /// <summary>Show a submitted seek until playback catches up or the normal timeout expires.</summary>
    internal void HoldTarget(double target)
    {
        if (!CanSeek)
        {
            return;
        }
        // Steps are added up elsewhere, and playback stops them at the live edge.
        target = Math.Clamp(target, 0, LastSeconds);
        double previous = DisplayedSeconds;
        _pendingSeconds = target;
        _pendingSince = Environment.TickCount64;
        _pendingTimer.Stop();
        _pendingTimer.Start();
        Render();
        (FrameworkElementAutomationPeer.FromElement(this) as SeekBarAutomationPeer)?.RaiseValueChanged(previous, target);
    }

    /// <summary>
    /// A seek still being made elsewhere, by a game controller's steps or its triggers: the bar and its bubble show where
    /// it would land, as during a drag, and nothing seeks. Null once it was sent or dropped.
    /// </summary>
    internal void ShowTarget(double? seconds)
    {
        _targetSeconds = seconds is { } target && CanSeek ? Math.Clamp(target, 0, LastSeconds) : null;
        if (_targetSeconds is { } shown)
        {
            ShowTip(shown, shown / Duration * Track.ActualWidth);
        }
        else if (!_isPointerOver && _dragSeconds is null)
        {
            HideTip();
        }
        Render();
    }

    /// <summary>
    /// The pointer no longer counts as over the bar: it left, or the controls hid around it. The line and the bubble go with
    /// it, unless a drag holds them, and come back as it moves over the bar again.
    /// </summary>
    internal void ForgetPointer()
    {
        _mouse.Stop();
        _isPointerOver = false;
        if (_dragSeconds is null && _edgeDrag is null && _targetSeconds is null)
        {
            HideTip();
        }
        Render();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SeekBarAutomationPeer(this);

    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        base.OnPointerEntered(e);
        // Made up by WinUI for a mouse that rests where the bar came to be, as the controls came back after a key.
        if (e.IsGenerated)
        {
            return;
        }
        _isPointerOver = true;
        _mouse.Start(e.Pointer);
        if (_edgeDrag is not null)
        {
            return;
        }
        double x = e.GetCurrentPoint(Track).Position.X;
        ShowTip(_dragSeconds ?? SecondsAt(x), x);
        Render();
    }

    protected override void OnPointerMoved(PointerRoutedEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_edgeDrag is not null || e.IsGenerated)
        {
            return;
        }
        double x = e.GetCurrentPoint(Track).Position.X;
        double seconds = SecondsAt(x);
        if (_dragSeconds is not null)
        {
            _dragSeconds = seconds;
            Render();
        }
        else if (!_isPointerOver)
        {
            // Forgotten while it was over the bar. Not in a drag, which also hears of moves past the bar.
            _isPointerOver = true;
            _mouse.Start(e.Pointer);
            Render();
        }
        ShowTip(seconds, x);
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        ForgetPointer();
    }

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(Track);
        // Touch and pen contacts report as the left button. A marker handle has a drag of its own.
        if (IsHandle(e.OriginalSource) || _edgeDrag is not null || !CanSeek || !point.Properties.IsLeftButtonPressed || !CapturePointer(e.Pointer))
        {
            return;
        }
        e.Handled = true;
        Focus(FocusState.Pointer);
        DragStarted?.Invoke(this, EventArgs.Empty);
        _dragSeconds = SecondsAt(point.Position.X);
        ShowTip(_dragSeconds.Value, point.Position.X);
        Render();
    }

    protected override void OnPointerReleased(PointerRoutedEventArgs e)
    {
        base.OnPointerReleased(e);
        var point = e.GetCurrentPoint(Track);
        // Another mouse button let go during the drag does not end it.
        if (_dragSeconds is null || point.Properties.PointerUpdateKind is PointerUpdateKind.RightButtonReleased
            or PointerUpdateKind.MiddleButtonReleased or PointerUpdateKind.XButton1Released or PointerUpdateKind.XButton2Released)
        {
            return;
        }
        e.Handled = true;
        double seconds = SecondsAt(point.Position.X);
        // Cleared first: releasing the capture raises PointerCaptureLost, which cancels a drag.
        _dragSeconds = null;
        _isPointerOver = _mouse.EndsOver(e);
        ReleasePointerCapture(e.Pointer);
        ShowTipAfterDrag();
        RequestSeek(seconds);
    }

    // The capture can go without a release (another window took the input): that drag does not seek.
    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        CancelDrag();
    }

    protected override void OnPointerCanceled(PointerRoutedEventArgs e)
    {
        base.OnPointerCanceled(e);
        CancelDrag();
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        // Esc during a drag drops the drag rather than reaching the page, which would close the player.
        if (e.Key == VirtualKey.Escape && IsDragging)
        {
            e.Handled = true;
            CancelDrag();
            return;
        }
        // Ctrl and Alt combinations stay with the app (Alt+Left is Back).
        if (CanSeek && !IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Menu))
        {
            bool nudge = IsDown(VirtualKey.Shift);
            double? target = e.Key switch
            {
                VirtualKey.Left => DisplayedSeconds - (nudge ? NudgeSeconds : BackStepSeconds),
                VirtualKey.Right => DisplayedSeconds + (nudge ? NudgeSeconds : ForwardStepSeconds),
                VirtualKey.Home => 0,
                VirtualKey.End => Duration,
                _ => null,
            };
            if (target is { } seconds)
            {
                e.Handled = true;
                if (e.Key is VirtualKey.Left or VirtualKey.Right && StepRequested is { } step)
                {
                    step(this, seconds);
                }
                else
                {
                    RequestSeek(seconds);
                }
                return;
            }
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(RoutedEventArgs e)
    {
        base.OnGotFocus(e);
        Render();
    }

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        Render();
    }

    private static DependencyProperty Register(string name, double defaultValue) =>
        DependencyProperty.Register(name, typeof(double), typeof(SeekBar),
            new PropertyMetadata(defaultValue, (sender, _) => ((SeekBar)sender).OnTimelineChanged()));

    // The accent colour of the player, which follows the server's while the app runs.
    private static Brush LampBrush => (Brush)Application.Current.Resources["SiloHudLampBrush"];

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private void OnTimelineChanged()
    {
        if (PendingSeconds() is null)
        {
            _pendingSeconds = null;
        }
        Render();
    }

    private double? PendingSeconds()
    {
        if (_pendingSeconds is not { } pending)
        {
            return null;
        }
        bool arrived = Math.Abs(Position - pending) <= PendingToleranceSeconds;
        bool expired = Environment.TickCount64 - _pendingSince > PendingHoldMilliseconds;
        return arrived || expired ? null : pending;
    }

    private double SecondsAt(double x)
    {
        double width = Track.ActualWidth;
        return width > 0 && Duration > 0 ? Math.Min(LastSeconds, Math.Clamp(x / width, 0, 1) * Duration) : 0;
    }

    private void CancelDrag()
    {
        if (_dragSeconds is null)
        {
            return;
        }
        // Cleared before the release, which raises PointerCaptureLost and so comes back here.
        _dragSeconds = null;
        ReleasePointerCaptures();
        ShowTipAfterDrag();
        Render();
    }

    // The pointer still over the bar points at a place again: its line and the marked part under it come back.
    private void ShowTipAfterDrag()
    {
        if (_isPointerOver && _tip is { } tip)
        {
            ShowTip(tip.Seconds, tip.X);
        }
        else
        {
            HideTip();
        }
    }

    private void ShowTip(double seconds, double x)
    {
        if (!CanSeek)
        {
            HideTip();
            return;
        }
        // Past a channel's place the pointer means that place.
        x = Math.Min(x, At(LastSeconds, Track.ActualWidth));
        _tip = (seconds, x);
        TipEdge.Visibility = Visibility.Collapsed;
        TipText.HorizontalAlignment = HorizontalAlignment.Left;
        TipText.Text = PlayerTime.Format(seconds, Duration);
        var marker = ShowTipRegion(seconds);
        var chapter = ShowTipChapter(seconds);
        bool hasPicture = ShowTipPicture(seconds, marker, chapter);
        TipLines.HorizontalAlignment = hasPicture ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        Tip.Width = hasPicture ? PictureWidth + 2 : double.NaN;
        ShowRegionHighlight(_dragSeconds is null ? marker : null);
        // The place under the pointer; a drag and a controller's target move the thumb itself there.
        bool showsLine = _isPointerOver && _dragSeconds is null && _targetSeconds is null;
        HoverLine.Visibility = showsLine ? Visibility.Visible : Visibility.Collapsed;
        HoverLine.Translation = new Vector3((float)(Math.Clamp(x, 0, Track.ActualWidth) - HoverLine.Width / 2), 0, 0);
        PlaceTip(x, hasCaret: true);
    }

    private void PlaceTip(double x, bool hasCaret)
    {
        Tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = Tip.DesiredSize.Width;
        double left = Math.Clamp(x - width / 2, -TrackInset, Math.Max(-TrackInset, Track.ActualWidth + TrackInset - width));
        Canvas.SetLeft(Tip, left);
        Canvas.SetTop(Tip, -(Tip.DesiredSize.Height + (hasCaret ? TipGap : CaretGap)));
        Canvas.SetLeft(TipCaret, left + width / 2 - TipCaret.Width / 2);
        // A pixel into the bubble, over its edge.
        Canvas.SetTop(TipCaret, -TipGap - 1);
        Tip.Opacity = 1;
        TipCaret.Opacity = hasCaret ? 1 : 0;
    }

    private void HideTip()
    {
        _tip = null;
        Tip.Opacity = TipCaret.Opacity = 0;
        HoverLine.Visibility = Visibility.Collapsed;
        ShowRegionHighlight(null);
    }

    private void Render()
    {
        double width = Track.ActualWidth;
        double played = At(DisplayedSeconds, width);
        PlaceSegments(width);
        _played.Place(_segments, [(0, played, LampBrush)]);
        Thumb.Translation = new Vector3((float)(played - ThumbRadius), 0, 0);
        bool isActive = CanSeek && (_isPointerOver || IsDragging || IsEditingMarkers || _targetSeconds is not null || FocusState == FocusState.Keyboard);
        Thumb.Scale = CanSeek && _isPointerOver ? ActiveThumbScale : Vector3.One;
        Track.Scale = isActive ? ActiveTrackScale : Vector3.One;
        Track.Opacity = Thumb.Opacity = IsEnabled ? 1 : 0.5;
        PlaceBuffered(width);
        PlaceRegions(width);
        PlaceEditRegions(width);
        PlaceEdge(width);
    }
}
