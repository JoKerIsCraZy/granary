using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv.Guide;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;

namespace Granary.App.Controls.LiveTv.Guide;

/// <summary>
/// The handle at the edge of the guide's column of channels (the web's <c>components/tv/GuideColumnResizer.tsx</c>). A drag moves the
/// column and is kept where it ends; the arrow keys move it in steps, Home and End to its limits, and Enter or a double click puts
/// it back.
/// </summary>
public sealed partial class GuideColumnHandle : UserControl
{
    private readonly Rectangle _line;
    private GuideViewModel? _guide;
    private (uint Pointer, double From, double Width)? _drag;
    private bool _isOver;

    public GuideColumnHandle()
    {
        _line = new Rectangle { Width = 2, RadiusX = 1, RadiusY = 1, Margin = new Thickness(0, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Center };
        Content = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { _line } };
        Width = 16;
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        ManipulationMode = ManipulationModes.None;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
        AutomationProperties.SetName(this, AppText.Get("web.tv.guide.resizeChannels"));
        ToolTipService.SetToolTip(this, AppText.Get("web.tv.guide.resizeChannelsHint"));
        GotFocus += (_, _) => Paint();
        LostFocus += (_, _) => Paint();
        Paint();
    }

    internal GuideGridViewModel? Column => _guide?.Grid;

    internal void Of(GuideViewModel? guide) => _guide = guide;

    /// <summary>Gives the column this width, and keeps it.</summary>
    internal void Set(double width)
    {
        // Not while the mouse holds it: the drag would end on a width the key had already replaced.
        if (_guide is { } guide && _drag is null)
        {
            guide.Grid.SetColumn(width);
            guide.KeepColumn();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GuideColumnHandleAutomationPeer(this);

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        base.OnPointerPressed(e);
        // The guide itself is not pulled by it.
        e.Handled = true;
        if (Column is { } column && _drag is null && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && CapturePointer(e.Pointer))
        {
            _drag = (e.Pointer.PointerId, e.GetCurrentPoint(null).Position.X, column.ColumnWidth);
            Paint();
        }
    }

    protected override void OnPointerMoved(PointerRoutedEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag is { } drag && drag.Pointer == e.Pointer.PointerId)
        {
            Column?.SetColumn(drag.Width + e.GetCurrentPoint(null).Position.X - drag.From);
        }
    }

    protected override void OnPointerReleased(PointerRoutedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag is { } drag && drag.Pointer == e.Pointer.PointerId)
        {
            _drag = null;
            ReleasePointerCapture(e.Pointer);
            // A press that moved nothing is no choice of a width.
            if (Column?.ColumnWidth != drag.Width)
            {
                _guide?.KeepColumn();
            }
            Paint();
        }
    }

    // Taken away while it was dragged: the column is as it was before.
    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag is { } drag && drag.Pointer == e.Pointer.PointerId)
        {
            _drag = null;
            Column?.SetColumn(drag.Width);
            Paint();
        }
    }

    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        base.OnPointerEntered(e);
        _isOver = true;
        Paint();
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        _isOver = false;
        Paint();
    }

    protected override void OnDoubleTapped(DoubleTappedRoutedEventArgs e)
    {
        base.OnDoubleTapped(e);
        e.Handled = true;
        Set(GuideGridViewModel.UsualColumn);
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        base.OnKeyDown(e);
        if (Column is not { } column)
        {
            return;
        }
        double? width = e.Key switch
        {
            VirtualKey.Left => column.ColumnWidth - GuideGridViewModel.ColumnStep,
            VirtualKey.Right => Math.Min(column.WidestColumn, column.ColumnWidth + GuideGridViewModel.ColumnStep),
            VirtualKey.Home => GuideGridViewModel.MinColumn,
            VirtualKey.End => column.WidestColumn,
            VirtualKey.Enter => GuideGridViewModel.UsualColumn,
            _ => null,
        };
        if (width is { } to)
        {
            e.Handled = true;
            Set(to);
        }
    }

    private void Paint() => _line.Fill = (Brush)Application.Current.Resources[_isOver || _drag is not null || FocusState == FocusState.Keyboard ? "SiloPrimaryBrush" : "SiloBorderBrush"];
}

/// <summary>The width of the column as a value: for screen readers, and for a game controller's Left and Right.</summary>
internal sealed partial class GuideColumnHandleAutomationPeer(GuideColumnHandle owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
{
    private GuideColumnHandle Handle => (GuideColumnHandle)Owner;

    public double Value => Handle.Column?.ColumnWidth ?? GuideGridViewModel.UsualColumn;

    public double Minimum => GuideGridViewModel.MinColumn;

    public double Maximum => Handle.Column?.WidestColumn ?? GuideGridViewModel.MaxColumn;

    public double SmallChange => GuideGridViewModel.ColumnStep;

    public double LargeChange => GuideGridViewModel.ColumnStep;

    public bool IsReadOnly => false;

    public void SetValue(double value) => Handle.Set(value);

    protected override string GetClassNameCore() => nameof(GuideColumnHandle);

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Thumb;

    protected override object? GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.RangeValue ? this : base.GetPatternCore(patternInterface);
}
