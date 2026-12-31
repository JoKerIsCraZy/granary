using System.Diagnostics;
using Granary.Core.ViewModels.LiveTv.Guide;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Windows.UI.ViewManagement;

namespace Granary.App.Controls.LiveTv.Guide;

// The keyboard, the wheel, the mouse and a finger. The guide is pulled like a map, with the mouse as with a finger: it has no
// scroll bars, as the web's has none.
public sealed partial class GuideGridView
{
    // One notch of the wheel, in the units WinUI counts it in and in pixels, as in a browser.
    private const double WheelNotch = 120;
    private const double WheelWay = 100;

    private readonly Stopwatch _glideClock = new();
    private GuidePull? _pull;
    private (uint Pointer, GuidePoint From, object? On)? _press;
    private (GuideGlide Glide, GuidePoint From)? _glide;
    private bool _isWheelGlide;
    private bool _isMoving;
    private Control? _focused;
    private GuideRowHead? _named;

    /// <summary>An arrow key or a game controller's stick, while the focus is in the grid; false when it has nowhere to go there.</summary>
    internal bool MoveFocus(FocusNavigationDirection way) => IsOnPart() && way switch
    {
        FocusNavigationDirection.Left => Press(GuideKey.Left),
        FocusNavigationDirection.Right => Press(GuideKey.Right),
        FocusNavigationDirection.Up => Press(GuideKey.Up),
        FocusNavigationDirection.Down => Press(GuideKey.Down),
        _ => false,
    };

    /// <summary>A screenful of channels up or down, for a game controller's triggers.</summary>
    internal void Page(bool isDown)
    {
        if (IsOnPart())
        {
            Press(isDown ? GuideKey.PageDown : GuideKey.PageUp);
        }
        else if (Rows is { } grid)
        {
            // On the handle of the channels' column, which is in no row: only the guide moves.
            ScrollBy(0, isDown ? grid.RowsHeight : -grid.RowsHeight);
        }
    }

    /// <summary>Moves the guide by this much, for a game controller's stick.</summary>
    internal void ScrollBy(double x, double y)
    {
        if (Rows is { } grid)
        {
            StopMotion();
            MoveTo(new GuidePoint(grid.Left + x, grid.Top + y));
        }
    }

    /// <summary>Gives the focus to where Tab comes into the grid.</summary>
    internal bool FocusGrid(FocusState state)
    {
        Draw();
        return Rows?.TabStop is { } stop && PartOf(stop) is { } part && part.Focus(state);
    }

    private bool IsOnPart() => _focused is not null;

    // What is left of a turn of the wheel would take the view away from where the key goes.
    private bool Press(GuideKey key)
    {
        StopMotion();
        return Rows?.Press(key) == true;
    }

    // The arrows come through the window (MainWindow.Remote.cs), which sees them first.
    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        Guide?.Hover.Pressed();
        if (!IsOnPart() || HasModifier())
        {
            return;
        }
        if (e.Key == VirtualKey.Escape && FullName.Visibility == Visibility.Visible)
        {
            HideFullName();
            e.Handled = true;
            return;
        }
        GuideKey? key = e.Key switch
        {
            VirtualKey.PageUp => GuideKey.PageUp,
            VirtualKey.PageDown => GuideKey.PageDown,
            VirtualKey.Home => GuideKey.Home,
            VirtualKey.End => GuideKey.End,
            VirtualKey.Enter => GuideKey.Enter,
            VirtualKey.Space => GuideKey.Space,
            _ => null,
        };
        if (key is { } pressed)
        {
            // A key held down moves on; it does not watch or turn a star over and over.
            bool isRepeat = pressed is GuideKey.Enter or GuideKey.Space && e.KeyStatus.WasKeyDown;
            e.Handled = isRepeat || Press(pressed);
        }
    }

    private static bool HasModifier() =>
        IsDown(VirtualKey.Control) || IsDown(VirtualKey.Menu);

    private static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private void OnFocusAsked(object? sender, EventArgs e)
    {
        if (Rows?.Focus is not { } focus)
        {
            return;
        }
        Draw();
        if (PartOf(focus) is { } part)
        {
            // One made just now has no place yet, and could not take the focus.
            UpdateLayout();
            part.Focus(FocusState.Keyboard);
        }
    }

    private Control? PartOf(GuideFocus focus) => focus.Part == GuidePart.Cell
        ? _cells.GetValueOrDefault(focus.CellKey)
        : _heads.GetValueOrDefault(focus.ChannelId)?.Part(focus.Part);

    private GuideFocus? FocusOf(object? element) => element switch
    {
        GuideCellView { Selection: { } cell } => new GuideFocus(cell.ChannelId, GuidePart.Cell, cell.CellKey),
        Button button when FindHead(button) is { } head => new GuideFocus(head.ChannelId, head.PartOf(button)),
        _ => null,
    };

    private static GuideRowHead? FindHead(DependencyObject? element)
    {
        for (var at = element; at is not null and not GuideGridView; at = VisualTreeHelper.GetParent(at))
        {
            if (at is GuideRowHead head)
            {
                return head;
            }
        }
        return null;
    }

    private bool HoldsFocus(Control part) => _focused is { } focused && (ReferenceEquals(part, focused) || (part is GuideRowHead head && ReferenceEquals(FindHead(focused), head)));

    private void OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (FocusOf(e.OriginalSource) is not { } focus)
        {
            return;
        }
        _focused = (Control)e.OriginalSource;
        bool isKeyboard = _focused.FocusState == FocusState.Keyboard;
        Rows?.FocusCame(focus, isKeyboard);
        ShowFullName(isKeyboard && focus.Part == GuidePart.Channel ? FindHead(_focused) : null);
    }

    private void OnLosingFocus(UIElement sender, LosingFocusEventArgs args)
    {
        // The window went to the back, or the focus moves within the grid.
        if (args.NewFocusedElement is not { } next)
        {
            return;
        }
        HideFullName();
        if (FocusOf(next) is null || !IsWithin(next))
        {
            _focused = null;
            Rows?.FocusWent();
        }
    }

    private bool IsWithin(DependencyObject element)
    {
        for (var at = element; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (ReferenceEquals(at, this))
            {
                return true;
            }
        }
        return false;
    }

    // The rows and the lanes move by themselves: all the page has to do is show the part of the grid the focus is in.
    private void OnBringIntoViewRequested(UIElement sender, BringIntoViewRequestedEventArgs e)
    {
        if (ReferenceEquals(e.TargetElement, this))
        {
            return;
        }
        var place = e.TargetElement.TransformToVisual(this).TransformBounds(e.TargetRect);
        double top = Math.Clamp(place.Top, 0, ActualHeight);
        e.TargetElement = this;
        e.TargetRect = new Rect(0, top, ActualWidth, Math.Clamp(place.Bottom, top, ActualHeight) - top);
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        // The page around the grid stays, also where the grid has reached its end.
        e.Handled = true;
        var wheel = e.GetCurrentPoint(this).Properties;
        double way = -wheel.MouseWheelDelta / WheelNotch * WheelWay;
        bool isAcross = wheel.IsHorizontalMouseWheel || IsDown(VirtualKey.Shift);
        if (_pull is { IsPulling: true } || Rows is not { } grid)
        {
            return;
        }
        // A tilt to the right is a positive turn, a turn towards the viewer a negative one.
        var turn = isAcross ? new GuidePoint(wheel.IsHorizontalMouseWheel ? -way : way, 0) : new GuidePoint(0, way);
        if (!HasMotion())
        {
            StopMotion();
            MoveTo(new GuidePoint(grid.Left, grid.Top) + turn);
            return;
        }
        // What is left of the turn before goes on with this one.
        var rest = _glide is { } glide && _isWheelGlide ? glide.Glide.Way - glide.Glide.At(_glideClock.Elapsed) : default;
        StopMotion();
        Glide(GuideGlide.Wheel(rest + turn), isWheel: true);
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        Guide?.Hover.Pressed();
        var point = e.GetCurrentPoint(this);
        if (_pull is { IsPulling: true } || !point.Properties.IsLeftButtonPressed || point.Position.X < 0 || IsOnHandle(e.OriginalSource))
        {
            return;
        }
        StopMotion();
        var at = new GuidePoint(point.Position.X, point.Position.Y);
        _press = (e.Pointer.PointerId, Rows is { } grid ? new GuidePoint(grid.Left, grid.Top) : default, e.OriginalSource);
        _pull = new GuidePull(at, TimeOf(point));
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_press is not { } press || _pull is not { } pull || e.Pointer.PointerId != press.Pointer)
        {
            return;
        }
        var point = e.GetCurrentPoint(this);
        bool wasPulling = pull.IsPulling;
        if (!wasPulling && !point.Properties.IsLeftButtonPressed)
        {
            // Let go outside the guide, which does not hear of it.
            (_press, _pull) = (null, null);
            return;
        }
        var way = pull.Move(new GuidePoint(point.Position.X, point.Position.Y), TimeOf(point));
        if (!pull.IsPulling)
        {
            return;
        }
        if (!wasPulling)
        {
            // From here on it is no click, on a channel's button either: that one loses the mouse to the grid.
            CapturePointer(e.Pointer);
            Rows?.SetDragging(true);
        }
        MoveTo(press.From + way);
        e.Handled = true;
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_press is not { } press || _pull is not { } pull || e.Pointer.PointerId != press.Pointer)
        {
            return;
        }
        (_press, _pull) = (null, null);
        if (!pull.IsPulling)
        {
            Click(press.On);
            return;
        }
        ReleasePointerCapture(e.Pointer);
        e.Handled = true;
        if (HasMotion() && pull.Release(TimeOf(e.GetCurrentPoint(this))) is { } glide)
        {
            Glide(glide, isWheel: false);
        }
        else
        {
            Rows?.SetDragging(false);
        }
    }

    private void OnPullLost(object sender, PointerRoutedEventArgs e)
    {
        if (_press is { } press && _pull is { } pull && press.Pointer == e.Pointer.PointerId && (pull.IsPulling ? ReferenceEquals(e.OriginalSource, this) : e.Pointer.PointerDeviceType == PointerDeviceType.Touch))
        {
            (_press, _pull) = (null, null);
            if (pull.IsPulling)
            {
                Rows?.SetDragging(false);
            }
        }
    }

    // A channel's name and star are buttons and take their clicks themselves.
    private void Click(object? on)
    {
        if (CellOf(on) is not { Selection: { } cell } view || view.IsOnInfo(on as DependencyObject) || Rows is not { } grid)
        {
            return;
        }
        grid.Click(view.Index, cell.CellKey);
        grid.FocusCame(new GuideFocus(cell.ChannelId, GuidePart.Cell, cell.CellKey));
        Draw();
        if (ReferenceEquals(_cells.GetValueOrDefault(cell.CellKey), view))
        {
            view.Focus(FocusState.Pointer);
        }
    }

    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (CellOf(e.OriginalSource) is { } view && !view.IsOnInfo(e.OriginalSource as DependencyObject))
        {
            e.Handled = true;
            Rows?.Watch(view.Index);
        }
    }

    private void OnCellActivated(GuideCellView view, bool watches)
    {
        if (watches)
        {
            Rows?.Watch(view.Index);
        }
        else if (view.Selection is { } cell)
        {
            Rows?.Click(view.Index, cell.CellKey);
        }
    }

    private void OnFavoriteTurned(object? sender, EventArgs e)
    {
        var head = (GuideRowHead)sender!;
        Rows?.ToggleFavorite(head.Index);
    }

    private static GuideCellView? CellOf(object? element)
    {
        for (var at = element as DependencyObject; at is not null and not GuideGridView; at = VisualTreeHelper.GetParent(at))
        {
            if (at is GuideCellView cell)
            {
                return cell;
            }
        }
        return null;
    }

    private bool IsOnHandle(object? element)
    {
        for (var at = element as DependencyObject; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (ReferenceEquals(at, Handle))
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasMotion() => new UISettings().AnimationsEnabled;

    private static TimeSpan TimeOf(PointerPoint point) => TimeSpan.FromMicroseconds(point.Timestamp);

    private void Glide(GuideGlide glide, bool isWheel)
    {
        if (Rows is { } grid)
        {
            _glide = (glide, new GuidePoint(grid.Left, grid.Top));
            _isWheelGlide = isWheel;
            _glideClock.Restart();
            CompositionTarget.Rendering += OnFrame;
        }
    }

    private void OnFrame(object? sender, object e)
    {
        if (_glide is not { } glide)
        {
            return;
        }
        var elapsed = _glideClock.Elapsed;
        MoveTo(glide.From + glide.Glide.At(elapsed));
        if (glide.Glide.IsOver(elapsed))
        {
            StopMotion();
        }
    }

    private void StopMotion()
    {
        if (_glide is null)
        {
            return;
        }
        _glide = null;
        CompositionTarget.Rendering -= OnFrame;
        if (!_isWheelGlide)
        {
            Rows?.SetDragging(false);
        }
    }

    // Drawn at once, so that the guide is where the hand is in this very frame.
    private void MoveTo(GuidePoint to)
    {
        if (Rows is not { } grid)
        {
            return;
        }
        var from = new GuidePoint(grid.Left, grid.Top);
        _isMoving = true;
        try
        {
            grid.ScrollTo(to.X, to.Y);
            Draw();
        }
        finally
        {
            _isMoving = false;
        }
        if (from != new GuidePoint(grid.Left, grid.Top))
        {
            HideFullName();
            Guide?.Hover.Moved();
        }
    }

    private void ShowFullName(GuideRowHead? head)
    {
        _named = head is { IsNameCut: true } ? head : null;
        if (_named is null)
        {
            HideFullName();
            return;
        }
        FullNameText.Text = _named.Label;
        FullName.Visibility = Visibility.Visible;
        PlaceFullName();
    }

    private void HideFullName()
    {
        _named = null;
        FullName.Visibility = Visibility.Collapsed;
    }

    // Beside its row; for the first row on screen it stays under the ruler.
    private void PlaceFullName()
    {
        if (_named is not { } head || Rows is not { } grid)
        {
            return;
        }
        double room = Math.Min(320, grid.LanesWidth - 24);
        FullName.MaxWidth = Math.Max(0, room);
        FullName.Measure(new Size(room, double.PositiveInfinity));
        double middle = GuideGridViewModel.RulerHeight + 1 + ((head.Index + 0.5) * grid.RowHeight) - grid.Top;
        Canvas.SetLeft(FullName, grid.ColumnWidth + 5);
        Canvas.SetTop(FullName, Math.Max(GuideGridViewModel.RulerHeight + 5, middle - (FullName.DesiredSize.Height / 2)));
    }
}
